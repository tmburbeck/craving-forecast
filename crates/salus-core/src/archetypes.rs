//! Layer 1: rule-based archetypes, circadian baseline, night-shift wording, and rule trust.

use std::collections::HashMap;
use chrono::Weekday;

use crate::models::{
    GrazeDriver, MealTime, OnboardingProfile, RuleStats, SkippedMeal, Trigger, WorkSchedule,
};

pub struct Hours;

impl Hours {
    /// Inclusive hour range that wraps past midnight, e.g. `range(22, 25)` -> `[22, 23, 0, 1]`.
    pub fn range(from: i32, to: i32) -> Vec<i32> {
        (from..=to).map(|h| h.rem_euclid(24)).collect()
    }

    /// Formats an hour as `"3 PM"` or `"12 AM"`.
    pub fn format(hour: i32) -> String {
        let h = hour.rem_euclid(24);
        let h12 = if h % 12 == 0 { 12 } else { h % 12 };
        let suffix = if h < 12 { "AM" } else { "PM" };
        format!("{h12} {suffix}")
    }
}

/// A baseline rule: elevated pull during these hours, for this reason.
#[derive(Debug, Clone, PartialEq)]
pub struct RuleWindow {
    pub id: String,
    pub name: String,
    pub hours: Vec<i32>,
    pub strength: f64,
    pub context: Trigger,
    pub days: Option<Vec<Weekday>>,
}

#[derive(Debug, Clone)]
pub struct ArchetypeDef {
    pub id: &'static str,
    pub name: &'static str,
    pub description: &'static str,
}

#[derive(Debug, Clone, PartialEq)]
pub struct Archetype {
    pub id: String,
    pub name: String,
    pub description: String,
}

impl Archetype {
    pub fn score(&self, p: &OnboardingProfile) -> f64 {
        let b = |x: bool| if x { 1.0 } else { 0.0 };
        match self.id.as_str() {
            "slump" => {
                1.0 + b(p.largest_meal == MealTime::Lunch)
                    + b(p.skip == SkippedMeal::Breakfast)
                    + 2.0 * b(p.has(Trigger::Slump))
                    + b(p.has(Trigger::Sleep))
            }
            "revenge" => {
                1.0 + 2.0 * b(p.graze == GrazeDriver::Fatigue)
                    + 2.0 * b(p.has(Trigger::Late))
                    + b(p.has(Trigger::Tv))
                    + 2.0 * b(p.largest_meal == MealTime::Late)
            }
            "decompress" => {
                2.0 * b(p.graze == GrazeDriver::Stress)
                    + 2.0 * b(p.has(Trigger::Stress))
                    + b(matches!(
                        p.schedule,
                        WorkSchedule::Office
                            | WorkSchedule::Early
                            | WorkSchedule::Evening
                            | WorkSchedule::Night
                    ))
            }
            "backload" => {
                2.0 * b(p.skip == SkippedMeal::Breakfast)
                    + b(matches!(p.largest_meal, MealTime::Dinner | MealTime::Late))
                    + 2.0 * b(p.has(Trigger::Gap))
            }
            "grazer" => {
                2.0 * b(p.graze == GrazeDriver::Boredom)
                    + 2.0 * b(p.has(Trigger::Bored))
                    + 2.0 * b(p.schedule == WorkSchedule::Remote)
                    + 0.5 * b(p.has(Trigger::Tv))
            }
            "weekend" => 0.5 + 2.0 * b(p.has(Trigger::Social)),
            _ => 0.0,
        }
    }

