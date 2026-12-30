//! Shared wording and display rules used by the API, web, and phone clients.

use crate::checkout::DayPart;
use crate::helping::Help;
use crate::loop_state::{Cue, Mood};
use crate::weekly::{Focus, FocusKind};

pub struct Notes;

impl Notes {
    pub const HUNGER: &'static str =
        "Salus won't ask you to resist physical hunger. If you're hungry, eat.";
    pub const READY: &'static str = "Sounds like your body's ready for some food.";
    pub const ENJOY: &'static str = "Sounds like your body's ready for some food. Enjoy it.";
    pub const WHATEVER: &'static str = "Have whatever sounds good.";
}

pub struct AnswersText;

impl AnswersText {
    pub const SAME_HOUR: &'static str =
        "Pick a bedtime that's different from when you wake up.";
}

pub struct CheckoutText;

impl CheckoutText {
    pub const PUSH_TITLE: &'static str = "How was today?";
    pub const PUSH_BODY: &'static str =
        "When cravings showed up, and how your body feels now. A few taps, or skip it.";
}

pub struct GlpText;

impl GlpText {
    pub const QUIET_HINT: &'static str =
        "Hunger can be quiet with your medicine. If it's been a while since you ate, eat something, hungry or not.";
    pub const RETURNING_HINT: &'static str =
        "Hunger may still be finding its way back. If it's been a while since you ate, eat something, hungry or not.";
}

pub struct TimeText;

impl TimeText {
    /// `"3\u{00A0}PM"`, `"12\u{00A0}AM"`.
    pub fn hour(hour: i32) -> String {
        let h = hour.rem_euclid(24);
        let h12 = if h % 12 == 0 { 12 } else { h % 12 };
        let suffix = if h < 12 { "AM" } else { "PM" };
        format!("{h12}\u{00A0}{suffix}")
    }
}

pub struct HelpText;

impl HelpText {
    pub fn of(help: Help) -> &'static str {
        match help {
            Help::WhatIWanted => "Having what I really wanted",
            Help::NoRush => "Taking my time",
            Help::Company => "Good company",
            Help::InTime => "Eating before I was very hungry",
            Help::Time => "A little time",
            Help::Moving => "Moving or fresh air",
            Help::Talking => "Talking to someone",
            Help::Hobby => "Music, a book or a hobby",
            Help::Rest => "A rest",
            Help::Eating => "Eating something",
        }
    }
}

pub struct CueText;

impl CueText {
    pub fn of_cue(cue: Cue) -> &'static str {
        match cue {
            Cue::SeeingFood => "Seeing or smelling food",
            Cue::Tv => "TV or scrolling",
            Cue::Social => "Other people",
            Cue::ClockTime => "The usual time",
            Cue::Growling => "Growling stomach",
            Cue::LowEnergy => "Low energy",
            Cue::LongGap => "A while since eating",
            Cue::PoorSleep => "Slept poorly",
            Cue::UpLate => "Up late",
        }
    }

    pub fn of_mood(mood: Mood) -> &'static str {
        match mood {
            Mood::Calm => "Calm",
            Mood::Stressed => "Stressed",
            Mood::Low => "Low",
            Mood::Lonely => "Lonely",
            Mood::Bored => "Bored",
            Mood::Irritable => "Irritable",
            Mood::Restless => "Restless",
        }
    }
}

pub struct WeeklyText;

impl WeeklyText {
    pub const OPENING_TITLE: &'static str = "Your week";
    pub const OPENING_LINE: &'static str = "A short look back, from your own answers.";

    pub const WHEN_TITLE: &'static str = "When cravings came";
    pub const QUIET: &'static str =
        "Your answers showed little pull last week. Some weeks are like that.";
    pub const ANY_TIME: &'static str =
        "They came at different times of day, with no clear pattern.";
    pub const LIGHTER: &'static str = "The pull often felt lighter than the week before.";
    pub const LOUDER: &'static str = "The pull often felt stronger than the week before. That happens, and it can mean you need more food or rest.";

    pub const AROUND_TITLE: &'static str = "What was around them";
    pub const SLEEP_TITLE: &'static str = "Sleep made a difference";
    pub const SHORT_NIGHTS: &'static str =
        "The pull was often stronger on days after a short night.";

    pub const WORKING_TITLE: &'static str = "What's working";
    pub const HEARD_HUNGER: &'static str =
        "You noticed when you were hungry. Listening to that is a real skill.";
    pub const EATING_FELT_GOOD: &'static str =
        "Eating what you wanted often felt better than you expected.";
    pub const CRAVING_EASED: &'static str = "When you gave a craving a moment, it often eased.";
    pub const PAUSED: &'static str = "You paused with your cravings, then chose for yourself.";
    pub const NOTICED: &'static str =
        "You checked in with yourself, and that's what makes the forecast yours.";
    pub const LOOKED_BACK: &'static str =
        "You looked back on your days, and that's what makes the forecast yours.";

    pub const TRIED_TITLE: &'static str = "What you tried";
    pub const CAME_THE_SAME: &'static str = "The pull showed up about as often as the week before. One week is short, and that's worth knowing too.";
    pub const CAME_MORE: &'static str = "The pull showed up more often than the week before. That's nobody's fault, and it may have nothing to do with what you tried. If you're hungry, eat.";

