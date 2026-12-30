//! Layer 2 (daily context) and Layer 3 (Bayesian personalization + craving windows).

use std::collections::HashMap;
use chrono::{Datelike, NaiveDate, NaiveTime, Weekday};
use chrono_tz::Tz;

use crate::archetypes::{ActiveRule, ArchetypeMatch, ArchetypeMatcher, BaselineBuilder, Hours};
use crate::models::{
    local_to_offset, ActivityLevel, CheckIn, DailyContext, OnboardingProfile, RuleStats,
    SleepQuality, Trigger,
};

#[derive(Debug, Clone, PartialEq)]
pub struct HourAdjustment {
    pub hours: Vec<i32>,
    pub amount: f64,
    pub context: Trigger,
}

#[derive(Debug, Clone, PartialEq)]
pub struct ContextFactor {
    pub label: String,
    pub multiplier: f64,
    pub adjustments: Vec<HourAdjustment>,
}

pub struct ContextSignals;

impl ContextSignals {
    pub fn for_day(
        p: &OnboardingProfile,
        day: Weekday,
        context: Option<&DailyContext>,
    ) -> Vec<ContextFactor> {
        let mut factors = Vec::new();
        let wake = p.wake_hour;
        let work_end = p.work_end_hour();
        let bed = p.bed_hour_extended();

        if day == Weekday::Fri {
            factors.push(ContextFactor {
                label: "Friday evening: end-of-week fatigue".into(),
                multiplier: 1.0,
                adjustments: vec![HourAdjustment {
                    hours: Hours::range(17, 22),
                    amount: 0.15,
                    context: Trigger::Social,
                }],
            });
        }
        if day == Weekday::Sun {
            factors.push(ContextFactor {
                label: "Sunday afternoon: low structure, week-ahead stress".into(),
                multiplier: 1.0,
                adjustments: vec![HourAdjustment {
                    hours: Hours::range(13, 17),
                    amount: 0.15,
                    context: Trigger::Bored,
                }],
            });
        }

        let Some(c) = context else {
            return factors;
        };

        match c.sleep {
            Some(SleepQuality::Poor) => factors.push(ContextFactor {
                label: "Short on sleep: cravings often feel stronger".into(),
                multiplier: 1.2,
                adjustments: vec![HourAdjustment {
                    hours: Hours::range(wake + 7, wake + 8),
                    amount: 0.12,
                    context: Trigger::Sleep,
                }],
            }),
            Some(SleepQuality::Good) => factors.push(ContextFactor {
                label: "Rested: cravings may be quieter today".into(),
                multiplier: 0.92,
                adjustments: Vec::new(),
            }),
            _ => {}
        }

        if c.back_to_back_meetings {
            factors.push(ContextFactor {
                label: "Back-to-back meetings: cravings may show up after work and tonight".into(),
                multiplier: 1.0,
                adjustments: vec![
                    HourAdjustment {
                        hours: Hours::range(work_end, work_end + 1),
                        amount: 0.20,
                        context: Trigger::Stress,
                    },
                    HourAdjustment {
                        hours: Hours::range(bed - 2, bed - 1),
                        amount: 0.10,
                        context: Trigger::Late,
                    },
                ],
            });
        }

        match c.activity {
            Some(ActivityLevel::High) => factors.push(ContextFactor {
                label: "Active day: expect to be hungrier later, and eat when you are".into(),
                multiplier: 1.0,
                adjustments: vec![HourAdjustment {
                    hours: Hours::range(work_end + 1, work_end + 2),
                    amount: 0.10,
                    context: Trigger::Gap,
                }],
            }),
            Some(ActivityLevel::Low) => factors.push(ContextFactor {
                label: "Low activity: more idle time".into(),
                multiplier: 1.0,
                adjustments: vec![HourAdjustment {
                    hours: Hours::range(wake + 8, wake + 10),
                    amount: 0.06,
                    context: Trigger::Bored,
                }],
            }),
            _ => {}
        }

        factors
    }
}

/// Ceiling on how much of the forecast personal data may drive: day 1 → 0, day 7 → 0.5, day 14 → 1.
pub struct PersonalizationSchedule;

impl PersonalizationSchedule {
    pub const K: f64 = 2.0;

