//! Optional GLP-1 mode: quiet-hunger cues, comfort check-ins, and stage-aware forecast weighting.

use std::collections::{HashMap, HashSet};
use chrono::{DateTime, Duration, FixedOffset, NaiveDate, NaiveTime};
use chrono_tz::Tz;
use serde::{Deserialize, Serialize};

use crate::contracts::ForecastDto;
use crate::models::{local_to_offset, CheckIn, OnboardingProfile, RuleStats};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum GlpStage {
    Starting,
    DoseChange,
    Steady,
    Pausing,
    Stopped,
    Restarting,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum Comfort {
    Fine,
    Nauseous,
    TooFull,
    HardToEat,
    Passed,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GlpStageChange {
    pub at: DateTime<FixedOffset>,
    pub stage: GlpStage,
    #[serde(default)]
    pub ratings: Option<HashMap<String, RuleStats>>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ComfortAnswer {
    pub at: DateTime<FixedOffset>,
    pub answer: Comfort,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GlpMode {
    #[serde(default)]
    pub history: Vec<GlpStageChange>,
    #[serde(default)]
    pub meal_hours: Vec<i32>,
    #[serde(default)]
    pub comfort: Vec<ComfortAnswer>,
    #[serde(default)]
    pub asked_at: Option<DateTime<FixedOffset>>,
}

impl GlpMode {
    pub const MOST_MEALS: usize = 6;

    pub fn slip_window() -> Duration {
        Duration::hours(1)
    }

    pub fn comfort_kept() -> Duration {
        Duration::days(14)
    }

    fn relearn() -> Duration {
        Duration::days(14)
    }

    fn hunger_returns() -> Duration {
        Duration::days(28)
    }

    fn ask_again() -> Duration {
        Duration::days(30)
    }

    pub fn start(
        stage: GlpStage,
        now: DateTime<FixedOffset>,
        ratings: Option<&HashMap<String, RuleStats>>,
    ) -> Self {
        Self {
            history: vec![Self::change(stage, now, ratings)],
            meal_hours: Vec::new(),
            comfort: Vec::new(),
            asked_at: None,
        }
    }

    fn change(
        stage: GlpStage,
        now: DateTime<FixedOffset>,
        ratings: Option<&HashMap<String, RuleStats>>,
    ) -> GlpStageChange {
        let kept = if Self::kept_across(stage) == 0.0 {
            ratings.filter(|r| !r.is_empty()).cloned()
        } else {
            None
        };
        GlpStageChange {
            at: now,
            stage,
            ratings: kept,
        }
    }

    pub fn latest(&self) -> &GlpStageChange {
        self.history.last().expect("GLP history is never empty")
    }

    pub fn stage(&self) -> GlpStage {
        self.latest().stage
    }

    pub fn move_to(
        &self,
        stage: GlpStage,
        now: DateTime<FixedOffset>,
        ratings: Option<&HashMap<String, RuleStats>>,
    ) -> Self {
        let mut history = self.history.clone();
        let slip = now - self.latest().at < Self::slip_window();
        if slip && stage != self.stage() {
            history.pop();
        }
        if history.is_empty()
            || history.last().unwrap().stage != stage
            || (stage == GlpStage::DoseChange && !slip)
        {
            history.push(Self::change(stage, now, ratings));
        }
        let comfort = if stage == GlpStage::Stopped {
            Vec::new()
        } else {
            self.comfort.clone()
        };
        Self {
            history,
            meal_hours: self.meal_hours.clone(),
            comfort,
            asked_at: Some(now),
        }
    }

    pub fn add_comfort(&self, answer: Comfort, now: DateTime<FixedOffset>) -> Self {
        let mut comfort: Vec<ComfortAnswer> = self
            .comfort
            .iter()
            .filter(|c| now - c.at < Self::comfort_kept())
            .cloned()
            .collect();
        comfort.push(ComfortAnswer { at: now, answer });
        Self {
            comfort,
            ..self.clone()
        }
    }

    /// Re-weights check-ins after stage transitions (new start zeroes earlier ones).
    pub fn weigh(&self, check_ins: &[CheckIn]) -> Vec<CheckIn> {
        if self.history.iter().all(|h| Self::kept_across(h.stage) == 1.0) {
            return check_ins.to_vec();
        }
        check_ins
            .iter()
            .filter_map(|c| {
                let factor = self
                    .history
                    .iter()
                    .filter(|h| h.at > c.at)
                    .fold(1.0_f64, |w, h| w * Self::kept_across(h.stage));
                let weight = c.weight * factor;
                if weight > 0.0 {
                    let mut cloned = c.clone();
                    cloned.weight = weight;
                    Some(cloned)
                } else {
                    None
                }
            })
            .collect()
    }

    /// Rule ratings since the most recent full restart.
    pub fn since(&self, ratings: &HashMap<String, RuleStats>) -> HashMap<String, RuleStats> {
        let Some(before) = self
            .history
            .iter()
            .rev()
            .find(|h| Self::kept_across(h.stage) == 0.0)
            .and_then(|h| h.ratings.as_ref())
        else {
            return ratings.clone();
        };
        ratings
            .iter()
            .map(|(k, v)| {
                let stats = match before.get(k) {
                    Some(b) => RuleStats {
                        accurate: v.accurate - b.accurate,
                        missed: v.missed - b.missed,
                    },
                    None => *v,
                };
                (k.clone(), stats)
            })
            .collect()
    }

    pub fn forget(&self, rules: &HashSet<String>) -> Self {
        let history = self
            .history
            .iter()
            .map(|h| GlpStageChange {
                at: h.at,
                stage: h.stage,
                ratings: h.ratings.as_ref().map(|r| {
                    r.iter()
                        .filter(|(k, _)| !rules.contains(*k))
                        .map(|(k, v)| (k.clone(), *v))
                        .collect()
                }),
            })
            .collect();
        Self {
            history,
            ..self.clone()
        }
    }

    fn kept_across(stage: GlpStage) -> f64 {
        match stage {
            GlpStage::Starting | GlpStage::Restarting => 0.0,
            GlpStage::DoseChange | GlpStage::Stopped => 0.25,
            _ => 1.0,
        }
    }

    pub fn quiet_hunger(&self, now: DateTime<FixedOffset>) -> bool {
        self.stage() != GlpStage::Stopped || now - self.latest().at < Self::hunger_returns()
    }

    pub fn relearning(&self, now: DateTime<FixedOffset>) -> bool {
        Self::kept_across(self.stage()) < 1.0 && now - self.latest().at < Self::relearn()
    }

    pub fn ask_comfort(&self, now: DateTime<FixedOffset>, tz: Tz) -> bool {
        if self.stage() == GlpStage::Stopped {
            return false;
        }
        let Some(last) = self.comfort.iter().max_by_key(|c| c.at) else {
            return true;
        };
        let weekly = matches!(self.stage(), GlpStage::Steady | GlpStage::Pausing)
            && !matches!(last.answer, Comfort::HardToEat | Comfort::Nauseous);
        Self::days_ago(last.at, now, tz) >= if weekly { 7 } else { 1 }
    }

    pub fn ask_change(&self, now: DateTime<FixedOffset>) -> bool {
        self.stage() != GlpStage::Stopped
            && now - self.latest().at >= Self::ask_again()
            && self
                .asked_at
                .is_none_or(|asked| now - asked >= Self::ask_again())
    }

    pub fn worth_a_call(&self, now: DateTime<FixedOffset>, tz: Tz) -> bool {
        let recent: Vec<&ComfortAnswer> = self
            .comfort
            .iter()
            .filter(|c| Self::days_ago(c.at, now, tz) < 3)
            .collect();
        let hard_days: HashSet<i64> = recent
            .iter()
            .filter(|c| c.answer == Comfort::HardToEat)
            .map(|c| Self::days_ago(c.at, now, tz))
            .collect();
        let upset_days: HashSet<i64> = recent
            .iter()
            .filter(|c| matches!(c.answer, Comfort::HardToEat | Comfort::Nauseous))
            .map(|c| Self::days_ago(c.at, now, tz))
            .collect();
        hard_days.len() >= 2 || upset_days.len() >= 3
    }

    fn days_ago(at: DateTime<FixedOffset>, now: DateTime<FixedOffset>, tz: Tz) -> i64 {
        (now.with_timezone(&tz).date_naive() - at.with_timezone(&tz).date_naive()).num_days()
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct MealReminder {
    pub send_at: DateTime<FixedOffset>,
    pub title: &'static str,
    pub body: &'static str,
}

pub struct MealReminders;

impl MealReminders {
    pub const TITLE: &'static str = "Time for something to eat?";
    pub const BODY: &'static str =
        "Hungry or not, food helps you through the day. Small is fine.";

    pub fn choices(f: &ForecastDto) -> Vec<i32> {
        let awake: HashSet<i32> = f
            .hours
            .iter()
            .filter(|h| h.baseline > 0.0)
            .map(|h| h.hour)
            .collect();
        (4..28)
            .map(|h| h % 24)
            .filter(|h| awake.contains(h))
            .collect()
    }

    pub fn plan(p: &OnboardingProfile, hours: &[i32], date: NaiveDate) -> Vec<MealReminder> {
        let tz = p.time_zone();
        hours
            .iter()
            .map(|&h| {
                let local = date.and_time(NaiveTime::from_hms_opt(h as u32, 0, 0).unwrap());
                MealReminder {
                    send_at: local_to_offset(tz, local),
                    title: Self::TITLE,
                    body: Self::BODY,
                }
            })
            .collect()
    }
}