    pub const RHYTHM_TITLE: &'static str = "Your hunger rhythm";
    pub const CLOUD_SIZES: &'static str = "The bigger the cloud, the more often it was there.";
    pub const AFTER_LONG_GAPS: &'static str = "Your cravings often followed a long gap without food. That's hunger, not a lack of willpower. If you're hungry, eat.";
    pub const HUNGRY_EVENINGS: &'static str = "You often ended the day still hungry. Cravings can be your body asking for food it missed, not a lack of willpower. Eating more through the day may help. If you're hungry, eat.";
    pub const HUNGER_SIGNS: &'static str = "Your cravings often came with signs of hunger. That's your body asking for food, not a lack of willpower. If you're hungry, eat.";
    pub const VERY_FULL_EVENINGS: &'static str = "You often ended the day too full. That can happen after long gaps earlier on, so regular meals may feel better. There's nothing to make up for. If you're hungry, eat.";

    pub fn mostly(parts: &[DayPart]) -> String {
        let joined = parts
            .iter()
            .map(|p| Self::during(*p))
            .collect::<Vec<_>>()
            .join(" and ");
        format!("Mostly {joined}.")
    }

    fn during(part: DayPart) -> &'static str {
        match part {
            DayPart::Morning => "in the morning",
            DayPart::Afternoon => "in the afternoon",
            DayPart::Evening => "in the evening",
            DayPart::LateEvening => "in the late evening",
            DayPart::Night => "late at night",
        }
    }

    pub fn may_be_hunger(cue: Cue) -> bool {
        matches!(cue, Cue::Growling | Cue::LongGap | Cue::LowEnergy)
    }

    pub fn around_cue(cue: Cue) -> &'static str {
        match cue {
            Cue::Growling => {
                "Your stomach was often growling. That can be hunger. If you're hungry, eat."
            }
            Cue::LongGap => {
                "It had often been a while since you ate. That can be hunger. If you're hungry, eat."
            }
            Cue::LowEnergy => {
                "Your energy was often low. That can be hunger. If you're hungry, eat."
            }
            Cue::SeeingFood => "Seeing or smelling food was often part of it.",
            Cue::Tv => "TV or scrolling was often part of it.",
            Cue::Social => "Other people were often there.",
            Cue::ClockTime => "They often came at a usual time.",
            Cue::PoorSleep => "You had often slept poorly.",
            Cue::UpLate => "You were often up late.",
        }
    }

    pub fn around_mood(mood: Mood) -> String {
        let lower = CueText::of_mood(mood).to_lowercase();
        match mood {
            Mood::Irritable | Mood::Restless => {
                format!("You often felt {lower}. That can be hunger. If you're hungry, eat.")
            }
            _ => format!("You often felt {lower}."),
        }
    }

    pub fn of(focus: &Focus) -> (String, String) {
        let then = match focus.part {
            Some(part) => format!(" {}", Self::during(part)),
            None => String::new(),
        };
        let (title, how) = match focus.kind {
            FocusKind::Quiet => (
                "Keep listening".to_string(),
                "There's nothing to change. Check in when something comes up. If you're hungry, eat.".to_string(),
            ),
            FocusKind::QuietHunger => (
                "Keep meals coming".to_string(),
                GlpText::QUIET_HINT.to_string(),
            ),
            FocusKind::EatEarlier => (
                "Eat before the pull gets loud".to_string(),
                format!("Signs of hunger were often there. Try eating something you like a little earlier{then}. Any time you're hungry, eat."),
            ),
            FocusKind::Sleep => (
                "Go gently after a short night".to_string(),
                "On those days, eat regular meals and rest where you can. If you're hungry, eat.".to_string(),
            ),
            FocusKind::SeeingFood => (
                "Notice what catches your eye".to_string(),
                "When food looks or smells good, ask whether you're hungry too. If you're hungry, eat.".to_string(),
            ),
            FocusKind::Screen => (
                "Check in before the screen".to_string(),
                "Before you settle in, ask whether you want a meal or a snack. If you're hungry, eat.".to_string(),
            ),
            FocusKind::Company => (
                "Keep yourself in the picture".to_string(),
                "With other people around, take a second to ask what you'd like. If you're hungry, eat.".to_string(),
            ),
            FocusKind::UsualTime => (
                "Get curious about the usual time".to_string(),
                "It may be a habit, or your body asking for food at the time it knows. If you're hungry, eat.".to_string(),
            ),
            FocusKind::UpLate => (
                "Plan for the late hours".to_string(),
                "Being up late can mean needing more food. Have something you like at hand. If you're hungry, eat.".to_string(),
            ),
            FocusKind::Feeling => {
                let m = focus
                    .mood
                    .map(|m| CueText::of_mood(m).to_lowercase())
                    .unwrap_or_default();
                (
                    "Give the feeling a name".to_string(),
                    format!("When you feel {m}, say so to yourself first. A few slow breaths can help you hear what you need. If you're hungry, eat."),
                )
            }
            FocusKind::AskFirst => (
                "Ask about hunger first".to_string(),
                format!("When the pull shows up{then}, ask whether your body wants food. If you're hungry, eat."),
            ),
        };
        (title, how)
    }

    pub fn chose(focus: &Focus) -> String {
        format!("You chose \u{201C}{}\u{201D}.", Self::of(focus).0)
    }

    pub fn came_less(part: Option<DayPart>) -> String {
        let where_when = match part {
            Some(p) => format!(" {}", Self::during(p)),
            None => String::new(),
        };
        format!("The pull was quieter{where_when} than the week before. What you tried may be part of that.")
    }
}
