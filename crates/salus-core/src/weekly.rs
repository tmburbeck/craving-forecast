//! Weekly look-back story and experiment selection.

use std::collections::{HashMap, HashSet};
use chrono::{DateTime, Datelike, Duration, FixedOffset, NaiveDate, NaiveDateTime};
use chrono_tz::Tz;
use serde::{Deserialize, Serialize};

use crate::checkout::{Checkout, DayPart};
use crate::contracts::{StoryCloud, StoryDto, StoryScene, StorySlide};
use crate::glp1::GlpMode;
use crate::loop_state::{
    BodyFeeling, CravingLoop, Cue, Cues, FollowUpAnswer, FullnessAnswer, HungerAnswer, LoopChoice,
    MealMoment, Mood, PhysicalHunger,
};
use crate::models::{CheckIn, CheckInSource, DailyContext, SleepQuality};
use crate::presentation::{CueText, WeeklyText};

pub struct WeekAnswers<'a> {
    pub check_ins: &'a [CheckIn],
    pub days: &'a [DailyContext],
    pub hunger: &'a [HungerAnswer],
    pub loops: &'a [CravingLoop],
    pub fullness: &'a [FullnessAnswer],
    pub experiments: &'a [Experiment],
    pub quiet_hunger: bool,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum FocusKind {
    Quiet,
    QuietHunger,
    EatEarlier,
    Sleep,
    SeeingFood,
    Screen,
    Company,
    UsualTime,
    UpLate,
    Feeling,
    AskFirst,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Focus {
    pub kind: FocusKind,
    #[serde(default)]
    pub part: Option<DayPart>,
    #[serde(default)]
    pub mood: Option<Mood>,
}

impl Focus {
    pub fn can_try(&self) -> bool {
        !matches!(self.kind, FocusKind::Quiet | FocusKind::QuietHunger)
    }

    pub fn simple(kind: FocusKind) -> Self {
        Self {
            kind,
            part: None,
            mood: None,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Experiment {
    pub week: NaiveDate,
    pub focus: Focus,
}

impl Experiment {
    pub fn start(today: NaiveDate, focus: Focus) -> Self {
        let monday = WeeklyStory::week(today).0 + Duration::days(7);
        let week = if today > monday + Duration::days(3) {
            monday + Duration::days(7)
        } else {
            monday
        };
        Self { week, focus }
    }
}

struct Moment<'a> {
    day: NaiveDate,
    part: DayPart,
    check_in: &'a CheckIn,
}

struct Seen {
    name: String,
    text: String,
    hunger: bool,
    focus: Focus,
    days: usize,
    cue: Option<Cue>,
}

pub struct WeeklyStory;

impl WeeklyStory {
    pub const ENOUGH_DAYS: usize = 3;
    const CRAVING: i32 = 5;
    const OFTEN: usize = 2;
    const STRONGER: f64 = 1.5;
    const CHANGE: f64 = 0.3;
    const MOST_CLOUDS: usize = 4;

    /// The last full week (Monday to Sunday) as of `today`.
    pub fn week(today: NaiveDate) -> (NaiveDate, NaiveDate) {
        let back = today.weekday().num_days_from_monday() as i64;
        let monday = today - Duration::days(back);
        (monday - Duration::days(7), monday - Duration::days(1))
    }

    pub fn for_answers(a: &WeekAnswers<'_>, tz: Tz, today: NaiveDate) -> StoryDto {
        Self::tell(a, tz, today).0
    }

    pub fn choose(a: &WeekAnswers<'_>, tz: Tz, today: NaiveDate, yes: bool) -> Vec<Experiment> {
        let (from, _) = Self::week(today);
        let mut kept: Vec<Experiment> = a
            .experiments
            .iter()
            .filter(|e| e.week == from)
            .cloned()
            .collect();
        if yes {
            if let Some(focus) = Self::tell(a, tz, today).1.filter(|f| f.can_try()) {
                let next = a
                    .experiments
                    .iter()
                    .find(|e| e.week > from)
                    .cloned()
                    .unwrap_or_else(|| Experiment::start(today, focus));
                kept.push(next);
            }
        }
        kept
    }

    fn tell(a: &WeekAnswers<'_>, tz: Tz, today: NaiveDate) -> (StoryDto, Option<Focus>) {
        let (from, to) = Self::week(today);
        let all: Vec<Moment<'_>> = a.check_ins.iter().map(|c| Self::place_check_in(c, tz)).collect();
        let week = Self::between(&all, from, to);
        if Self::distinct_days(&week) < Self::ENOUGH_DAYS {
            return (
                StoryDto {
                    from,
                    to,
                    slides: Vec::new(),
                    offer: false,
                    trying: None,
                },
                None,
            );
        }
        let before = Self::between(&all, from - Duration::days(7), to - Duration::days(7));

        let cravings = Self::cravings(&week);
        let top = Self::top_parts(&cravings);
        let around = Self::around(&cravings);
        let often = around.iter().find(|x| x.days >= Self::OFTEN);
        let rhythm = Self::rhythm(a, &around, tz, from, to);
        let short_nights: HashSet<NaiveDate> = a
            .days
            .iter()
            .filter(|d| d.sleep == Some(SleepQuality::Poor))
            .map(|d| d.date)
            .collect();
        let after_short_nights = Self::pulled_more_after(&short_nights, &week);

        let mut when = vec![if cravings.is_empty() {
            WeeklyText::QUIET.to_string()
        } else if top.is_empty() {
            WeeklyText::ANY_TIME.to_string()
        } else {
            WeeklyText::mostly(&top)
        }];
        if !a.quiet_hunger {
            if let Some(compared) = Self::compared(&week, &before) {
                when.push(compared.to_string());
            }
        }

        let mut slides = vec![
            StorySlide {
                scene: StoryScene::Opening,
                title: WeeklyText::OPENING_TITLE.into(),
                lines: vec![WeeklyText::OPENING_LINE.into()],
                hills: None,
                clouds: None,
            },
            StorySlide {
                scene: StoryScene::When,
                title: WeeklyText::WHEN_TITLE.into(),
                lines: when,
                hills: Some(Self::hills(&cravings)),
                clouds: None,
            },
        ];

        let last = if a.quiet_hunger {
            None
        } else {
            a.experiments.iter().find(|e| e.week == from).map(|e| &e.focus)
        };
        let tried = last.and_then(|f| Self::tried(f, &before, &week));
        if let Some((slide, _)) = &tried {
            slides.push(slide.clone());
        }
        if let Some(o) = often {
            let line = if rhythm.is_some() && o.hunger {
                WeeklyText::CLOUD_SIZES.to_string()
            } else {
                o.text.clone()
            };
            let mut clouds_src: Vec<&Seen> = around.iter().collect();
            clouds_src.sort_by(|x, y| y.days.cmp(&x.days));
            let clouds = clouds_src
                .into_iter()
                .take(Self::MOST_CLOUDS)
                .map(|x| StoryCloud {
                    text: x.name.clone(),
                    size: if x.days >= 4 {
                        3
                    } else if x.days >= Self::OFTEN {
                        2
                    } else {
                        1
                    },
                })
                .collect();
            slides.push(StorySlide {
                scene: StoryScene::Around,
                title: WeeklyText::AROUND_TITLE.into(),
                lines: vec![line],
                hills: None,
                clouds: Some(clouds),
            });
        }
        if let Some(r) = &rhythm {
            slides.push(StorySlide {
                scene: StoryScene::Rhythm,
                title: WeeklyText::RHYTHM_TITLE.into(),
                lines: vec![r.to_string()],
                hills: None,
                clouds: None,
            });
        }
        if after_short_nights && (tried.is_none() || rhythm.is_none()) {
            slides.push(StorySlide {
                scene: StoryScene::Sleep,
                title: WeeklyText::SLEEP_TITLE.into(),
                lines: vec![WeeklyText::SHORT_NIGHTS.into()],
                hills: None,
                clouds: None,
            });
        }
        slides.push(StorySlide {
            scene: StoryScene::Working,
            title: WeeklyText::WORKING_TITLE.into(),
            lines: Self::working(a, &week, tz, from, to),
            hills: None,
            clouds: None,
        });

        let current = if a.quiet_hunger {
            None
        } else {
            a.experiments.iter().find(|e| e.week > from).map(|e| e.focus.clone())
        };

        let focus = match &current {
            Some(c) => c.clone(),
            None => {
                let ideas = Self::ideas(a.quiet_hunger, &cravings, &top, &around, rhythm.is_some(), after_short_nights);
                ideas
                    .into_iter()
                    .find(|f| match (&tried, last) {
                        (None, _) | (Some((_, true)), _) => true,
                        (Some((_, false)), Some(l)) => f.kind != l.kind || f.kind == FocusKind::Quiet,
                        (Some((_, false)), None) => true,
                    })
                    .unwrap_or_else(|| Focus::simple(FocusKind::Quiet))
            }
        };

        let (title, how) = WeeklyText::of(&focus);
        let offer = focus.can_try();
        let trying = current.as_ref().map(|_| title.clone());
        slides.push(StorySlide {
            scene: StoryScene::Focus,
            title,
            lines: vec![how],
            hills: None,
            clouds: None,
        });

        (
            StoryDto {
                from,
                to,
                slides,
                offer,
                trying,
            },
            Some(focus),
        )
    }

    fn ideas(
        quiet_hunger: bool,
        cravings: &[&Moment<'_>],
        top: &[DayPart],
        around: &[Seen],
        hungry: bool,
        short_nights: bool,
    ) -> Vec<Focus> {
        if quiet_hunger {
            return vec![Focus::simple(FocusKind::QuietHunger)];
        }
        let mut out = Vec::new();
        let part = if top.len() == 1 { Some(top[0]) } else { None };
        if !cravings.is_empty() {
            if hungry || around.iter().any(|x| x.hunger && x.days >= Self::OFTEN) {
                out.push(Focus {
                    kind: FocusKind::EatEarlier,
                    part,
                    mood: None,
                });
            }
            if short_nights {
                out.push(Focus::simple(FocusKind::Sleep));
            }
            for x in around.iter().filter(|x| x.days >= Self::OFTEN && !x.hunger) {
                out.push(x.focus.clone());
            }
            out.push(Focus {
                kind: FocusKind::AskFirst,
                part,
                mood: None,
            });
        }
        out.push(Focus::simple(FocusKind::Quiet));
        out
    }

    fn rhythm(
        a: &WeekAnswers<'_>,
        around: &[Seen],
        tz: Tz,
        from: NaiveDate,
        to: NaiveDate,
    ) -> Option<&'static str> {
        let evenings: Vec<(NaiveDate, BodyFeeling)> = a
            .fullness
            .iter()
            .filter(|f| f.moment == MealMoment::EndOfDay)
            .map(|f| (Self::place_offset(f.at, tz).0, f.feeling))
            .filter(|(d, _)| *d >= from && *d <= to)
            .collect();
        let count = |feelings: &[BodyFeeling]| -> usize {
            evenings
                .iter()
                .filter(|(_, f)| feelings.contains(f))
                .map(|(d, _)| *d)
                .collect::<HashSet<_>>()
                .len()
        };

        if around.iter().any(|x| x.cue == Some(Cue::LongGap) && x.days >= Self::OFTEN) {
            Some(WeeklyText::AFTER_LONG_GAPS)
        } else if count(&[BodyFeeling::VeryHungry, BodyFeeling::Hungry]) >= Self::OFTEN {
            Some(WeeklyText::HUNGRY_EVENINGS)
        } else if around.iter().any(|x| x.hunger && x.days >= Self::OFTEN) {
            Some(WeeklyText::HUNGER_SIGNS)
        } else if count(&[BodyFeeling::TooFull]) >= Self::OFTEN {
            Some(WeeklyText::VERY_FULL_EVENINGS)
        } else {
            None
        }
    }

    fn tried(focus: &Focus, before: &[&Moment<'_>], week: &[&Moment<'_>]) -> Option<(StorySlide, bool)> {
        let share = |moments: &[&Moment<'_>]| -> Option<f64> {
            let days = Self::distinct_days(moments);
            if days < Self::ENOUGH_DAYS {
                return None;
            }
            let matching: Vec<&Moment<'_>> = moments
                .iter()
                .copied()
                .filter(|m| m.check_in.level >= Self::CRAVING && Self::is_about(focus, m))
                .collect();
            Some(Self::distinct_days(&matching) as f64 / days as f64)
        };
        let then = share(before)?;
        let now = share(week)?;
        let change = now - then;
        let line = if change <= -Self::CHANGE {
            WeeklyText::came_less(focus.part)
        } else if change >= Self::CHANGE {
            WeeklyText::CAME_MORE.to_string()
        } else {
            WeeklyText::CAME_THE_SAME.to_string()
        };
        Some((
            StorySlide {
                scene: StoryScene::Tried,
                title: WeeklyText::TRIED_TITLE.into(),
                lines: vec![WeeklyText::chose(focus), line],
                hills: Some(vec![then, now]),
                clouds: None,
            },
            change <= -Self::CHANGE,
        ))
    }

    fn is_about(focus: &Focus, m: &Moment<'_>) -> bool {
        let has = |cue: Cue| {
            m.check_in
                .cues
                .as_ref()
                .is_some_and(|cues| cues.contains(&cue))
        };
        match focus.kind {
            FocusKind::SeeingFood => has(Cue::SeeingFood),
            FocusKind::Screen => has(Cue::Tv),
            FocusKind::Company => has(Cue::Social),
            FocusKind::UsualTime => has(Cue::ClockTime),
            FocusKind::UpLate => has(Cue::UpLate),
            FocusKind::Feeling => m.check_in.mood == focus.mood,
            _ => focus.part.is_none() || focus.part == Some(m.part),
        }
    }

    fn cravings<'a>(moments: &[&'a Moment<'a>]) -> Vec<&'a Moment<'a>> {
        moments
            .iter()
            .copied()
            .filter(|m| m.check_in.level >= Self::CRAVING)
            .collect()
    }

    fn between<'a>(moments: &'a [Moment<'a>], from: NaiveDate, to: NaiveDate) -> Vec<&'a Moment<'a>> {
        moments
            .iter()
            .filter(|m| m.day >= from && m.day <= to)
            .collect()
    }

    fn place_check_in(c: &CheckIn, tz: Tz) -> Moment<'_> {
        let (day, part) = Self::place_naive(c.local_in(tz));
        Moment {
            day,
            part,
            check_in: c,
        }
    }

    fn place_offset(at: DateTime<FixedOffset>, tz: Tz) -> (NaiveDate, DayPart) {
        Self::place_naive(at.with_timezone(&tz).naive_local())
    }

    fn place_naive(local: NaiveDateTime) -> (NaiveDate, DayPart) {
        use chrono::Timelike;
        let part = Checkout::part_of(local.hour() as i32);
        let day = if part == DayPart::Night {
            local.date().pred_opt().unwrap_or(local.date())
        } else {
            local.date()
        };
        (day, part)
    }

    fn top_parts(cravings: &[&Moment<'_>]) -> Vec<DayPart> {
        let mut counts: HashMap<DayPart, HashSet<NaiveDate>> = HashMap::new();
        for m in cravings {
            counts.entry(m.part).or_default().insert(m.day);
        }
        if counts.is_empty() {
            return Vec::new();
        }
        let most = counts.values().map(|s| s.len()).max().unwrap_or(0);
        let mut top: Vec<DayPart> = counts
            .into_iter()
            .filter(|(_, s)| s.len() == most)
            .map(|(p, _)| p)
            .collect();
        top.sort();
        if most < Self::OFTEN || top.len() > 2 {
            Vec::new()
        } else {
            top
        }
    }

    fn hills(cravings: &[&Moment<'_>]) -> Vec<f64> {
        let day_count = |pred: fn(DayPart) -> bool| -> f64 {
            cravings
                .iter()
                .filter(|m| pred(m.part))
                .map(|m| m.day)
                .collect::<HashSet<_>>()
                .len() as f64
        };
        let counts = [
            day_count(|p| p == DayPart::Morning),
            day_count(|p| p == DayPart::Afternoon),
            day_count(|p| p == DayPart::Evening),
            day_count(|p| matches!(p, DayPart::LateEvening | DayPart::Night)),
        ];
        let denom = counts
            .iter()
            .copied()
            .fold(Self::OFTEN as f64, f64::max);
        counts.iter().map(|c| c / denom).collect()
    }

    fn around(cravings: &[&Moment<'_>]) -> Vec<Seen> {
        let mut cue_days: Vec<(Cue, HashSet<NaiveDate>)> = Vec::new();
        let mut mood_days: Vec<(Mood, HashSet<NaiveDate>)> = Vec::new();

        for m in cravings {
            if let Some(cues) = &m.check_in.cues {
                let mut seen_here = HashSet::new();
                for &cue in cues {
                    if !seen_here.insert(cue) {
                        continue;
                    }
                    if let Some((_, days)) = cue_days.iter_mut().find(|(k, _)| *k == cue) {
                        days.insert(m.day);
                    } else {
                        let mut s = HashSet::new();
                        s.insert(m.day);
                        cue_days.push((cue, s));
                    }
                }
            }
            if let Some(mood) = m.check_in.mood {
                if mood != Mood::Calm {
                    if let Some((_, days)) = mood_days.iter_mut().find(|(k, _)| *k == mood) {
                        days.insert(m.day);
                    } else {
                        let mut s = HashSet::new();
                        s.insert(m.day);
                        mood_days.push((mood, s));
                    }
                }
            }
        }

        let mut out: Vec<Seen> = cue_days
            .into_iter()
            .map(|(cue, days)| Seen {
                name: CueText::of_cue(cue).to_string(),
                text: WeeklyText::around_cue(cue).to_string(),
                hunger: WeeklyText::may_be_hunger(cue),
                focus: Self::about_cue(cue),
                days: days.len(),
                cue: Some(cue),
            })
            .collect();

        for (mood, days) in mood_days {
            out.push(Seen {
                name: CueText::of_mood(mood).to_string(),
                text: WeeklyText::around_mood(mood),
                hunger: Cues::unclear(Some(mood)),
                focus: Focus {
                    kind: FocusKind::Feeling,
                    part: None,
                    mood: Some(mood),
                },
                days: days.len(),
                cue: None,
            });
        }

        out.sort_by(|a, b| {
            let ah = a.hunger && a.days >= Self::OFTEN;
            let bh = b.hunger && b.days >= Self::OFTEN;
            bh.cmp(&ah).then_with(|| b.days.cmp(&a.days))
        });
        out
    }

    fn about_cue(cue: Cue) -> Focus {
        let kind = match cue {
            Cue::SeeingFood => FocusKind::SeeingFood,
            Cue::Tv => FocusKind::Screen,
            Cue::Social => FocusKind::Company,
            Cue::ClockTime => FocusKind::UsualTime,
            Cue::PoorSleep => FocusKind::Sleep,
            Cue::UpLate => FocusKind::UpLate,
            _ => FocusKind::EatEarlier,
        };
        Focus::simple(kind)
    }

    fn strongest(week: &[&Moment<'_>]) -> Vec<(NaiveDate, i32)> {
        let mut by_day: HashMap<NaiveDate, i32> = HashMap::new();
        for m in week
            .iter()
            .filter(|m| m.check_in.source == CheckInSource::User)
        {
            by_day
                .entry(m.day)
                .and_modify(|v| *v = (*v).max(m.check_in.level))
                .or_insert(m.check_in.level);
        }
        by_day.into_iter().collect()
    }

    fn pulled_more_after(short_nights: &HashSet<NaiveDate>, week: &[&Moment<'_>]) -> bool {
        let days = Self::strongest(week);
        let short: Vec<i32> = days
            .iter()
            .filter(|(d, _)| short_nights.contains(d))
            .map(|(_, l)| *l)
            .collect();
        let other: Vec<i32> = days
            .iter()
            .filter(|(d, _)| !short_nights.contains(d))
            .map(|(_, l)| *l)
            .collect();
        if short.len() < Self::OFTEN || other.len() < Self::OFTEN {
            return false;
        }
        let avg = |xs: &[i32]| xs.iter().sum::<i32>() as f64 / xs.len() as f64;
        avg(&short) - avg(&other) >= Self::STRONGER
    }

    fn compared(week: &[&Moment<'_>], before: &[&Moment<'_>]) -> Option<&'static str> {
        let now = Self::strongest(week);
        let then = Self::strongest(before);
        if now.len() < Self::ENOUGH_DAYS || then.len() < Self::ENOUGH_DAYS {
            return None;
        }
        let avg = |xs: &[(NaiveDate, i32)]| {
            xs.iter().map(|(_, l)| *l).sum::<i32>() as f64 / xs.len() as f64
        };
        let change = avg(&now) - avg(&then);
        if change >= Self::STRONGER {
            Some(WeeklyText::LOUDER)
        } else if change <= -Self::STRONGER {
            Some(WeeklyText::LIGHTER)
        } else {
            None
        }
    }

    fn working(
        a: &WeekAnswers<'_>,
        week: &[&Moment<'_>],
        tz: Tz,
        from: NaiveDate,
        to: NaiveDate,
    ) -> Vec<String> {
        let in_week = |at: DateTime<FixedOffset>| {
            let (d, _) = Self::place_offset(at, tz);
            d >= from && d <= to
        };
        let loops: Vec<&CravingLoop> = a.loops.iter().filter(|l| in_week(l.at)).collect();
        let mut said = Vec::new();
        if a.hunger
            .iter()
            .filter(|h| h.answer == PhysicalHunger::Yes && in_week(h.at))
            .count()
            >= Self::OFTEN
        {
            said.push(WeeklyText::HEARD_HUNGER.to_string());
        }
        if loops
            .iter()
            .filter(|l| l.choice == LoopChoice::Ate && l.after == Some(FollowUpAnswer::Better))
            .count()
            >= Self::OFTEN
        {
            said.push(WeeklyText::EATING_FELT_GOOD.to_string());
        }
        if loops
            .iter()
            .filter(|l| l.after == Some(FollowUpAnswer::Weaker))
            .count()
            >= Self::OFTEN
        {
            said.push(WeeklyText::CRAVING_EASED.to_string());
        }
        if loops.len() >= Self::OFTEN {
            said.push(WeeklyText::PAUSED.to_string());
        }
        said.push(
            if week
                .iter()
                .any(|m| m.check_in.source == CheckInSource::User)
            {
                WeeklyText::NOTICED.to_string()
            } else {
                WeeklyText::LOOKED_BACK.to_string()
            },
        );
        said.truncate(3);
        said
    }

    fn distinct_days(moments: &[&Moment<'_>]) -> usize {
        moments
            .iter()
            .map(|m| m.day)
            .collect::<HashSet<_>>()
            .len()
    }
}

/// Ensures unused imports aren't warned when features shift.
#[allow(dead_code)]
fn _glp_ref(_: &GlpMode) {}
