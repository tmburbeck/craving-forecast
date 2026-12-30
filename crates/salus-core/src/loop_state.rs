//! Hunger, fullness, moods, cues, consent, and wave follow-up loops.

use chrono::{DateTime, Duration, FixedOffset};
use serde::{Deserialize, Serialize};
use uuid::Uuid;

use crate::helping::Help;
use crate::models::Trigger;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum PhysicalHunger {
    Yes,
    No,
    NotSure,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum LoopChoice {
    Ate,
    Waited,
    Skipped,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum FollowUpAnswer {
    Better,
    Same,
    NotAsGood,
    NotSure,
    Stronger,
    Weaker,
    Passed,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum BodyFeeling {
    VeryHungry,
    Hungry,
    Neutral,
    ComfortablyFull,
    TooFull,
    NotSure,
    Passed,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum MealMoment {
    Before,
    After,
    Anytime,
    EndOfDay,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FullnessAnswer {
    pub at: DateTime<FixedOffset>,
    pub moment: MealMoment,
    pub feeling: BodyFeeling,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct HungerAnswer {
    pub at: DateTime<FixedOffset>,
    pub answer: PhysicalHunger,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CravingLoop {
    pub id: Uuid,
    pub at: DateTime<FixedOffset>,
    pub choice: LoopChoice,
    #[serde(default)]
    pub level: Option<i32>,
    #[serde(default)]
    pub after: Option<FollowUpAnswer>,
    #[serde(default)]
    pub after_at: Option<DateTime<FixedOffset>>,
    #[serde(default)]
    pub helped: Option<Help>,
    #[serde(default)]
    pub helped_own: Option<String>,
}

fn default_covers() -> i32 {
    1
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AnswerConsent {
    pub keep: bool,
    pub at: DateTime<FixedOffset>,
    #[serde(default = "default_covers")]
    pub covers: i32,
}

impl AnswerConsent {
    pub const LATEST: i32 = 3;

    /// `None` when a previous `yes` only covered a shorter list. A `no` stays `Some(false)`.
    pub fn now(&self) -> Option<bool> {
        if self.keep && self.covers < Self::LATEST {
            None
        } else {
            Some(self.keep)
        }
    }
}

pub struct FollowUps;

impl FollowUps {
    pub fn delay() -> Duration {
        Duration::minutes(20)
    }

    pub fn until() -> Duration {
        Duration::hours(4)
    }

    pub fn due(loops: &[CravingLoop], now: DateTime<FixedOffset>) -> Option<&CravingLoop> {
        let latest = loops.iter().max_by_key(|l| l.at)?;
        if latest.after.is_none()
            && now - latest.at >= Self::delay()
            && now - latest.at <= Self::until()
        {
            Some(latest)
        } else {
            None
        }
    }

    pub fn answers_for(choice: LoopChoice) -> &'static [FollowUpAnswer] {
        if choice == LoopChoice::Ate {
            &[
                FollowUpAnswer::Better,
                FollowUpAnswer::Same,
                FollowUpAnswer::NotAsGood,
                FollowUpAnswer::NotSure,
            ]
        } else {
            &[
                FollowUpAnswer::Stronger,
                FollowUpAnswer::Same,
                FollowUpAnswer::Weaker,
            ]
        }
    }

    pub fn fits(choice: LoopChoice, answer: FollowUpAnswer) -> bool {
        answer == FollowUpAnswer::Passed || Self::answers_for(choice).contains(&answer)
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum Mood {
    Calm,
    Stressed,
    Low,
    Lonely,
    Bored,
    Irritable,
    Restless,
}

impl Mood {
    pub const ALL: [Mood; 7] = [
        Mood::Calm,
        Mood::Stressed,
        Mood::Low,
        Mood::Lonely,
        Mood::Bored,
        Mood::Irritable,
        Mood::Restless,
    ];
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum Cue {
    SeeingFood,
    Tv,
    Social,
    ClockTime,
    Growling,
    LowEnergy,
    LongGap,
    PoorSleep,
    UpLate,
}

impl Cue {
    pub const ALL: [Cue; 9] = [
        Cue::SeeingFood,
        Cue::Tv,
        Cue::Social,
        Cue::ClockTime,
        Cue::Growling,
        Cue::LowEnergy,
        Cue::LongGap,
        Cue::PoorSleep,
        Cue::UpLate,
    ];
}

pub struct Cues;

impl Cues {
    pub const OUTSIDE: [Cue; 4] = [Cue::SeeingFood, Cue::Tv, Cue::Social, Cue::ClockTime];
    pub const BODY: [Cue; 5] = [
        Cue::Growling,
        Cue::LowEnergy,
        Cue::LongGap,
        Cue::PoorSleep,
        Cue::UpLate,
    ];

    pub fn needs_permission(cue: Cue) -> bool {
        cue == Cue::Growling
    }

    pub fn unclear(mood: Option<Mood>) -> bool {
        matches!(mood, Some(Mood::Irritable | Mood::Restless))
    }

    pub fn sounds_like_hunger(cues: &[Cue]) -> bool {
        cues.iter()
            .any(|c| matches!(c, Cue::Growling | Cue::LongGap))
    }

    pub fn context(cues: &[Cue], mood: Option<Mood>, hour: i32) -> Vec<Trigger> {
        let mut out = Vec::new();
        for &c in cues {
            let t = match c {
                Cue::Tv => Some(Trigger::Tv),
                Cue::Social => Some(Trigger::Social),
                Cue::LongGap => Some(Trigger::Gap),
                Cue::PoorSleep => Some(Trigger::Sleep),
                Cue::UpLate => Some(Trigger::Late),
                Cue::LowEnergy if (11..18).contains(&hour) => Some(Trigger::Slump),
                _ => None,
            };
            if let Some(tr) = t {
                if !out.contains(&tr) {
                    out.push(tr);
                }
            }
        }
        let mt = match mood {
            Some(Mood::Stressed) => Some(Trigger::Stress),
            Some(Mood::Bored) => Some(Trigger::Bored),
            _ => None,
        };
        if let Some(tr) = mt {
            if !out.contains(&tr) {
                out.push(tr);
            }
        }
        out
    }
}

/// Legacy evening question retained so older saved accounts keep deserializing cleanly.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum NightAnswer {
    Noticed,
    DidntNotice,
    Passed,
}
