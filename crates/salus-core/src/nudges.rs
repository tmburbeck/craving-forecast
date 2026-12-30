//! Nudge planning, notification choices, and feedback processing.

use std::collections::{HashMap, HashSet};
use chrono::{DateTime, Duration, FixedOffset, NaiveTime};
use serde::{Deserialize, Serialize};

use crate::forecasting::{CravingWindow, Forecast};
use crate::models::{
    local_to_offset, CheckIn, CheckInSource, CravingType, FeedbackVerdict, NudgeStyle,
    OnboardingProfile, RuleStats, Trigger,
};

#[derive(Debug, Clone, PartialEq)]
pub struct Nudge {
    pub send_at: DateTime<FixedOffset>,
    pub zone: CravingWindow,
    pub title: String,
    pub body: String,
    pub tips: Vec<String>,
}

pub struct NudgePlanner;

impl NudgePlanner {
    pub const LEAD_MINUTES: i64 = 30;

    fn snacks(craving_type: CravingType) -> &'static [&'static str] {
        match craving_type {
            CravingType::Sweet => &[
                "Yogurt with frozen berries",
                "Apple slices with peanut butter",
                "Dates or dried mango with nuts",
            ],
            CravingType::Salty => &[
                "Popcorn with any seasoning you like",
                "Crackers and cheese",
                "Edamame with sea salt",
            ],
            CravingType::Both => &[
                "Trail mix with a bit of everything",
                "Yogurt with granola",
                "Toast with your favorite topping",
            ],
        }
    }

    fn actions(ctx: Trigger, dark: bool) -> &'static [&'static str] {
        if dark {
            match ctx {
                Trigger::Slump => {
                    return &[
                        "A stretch or a little fresh air",
                        "Something to eat, if your last meal feels like a while ago",
                    ];
                }
                Trigger::Sleep => {
                    return &[
                        "An easy meal you don't have to think about",
                        "A quiet few minutes, or a rest if you can get one",
                    ];
                }
                _ => {}
            }
        }
        match ctx {
            Trigger::Slump => &[
                "A few minutes of daylight or fresh air",
                "Something to eat, if lunch feels like a while ago",
            ],
            Trigger::Stress => &[
                "A few slow breaths before the next thing",
                "A quiet moment that's just for you",
            ],
            Trigger::Tv => &[
                "Something you really enjoy eating, if you want it",
                "Something for your hands: tea, a puzzle, some knitting",
            ],
            Trigger::Sleep => &[
                "An easy meal you don't have to think about",
                "A little daylight, or a rest if you can get one",
            ],
            Trigger::Bored => &[
                "A change of room or a step outside",
                "Music, a call, or something you've been meaning to start",
            ],
            Trigger::Gap => &[
                "Something to eat now, with no need to wait",
                "Something easy to eat within reach",
            ],
            Trigger::Social => &[
                "Whatever looks good to you, at your own pace",
                "A bite before you go, if you're already hungry",
            ],
            Trigger::Late => &[
                "A bedtime snack, if you're hungry",
                "Something restful: a shower, a book, the lights down low",
            ],
        }
    }

    fn title_for(zone: &CravingWindow) -> &'static str {
        let h = zone.start_hour.rem_euclid(24);
        match (zone.context, h) {
            (Trigger::Slump, 0..=11 | 18..=23) => "Energy dip ahead",
            (Trigger::Late, 5..=16) => "Wind-down window ahead",
            (Trigger::Slump, _) => "Afternoon slump ahead",
            (Trigger::Stress, _) => "Stress window coming up",
            (Trigger::Tv, _) => "Screen-time window ahead",
            (Trigger::Sleep, _) => "Short-sleep day: heads up",
            (Trigger::Bored, _) => "Boredom window ahead",
            (Trigger::Gap, _) => "Long gap coming: eat first",
            (Trigger::Social, _) => "Social eating window",
            (Trigger::Late, _) => "Late-evening window ahead",
        }
    }

    pub fn tips_for(p: &OnboardingProfile, ctx: Trigger, turn: i32, dark: bool) -> Vec<String> {
        fn own_first(own: &[String], ideas: &[&str], turn: i32) -> Vec<String> {
            let mut out = Vec::new();
            if !own.is_empty() {
                let offset = turn.rem_euclid(own.len() as i32) as usize;
                for i in 0..own.len() {
                    out.push(own[(offset + i) % own.len()].clone());
                }
            }
            for &idea in ideas {
                out.push(idea.to_string());
            }
            out
        }

        let own_foods = p
            .go_tos
            .as_ref()
            .map(|g| g.foods.as_slice())
            .unwrap_or(&[]);
        let own_acts = p
            .go_tos
            .as_ref()
            .map(|g| g.activities.as_slice())
            .unwrap_or(&[]);

        let s = own_first(own_foods, Self::snacks(p.craving_type), turn);
        let actions = Self::actions(ctx, dark);
        // After a long gap the answer is food, so nothing else replaces it.
        let a = if ctx == Trigger::Gap {
            actions.iter().map(|x| (*x).to_string()).collect()
        } else {
            own_first(own_acts, actions, turn)
        };

        match p.nudge_style {
            NudgeStyle::Snack => vec![s[0].clone(), s[1].clone(), a[0].clone()],
            NudgeStyle::Distract => vec![a[0].clone(), a[1].clone(), s[0].clone()],
            NudgeStyle::Mix => vec![s[0].clone(), a[0].clone(), a[1].clone()],
        }
    }

    /// One nudge per zone, 30 minutes before it starts, in the user's time zone. None while asleep.
    pub fn plan(p: &OnboardingProfile, f: &Forecast, quiet_hunger: bool) -> Vec<Nudge> {
        let tz = p.time_zone();
        let lead = Duration::minutes(Self::LEAD_MINUTES);
        let day_num = f.date.num_days_from_ce();

        f.zones
            .iter()
            .filter(|z| p.is_awake((z.start_hour + 23).rem_euclid(24)))
            .map(|z| {
                let mut local = f
                    .date
                    .and_time(NaiveTime::from_hms_opt(z.start_hour.rem_euclid(24) as u32, 0, 0).unwrap());
                if z.start_hour >= 24 {
                    local += Duration::days(1);
                }
                let start = local_to_offset(tz, local);
                let h24 = z.start_hour.rem_euclid(24);
                let dark = !(7..18).contains(&h24);
                let tips = Self::tips_for(p, z.context, day_num + z.start_hour, dark);
                let quiet_note = if quiet_hunger {
                    " If it's been a while since you ate, eat then too."
                } else {
                    ""
                };
                let body = format!(
                    "Your {} window starts in 30 minutes. If you're hungry, eat.{} One idea: {}.",
                    z.label(),
                    quiet_note,
                    tips[0]
                );
                Nudge {
                    send_at: start - lead,
                    zone: z.clone(),
                    title: Self::title_for(z).into(),
                    body,
                    tips,
                }
            })
            .collect()
    }
}

