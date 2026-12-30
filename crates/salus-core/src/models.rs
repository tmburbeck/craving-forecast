//! Core domain models, time-zone helpers, and profile-change rules.

use std::collections::{BTreeMap, HashSet};
use chrono::{DateTime, FixedOffset, NaiveDate, NaiveDateTime, NaiveTime, Offset, TimeZone, Timelike, Utc};
use chrono_tz::Tz;
use serde::{Deserialize, Serialize};

use crate::archetypes::ArchetypeCatalog;
use crate::loop_state::{Cue, Mood};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum WorkSchedule {
    Office,
    Early,
    Evening,
    Remote,
    Rotating,
    Night,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum MealTime {
    Breakfast,
    Lunch,
    Dinner,
    Late,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum GrazeDriver {
    Boredom,
    Stress,
    Fatigue,
    None,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum SkippedMeal {
    Breakfast,
    Lunch,
    None,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum CravingType {
    Sweet,
    Salty,
    Both,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum NudgeStyle {
    Snack,
    Distract,
    Mix,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum SleepQuality {
    Good,
    Ok,
    Poor,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum ActivityLevel {
    Low,
    Normal,
    High,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default, Serialize, Deserialize)]
pub enum CheckInSource {
    #[default]
    User,
    Feedback,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum FeedbackVerdict {
    Accurate,
    Missed,
}

/// The situation around a craving. Used for quiz triggers, check-in context, and nudge matching.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum Trigger {
    Slump,
    Stress,
    Tv,
    Sleep,
    Bored,
    Gap,
    Social,
    Late,
}

impl Trigger {
    pub const ALL: [Trigger; 8] = [
        Trigger::Slump,
        Trigger::Stress,
        Trigger::Tv,
        Trigger::Sleep,
        Trigger::Bored,
        Trigger::Gap,
        Trigger::Social,
        Trigger::Late,
    ];
}

fn default_timezone() -> String {
    "America/Chicago".to_string()
}

fn default_weight() -> f64 {
    1.0
}

/// Parses an IANA time-zone ID (treating `"UTC"` and `"Etc/UTC"` consistently).
pub fn parse_tz(id: &str) -> Option<Tz> {
    id.parse::<Tz>().ok()
}

/// Converts a local wall-clock datetime in `tz` to a `DateTime<FixedOffset>`.
/// Falls back cleanly across DST gaps/folds (picks earliest valid instant, matching .NET's common behavior).
pub fn local_to_offset(tz: Tz, local: NaiveDateTime) -> DateTime<FixedOffset> {
    let dt = tz
        .from_local_datetime(&local)
        .earliest()
        .or_else(|| tz.from_local_datetime(&local).latest())
        .unwrap_or_else(|| {
            // DST spring-forward gap: advance by 1 hour to land in valid wall-clock time.
            let shifted = local + chrono::Duration::hours(1);
            tz.from_local_datetime(&shifted)
                .earliest()
                .expect("shifted local time should exist")
        });
    dt.fixed_offset()
}

/// Converts a `DateTime<Utc>` into local `NaiveDateTime` inside `tz`.
pub fn utc_to_local(utc: DateTime<Utc>, tz: Tz) -> NaiveDateTime {
    utc.with_timezone(&tz).naive_local()
}

/// Formats a `NaiveDate` as `"YYYY-MM-DD"`.
pub fn date_key(date: NaiveDate) -> String {
    date.format("%Y-%m-%d").to_string()
}

/// Someone's own foods and activities, in their words, for Salus to suggest before its own ideas.
#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GoTos {
    #[serde(default)]
    pub foods: Vec<String>,
    #[serde(default)]
    pub activities: Vec<String>,
}

impl GoTos {
    pub const MOST: usize = 10;
    pub const LONGEST: usize = 40;

    /// Tidies whitespace, trims trailing dots/spaces, removes blanks, and deduplicates case-insensitively.
    pub fn tidy<I, S>(typed: I) -> Vec<String>
    where
        I: IntoIterator<Item = S>,
        S: AsRef<str>,
    {
        let mut seen = HashSet::new();
        let mut out = Vec::new();
        for item in typed {
            let collapsed = item
                .as_ref()
                .split_whitespace()
                .collect::<Vec<_>>()
                .join(" ");
            let cleaned = collapsed.trim_end_matches(['.', ' ']);
            if cleaned.is_empty() {
                continue;
            }
            let key = cleaned.to_lowercase();
            if seen.insert(key) {
                out.push(cleaned.to_string());
            }
        }
        out
    }
}

/// Answers from the ~60 second onboarding quiz.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct OnboardingProfile {
    pub wake_hour: i32,
    pub bed_hour: i32,
    pub schedule: WorkSchedule,
    pub largest_meal: MealTime,
    pub graze: GrazeDriver,
    pub skip: SkippedMeal,
    #[serde(default)]
    pub triggers: Vec<Trigger>,
    pub craving_type: CravingType,
    pub nudge_style: NudgeStyle,
    pub start_date: NaiveDate,
    #[serde(default = "default_timezone")]
    pub time_zone_id: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub go_tos: Option<GoTos>,
}

impl OnboardingProfile {
    /// Bedtime on a 24+ scale so windows before a midnight bedtime don't wrap oddly
    /// (midnight = 24, 8 AM after a night shift = 32).
    pub fn bed_hour_extended(&self) -> i32 {
        if self.bed_hour <= self.wake_hour {
            self.bed_hour + 24
        } else {
            self.bed_hour
        }
    }

    /// Up through the night: day starts at noon or later, so it runs past midnight.
    pub fn up_at_night(&self) -> bool {
        self.wake_hour >= 12
    }

    pub fn work_end_hour(&self) -> i32 {
        match self.schedule {
            WorkSchedule::Early => 15,
            WorkSchedule::Evening => 23,
            WorkSchedule::Night => 7,
            _ => 17,
        }
    }

    pub fn has(&self, t: Trigger) -> bool {
        self.triggers.contains(&t)
    }

    pub fn is_awake(&self, hour: i32) -> bool {
        let h = hour.rem_euclid(24);
        if self.bed_hour > self.wake_hour {
            h >= self.wake_hour && h < self.bed_hour
        } else {
            h >= self.wake_hour || h < self.bed_hour
        }
    }

    pub fn time_zone(&self) -> Tz {
        parse_tz(&self.time_zone_id).unwrap_or(chrono_tz::UTC)
    }
}

/// A 1–10 craving rating. Feedback answers become weighted check-ins too.
/// `local_hour` is the hour it was where it happened, kept once someone's time zone changes.
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CheckIn {
    pub at: DateTime<FixedOffset>,
    pub level: i32,
    #[serde(default)]
    pub context: Vec<Trigger>,
    #[serde(default = "default_weight")]
    pub weight: f64,
    #[serde(default)]
    pub source: CheckInSource,
    #[serde(default)]
    pub cues: Option<Vec<Cue>>,
    #[serde(default)]
    pub mood: Option<Mood>,
    #[serde(default)]
    pub local_hour: Option<i32>,
}

impl CheckIn {
    pub fn hour_in(&self, tz: Tz) -> i32 {
        self.local_hour
            .unwrap_or_else(|| self.at.with_timezone(&tz).hour() as i32)
    }

    /// The local date and hour where it happened. With a kept hour, the date follows from how far that is from UTC.
    pub fn local_in(&self, tz: Tz) -> NaiveDateTime {
        match self.local_hour {
            None => self.at.with_timezone(&tz).naive_local(),
            Some(hour) => {
                let utc = self.at.naive_utc();
                let ahead = (hour - utc.hour() as i32).rem_euclid(24);
                let delta = if ahead < 14 { ahead } else { ahead - 24 };
                utc + chrono::Duration::hours(delta as i64)
            }
        }
    }
}

/// Passive daily signals: a sleep tap or HealthKit/Health Connect sync, calendar load, activity.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DailyContext {
    pub date: NaiveDate,
    #[serde(default)]
    pub sleep: Option<SleepQuality>,
    #[serde(default)]
    pub back_to_back_meetings: bool,
    #[serde(default)]
    pub activity: Option<ActivityLevel>,
}

/// Counts of evening checkout / feedback answers for one baseline rule.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RuleStats {
    #[serde(default)]
    pub accurate: i32,
    #[serde(default)]
    pub missed: i32,
}

/// Time-zone helpers matching the C# engine.
pub struct TimeZones;

impl TimeZones {
    pub fn move_to(account: Option<&str>, device_id: &str) -> Option<String> {
        let account = account?;
        if account == device_id
            || matches!(device_id, "UTC" | "Etc/UTC" | "GMT" | "Local")
        {
            return None;
        }
        let device = parse_tz(device_id)?;
        if let Some(saved) = parse_tz(account) {
            // Compare offsets on representative summer & winter dates to detect identical rules.
            let sample_dates = [
                NaiveDate::from_ymd_opt(2026, 1, 15).unwrap(),
                NaiveDate::from_ymd_opt(2026, 7, 15).unwrap(),
            ];
            let same = sample_dates.iter().all(|d| {
                let dt = d.and_time(NaiveTime::from_hms_opt(12, 0, 0).unwrap());
                saved.from_utc_datetime(&dt).offset().fix()
                    == device.from_utc_datetime(&dt).offset().fix()
            });
            if same {
                return None;
            }
        }
        Some(device_id.to_string())
    }

    pub fn clock_differs(account: &str, device_id: &str, now: DateTime<Utc>) -> bool {
        let (Some(saved), Some(device)) = (parse_tz(account), parse_tz(device_id)) else {
            return true;
        };
        now.with_timezone(&saved).offset().fix() != now.with_timezone(&device).offset().fix()
    }
}

/// What stays true about someone's history when their time zone or sleep hours change.
pub struct Moved;

impl Moved {
    /// Freezes each check-in's local hour so an afternoon craving stays an afternoon craving after travel.
    pub fn freeze(check_ins: &[CheckIn], from: Tz) -> Vec<CheckIn> {
        check_ins
            .iter()
            .cloned()
            .map(|mut c| {
                c.local_hour = Some(c.hour_in(from));
                c
            })
            .collect()
    }

    /// After new sleep hours, older check-ins don't count for hours someone is now usually asleep.
    pub fn fitting(
        check_ins: &[CheckIn],
        profile: &OnboardingProfile,
        hours_changed_at: Option<DateTime<FixedOffset>>,
    ) -> Vec<CheckIn> {
        let Some(changed) = hours_changed_at else {
            return check_ins.to_vec();
        };
        let tz = profile.time_zone();
        check_ins
            .iter()
            .filter(|c| c.at >= changed || profile.is_awake(c.hour_in(tz)))
            .cloned()
            .collect()
    }

    /// Rule IDs whose hours differ between `before` and `after`.
    pub fn rules(before: &OnboardingProfile, after: &OnboardingProfile) -> HashSet<String> {
        fn hours_map(p: &OnboardingProfile) -> BTreeMap<String, Vec<i32>> {
            ArchetypeCatalog::all()
                .iter()
                .flat_map(|a| a.windows(p))
                .map(|w| (w.id, w.hours))
                .collect()
        }
        let now = hours_map(after);
        hours_map(before)
            .into_iter()
            .filter(|(k, v)| now.get(k) != Some(v))
            .map(|(k, _)| k)
            .collect()
    }
}