    pub fn windows(&self, p: &OnboardingProfile) -> Vec<RuleWindow> {
        let bed = p.bed_hour_extended();
        let work_end = p.work_end_hour();
        match self.id.as_str() {
            "slump" => vec![RuleWindow {
                id: "slump".into(),
                name: "Afternoon dip".into(),
                hours: Hours::range(p.wake_hour + 7, p.wake_hour + 8),
                strength: 0.40,
                context: Trigger::Slump,
                days: None,
            }],
            "revenge" => vec![RuleWindow {
                id: "revenge".into(),
                name: "Late-evening wind-down".into(),
                hours: Hours::range(bed - 2, bed - 1),
                strength: 0.44,
                context: Trigger::Late,
                days: None,
            }],
            "decompress" => vec![RuleWindow {
                id: "decompress".into(),
                name: "After-work unwind".into(),
                hours: Hours::range(work_end, work_end + 2),
                strength: 0.40,
                context: Trigger::Stress,
                days: None,
            }],
            "backload" => vec![
                RuleWindow {
                    id: "backload-gap".into(),
                    name: "Hunger later in the day: midday gap".into(),
                    hours: Hours::range(p.wake_hour + 4, p.wake_hour + 6),
                    strength: 0.32,
                    context: Trigger::Gap,
                    days: None,
                },
                RuleWindow {
                    id: "backload-eve".into(),
                    name: "Hunger later in the day: evening".into(),
                    hours: Hours::range(bed - 5, bed - 4),
                    strength: 0.22,
                    context: Trigger::Gap,
                    days: None,
                },
            ],
            "grazer" => vec![
                RuleWindow {
                    id: "graze-pm".into(),
                    name: "Quiet time at home: afternoon".into(),
                    hours: Hours::range(p.wake_hour + 8, p.wake_hour + 10),
                    strength: 0.30,
                    context: Trigger::Bored,
                    days: None,
                },
                RuleWindow {
                    id: "graze-eve".into(),
                    name: "Quiet time at home: evening".into(),
                    hours: Hours::range(bed - 4, bed - 3),
                    strength: 0.24,
                    context: Trigger::Tv,
                    days: None,
                },
            ],
            "weekend" => vec![RuleWindow {
                id: "weekend".into(),
                name: "Weekends".into(),
                hours: Hours::range(12, 21),
                strength: 0.24,
                context: Trigger::Social,
                days: Some(vec![Weekday::Fri, Weekday::Sat, Weekday::Sun]),
            }],
            _ => Vec::new(),
        }
    }
}

pub struct ArchetypeCatalog;

impl ArchetypeCatalog {
    pub fn all() -> Vec<Archetype> {
        vec![
            Archetype {
                id: "slump".into(),
                name: "Afternoon dip".into(),
                description: "Energy dips 2–3 hours after lunch, and something sweet or a coffee sounds good.".into(),
            },
            Archetype {
                id: "revenge".into(),
                name: "Late-evening wind-down".into(),
                description: "The last two hours before bed are finally yours, and a snack is part of winding down.".into(),
            },
            Archetype {
                id: "decompress".into(),
                name: "After-work unwind".into(),
                description: "The end of the workday is when stress and cravings often show up together.".into(),
            },
            Archetype {
                id: "backload".into(),
                name: "Hunger later in the day".into(),
                description: "Light or skipped early meals push hunger into the afternoon and evening.".into(),
            },
            Archetype {
                id: "grazer".into(),
                name: "Quiet time at home".into(),
                description: "Unstructured time at home makes the kitchen more tempting.".into(),
            },
            Archetype {
                id: "weekend".into(),
                name: "Weekends".into(),
                description: "Structure loosens Friday to Sunday; social meals and long afternoons bring more cravings.".into(),
            },
        ]
    }

    pub fn circadian() -> RuleWindow {
        RuleWindow {
            id: "circadian".into(),
            name: "Evening appetite rise".into(),
            hours: Hours::range(19, 22),
            strength: 0.12,
            context: Trigger::Late,
            days: None,
        }
    }
}

/// Same patterns renamed for someone who wakes at noon or later.
pub struct NightNames;

impl NightNames {
    pub fn for_archetype(p: &OnboardingProfile, mut a: Archetype) -> Archetype {
        if !p.up_at_night() {
            return a;
        }
        match a.id.as_str() {
            "slump" => {
                a.name = "Mid-shift dip".into();
                a.description = "Energy dips about seven hours after waking, and something sweet or a coffee sounds good.".into();
            }
            "revenge" => {
                a.name = "Wind-down before bed".into();
                a.description = "The last two hours before bed are finally yours, and a snack is part of winding down.".into();
            }
            "backload" => {
                a.name = "Hunger later in your day".into();
                a.description = "Light or skipped early meals push hunger into the later hours you're up.".into();
            }
            _ => {}
        }
        a
    }