use chrono::Datelike;

fn default_true() -> bool {
    true
}

/// Which notifications someone wants, on every device, and until when they've paused them.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct NotificationChoices {
    #[serde(default = "default_true")]
    pub heads_ups: bool,
    #[serde(default = "default_true")]
    pub checkout: bool,
    #[serde(default)]
    pub paused_until: Option<DateTime<FixedOffset>>,
}

impl Default for NotificationChoices {
    fn default() -> Self {
        Self {
            heads_ups: true,
            checkout: true,
            paused_until: None,
        }
    }
}

impl NotificationChoices {
    pub fn pause_duration() -> Duration {
        Duration::days(1)
    }

    pub fn paused_at(&self, at: DateTime<FixedOffset>) -> bool {
        self.paused_until.is_some_and(|until| at < until)
    }

    pub fn sends_heads_up(&self, at: DateTime<FixedOffset>) -> bool {
        self.heads_ups && !self.paused_at(at)
    }

    pub fn sends_checkout(&self, at: DateTime<FixedOffset>) -> bool {
        self.checkout && !self.paused_at(at)
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct FeedbackResult {
    pub rule_stats: HashMap<String, RuleStats>,
    pub new_check_ins: Vec<CheckIn>,
}

pub struct FeedbackProcessor;

impl FeedbackProcessor {
    pub const CONFIRM_WEIGHT: f64 = 3.0;
    pub const MISS_WEIGHT: f64 = 2.0;

    pub fn apply(
        profile: &OnboardingProfile,
        forecast: &Forecast,
        zone: &CravingWindow,
        verdict: FeedbackVerdict,
        current: &HashMap<String, RuleStats>,
    ) -> FeedbackResult {
        let tz = profile.time_zone();
        let at = |hour: i32| {
            let local = forecast
                .date
                .and_time(NaiveTime::from_hms_opt(hour.rem_euclid(24) as u32, 30, 0).unwrap());
            local_to_offset(tz, local)
        };

        let zone_hours: HashSet<i32> = zone.hours.iter().copied().collect();
        let mut stats = current.clone();
        for r in &forecast.rules {
            if r.window.hours.iter().any(|h| zone_hours.contains(h)) {
                let s = stats.entry(r.window.id.clone()).or_default();
                match verdict {
                    FeedbackVerdict::Accurate => s.accurate += 1,
                    FeedbackVerdict::Missed => s.missed += 1,
                }
            }
        }

        let new_check_ins = zone
            .hours
            .iter()
            .map(|&h| match verdict {
                FeedbackVerdict::Accurate => CheckIn {
                    at: at(h),
                    level: 7,
                    context: vec![zone.context],
                    weight: Self::CONFIRM_WEIGHT,
                    source: CheckInSource::Feedback,
                    cues: None,
                    mood: None,
                    local_hour: None,
                },
                FeedbackVerdict::Missed => CheckIn {
                    at: at(h),
                    level: 2,
                    context: Vec::new(),
                    weight: Self::MISS_WEIGHT,
                    source: CheckInSource::Feedback,
                    cues: None,
                    mood: None,
                    local_hour: None,
                },
            })
            .collect();

        FeedbackResult {
            rule_stats: stats,
            new_check_ins,
        }
    }
}