    pub fn ceiling(day: i32) -> f64 {
        if day <= 1 {
            0.0
        } else if day <= 7 {
            (day - 1) as f64 / 12.0
        } else if day < 14 {
            0.5 + (day - 7) as f64 / 14.0
        } else {
            1.0
        }
    }

    pub fn phase(day: i32) -> &'static str {
        if day <= 1 {
            "Starting patterns"
        } else if day <= 7 {
            "Starting patterns + today's signals"
        } else if day < 14 {
            "Learning your days"
        } else {
            "Personal patterns"
        }
    }

    pub fn confidence(n: f64) -> f64 {
        n / (n + Self::K)
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct PersonalEstimate {
    pub effective_count: f64,
    pub mean: f64,
    pub top_context: Option<Trigger>,
}

pub struct PersonalEstimator;

impl PersonalEstimator {
    /// Weighted mean craving level (0–1) near an hour; check-ins one hour away count half.
    pub fn at(hour: i32, check_ins: &[CheckIn], tz: Tz) -> PersonalEstimate {
        let mut n = 0.0_f64;
        let mut sum = 0.0_f64;
        let mut ctx_order: Vec<(Trigger, f64)> = Vec::new();
        for c in check_ins {
            let h = c.hour_in(tz);
            let d = (h - hour).rem_euclid(24).min((hour - h).rem_euclid(24));
            let wt = match d {
                0 => 1.0,
                1 => 0.5,
                _ => 0.0,
            } * c.weight;
            if wt == 0.0 {
                continue;
            }
            n += wt;
            sum += wt * c.level as f64 / 10.0;
            for &t in &c.context {
                if let Some(entry) = ctx_order.iter_mut().find(|(k, _)| *k == t) {
                    entry.1 += wt;
                } else {
                    ctx_order.push((t, wt));
                }
            }
        }
        let top_context = ctx_order
            .into_iter()
            .max_by(|a, b| a.1.total_cmp(&b.1))
            .map(|(k, _)| k);
        PersonalEstimate {
            effective_count: n,
            mean: if n > 0.0 { sum / n } else { 0.0 },
            top_context,
        }
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct HourForecast {
    pub hour: i32,
    pub risk: f64,
    pub baseline: f64,
    pub personal_weight: f64,
    pub effective_count: f64,
    pub context: Trigger,
    pub own_level: f64,
}

/// A detected craving window (named `DangerZone` in the original C# engine).
#[derive(Debug, Clone, PartialEq)]
pub struct CravingWindow {
    pub start_hour: i32,
    pub end_hour: i32,
    pub context: Trigger,
    pub peak: f64,
    pub hours: Vec<i32>,
}

impl CravingWindow {
    pub fn label(&self) -> String {
        format!(
            "{}–{}",
            Hours::format(self.start_hour),
            Hours::format(self.end_hour + 1)
        )
    }
}

/// Backwards-friendly alias while migrating terminology.
pub type DangerZone = CravingWindow;

#[derive(Debug, Clone, PartialEq)]
pub struct Forecast {
    pub date: NaiveDate,
    pub day: i32,
    pub phase: String,
    pub ceiling: f64,
    pub personal_share: f64,
    pub archetypes: Vec<ArchetypeMatch>,
    pub rules: Vec<ActiveRule>,
    pub factors: Vec<ContextFactor>,
    pub hours: Vec<HourForecast>,
    pub zones: Vec<CravingWindow>,
}

pub struct ForecastEngine;

impl ForecastEngine {
    pub fn build(
        profile: &OnboardingProfile,
        date: NaiveDate,
        context: Option<&DailyContext>,
        check_ins: &[CheckIn],
        rule_stats: &HashMap<String, RuleStats>,
    ) -> Forecast {
        let day = (date - profile.start_date).num_days() as i32 + 1;
        let ceiling = PersonalizationSchedule::ceiling(day);
        let dow = date.weekday();
        let tz = profile.time_zone();

        let baseline = BaselineBuilder::build(profile, dow, rule_stats);
        let factors = ContextSignals::for_day(profile, dow, context);
        let mult = factors.iter().fold(1.0_f64, |m, f| m * f.multiplier);
        let mut add = [0.0_f64; 24];
        let mut add_ctx = [None; 24];
        for adj in factors.iter().flat_map(|f| &f.adjustments) {
            for &h in &adj.hours {
                let idx = h as usize;
                add[idx] += adj.amount;
                if adj.amount >= 0.2 || (adj.amount >= 0.12 && baseline.context[idx].is_none()) {
                    add_ctx[idx] = Some(adj.context);
                }
            }
        }

        // Only check-ins before the end of this date can inform it.
        let midnight = date
            .succ_opt()
            .expect("valid next date")
            .and_time(NaiveTime::MIN);
        let end_of_day = local_to_offset(tz, midnight);
        let usable: Vec<CheckIn> = check_ins
            .iter()
            .filter(|c| c.at < end_of_day)
            .cloned()
            .collect();

        let mut hours = Vec::with_capacity(24);
        for h in 0..24 {
            let p = PersonalEstimator::at(h as i32, &usable, tz);
            let w_p = ceiling * PersonalizationSchedule::confidence(p.effective_count);
            let blended = (1.0 - w_p) * baseline.risk[h] + w_p * p.mean;
            let risk = if profile.is_awake(h as i32) || p.effective_count > 0.0 {
                (blended * mult + add[h]).clamp(0.0, 1.0)
            } else {
                0.0
            };
            let ctx = add_ctx[h]
                .or_else(|| {
                    if w_p > 0.5 {
                        p.top_context
                    } else {
                        None
                    }
                })
                .or(baseline.context[h])
                .unwrap_or(if h >= 18 {
                    Trigger::Late
                } else {
                    Trigger::Slump
                });
            hours.push(HourForecast {
                hour: h as i32,
                risk,
                baseline: baseline.risk[h],
                personal_weight: w_p,
                effective_count: p.effective_count,
                context: ctx,
                own_level: p.mean,
            });
        }

        let awake: Vec<&HourForecast> = hours
            .iter()
            .filter(|x| profile.is_awake(x.hour))
            .collect();
        let personal_share = if awake.is_empty() {
            0.0
        } else {
            awake.iter().map(|x| x.personal_weight).sum::<f64>() / awake.len() as f64
        };

        let zones = ZoneDetector::detect(&hours);
        Forecast {
            date,
            day,
            phase: PersonalizationSchedule::phase(day).into(),
            ceiling,
            personal_share,
            archetypes: ArchetypeMatcher::match_profile(profile),
            rules: baseline.rules,
            factors,
            hours,
            zones,
        }
    }
}

pub struct ZoneDetector;

impl ZoneDetector {
    pub const THRESHOLD: f64 = 0.55;

    pub fn detect(hours: &[HourForecast]) -> Vec<CravingWindow> {
        let mut spans: Vec<(i32, i32)> = Vec::new();
        for i in 0..24 {
            if hours[i].risk < Self::THRESHOLD {
                continue;
            }
            if let Some(last) = spans.last_mut() {
                if last.1 == i as i32 - 1 {
                    last.1 = i as i32;
                    continue;
                }
            }
            spans.push((i as i32, i as i32));
        }

        // Merge a zone that runs through midnight.
        if spans.len() > 1 && spans[0].0 == 0 && spans.last().unwrap().1 == 23 {
            let first = spans.remove(0);
            let last = spans.last_mut().unwrap();
            last.1 = first.1 + 24;
        }

        // Always show the single highest-pull hour so day 1 is never empty.
        if spans.is_empty() {
            if let Some(top) = hours.iter().max_by(|a, b| a.risk.total_cmp(&b.risk)) {
                if top.risk > 0.0 {
                    spans.push((top.hour, top.hour));
                }
            }
        }

        spans
            .into_iter()
            .map(|(start, end)| {
                let hs = Hours::range(start, end);
                let mut sums: Vec<(Trigger, f64)> = Vec::new();
                for &h in &hs {
                    let hf = &hours[h as usize];
                    if let Some(e) = sums.iter_mut().find(|(k, _)| *k == hf.context) {
                        e.1 += hf.risk;
                    } else {
                        sums.push((hf.context, hf.risk));
                    }
                }
                let context = sums
                    .into_iter()
                    .max_by(|a, b| a.1.total_cmp(&b.1))
                    .map(|(k, _)| k)
                    .unwrap_or(Trigger::Slump);
                let peak = hs
                    .iter()
                    .map(|&h| hours[h as usize].risk)
                    .fold(0.0_f64, f64::max);
                CravingWindow {
                    start_hour: start,
                    end_hour: end,
                    context,
                    peak,
                    hours: hs,
                }
            })
            .collect()
    }
}