    pub fn for_rule(p: &OnboardingProfile, mut w: RuleWindow) -> RuleWindow {
        if !p.up_at_night() {
            return w;
        }
        let renamed = match w.id.as_str() {
            "slump" => Some("Mid-shift dip"),
            "revenge" => Some("Wind-down before bed"),
            "backload-gap" => Some("Hunger later in your day: a long gap"),
            "backload-eve" => Some("Hunger later in your day: before bed"),
            "graze-pm" => Some("Quiet time at home: midway"),
            "graze-eve" => Some("Quiet time at home: before bed"),
            _ => None,
        };
        if let Some(name) = renamed {
            w.name = name.into();
        }
        w
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct ArchetypeMatch {
    pub archetype: Archetype,
    pub score: f64,
    pub strength: f64,
}

pub struct ArchetypeMatcher;

impl ArchetypeMatcher {
    /// Returns up to three archetypes scoring at least 2 and at least half of the top score.
    pub fn match_profile(profile: &OnboardingProfile) -> Vec<ArchetypeMatch> {
        let mut scored: Vec<(Archetype, f64)> = ArchetypeCatalog::all()
            .into_iter()
            .map(|a| {
                let s = a.score(profile);
                (a, s)
            })
            .collect();
        // Stable descending sort matches LINQ OrderByDescending.
        scored.sort_by(|a, b| b.1.total_cmp(&a.1));
        let top = scored[0].1.max(1.0);
        scored
            .into_iter()
            .filter(|(_, s)| *s >= 2.0 && *s >= 0.5 * top)
            .take(3)
            .map(|(a, s)| ArchetypeMatch {
                archetype: NightNames::for_archetype(profile, a),
                score: s,
                strength: s / top,
            })
            .collect()
    }
}

/// Beta(3 + accurate, 1 + 1.5 * missed) normalized so no feedback has weight 1.0.
pub struct RuleTrust;

impl RuleTrust {
    pub const PRIOR_ALPHA: f64 = 3.0;
    pub const PRIOR_BETA: f64 = 1.0;
    pub const MISS_WEIGHT: f64 = 1.5;
    pub const PHASE_OUT_BELOW: f64 = 0.4;

    pub fn weight(stats: Option<&RuleStats>) -> f64 {
        let s = stats.copied().unwrap_or_default();
        let a = Self::PRIOR_ALPHA + s.accurate as f64;
        let b = Self::PRIOR_BETA + s.missed as f64 * Self::MISS_WEIGHT;
        let prior_mean = Self::PRIOR_ALPHA / (Self::PRIOR_ALPHA + Self::PRIOR_BETA);
        (a / (a + b) / prior_mean).min(1.3)
    }

    pub fn is_phased_out(stats: Option<&RuleStats>) -> bool {
        Self::weight(stats) < Self::PHASE_OUT_BELOW
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct ActiveRule {
    pub window: RuleWindow,
    pub weight: f64,
    pub phased_out: bool,
}

#[derive(Debug, Clone, PartialEq)]
pub struct Baseline {
    pub rules: Vec<ActiveRule>,
    pub risk: [f64; 24],
    pub context: [Option<Trigger>; 24],
}

pub struct BaselineBuilder;

impl BaselineBuilder {
    pub const AWAKE_FLOOR: f64 = 0.18;

    pub fn build(
        profile: &OnboardingProfile,
        day: Weekday,
        stats: &HashMap<String, RuleStats>,
    ) -> Baseline {
        let mut windows = vec![ArchetypeCatalog::circadian()];
        for m in ArchetypeMatcher::match_profile(profile) {
            for mut w in m.archetype.windows(profile) {
                if w.days.as_ref().is_none_or(|days| days.contains(&day)) {
                    w = NightNames::for_rule(profile, w);
                    w.strength *= m.strength;
                    windows.push(w);
                }
            }
        }

        let rules: Vec<ActiveRule> = windows
            .into_iter()
            .map(|w| {
                let s = stats.get(&w.id);
                ActiveRule {
                    weight: RuleTrust::weight(s),
                    phased_out: RuleTrust::is_phased_out(s),
                    window: w,
                }
            })
            .collect();

        let mut risk = [0.0_f64; 24];
        let mut ctx = [None; 24];
        let mut best = [0.0_f64; 24];
        for h in 0..24 {
            risk[h] = if profile.is_awake(h as i32) {
                Self::AWAKE_FLOOR
            } else {
                0.0
            };
        }

        for r in rules.iter().filter(|r| !r.phased_out) {
            for &h in &r.window.hours {
                let idx = h as usize;
                let v = r.window.strength * r.weight;
                risk[idx] += v;
                if v > best[idx] {
                    best[idx] = v;
                    ctx[idx] = Some(r.window.context);
                }
            }
        }

        for h in 0..24 {
            risk[h] = if profile.is_awake(h as i32) {
                risk[h].min(1.0)
            } else {
                0.0
            };
        }

        Baseline {
            rules,
            risk,
            context: ctx,
        }
    }
}
