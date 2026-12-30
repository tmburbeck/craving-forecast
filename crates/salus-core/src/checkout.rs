//! The evening checkout: one broad look back per day.

use std::collections::{HashMap, HashSet};
use chrono::{DateTime, Duration, FixedOffset, NaiveDate, NaiveDateTime, NaiveTime, Timelike};
use serde::{Deserialize, Serialize};

use crate::forecasting::Forecast;
use crate::models::{
    local_to_offset, CheckIn, CheckInSource, FeedbackVerdict, OnboardingProfile, RuleStats,
};
use crate::nudges::FeedbackProcessor;

#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord, Hash, Serialize, Deserialize)]
pub enum DayPart {
    Morning,
    Afternoon,
    Evening,
    LateEvening,
    Night,
}

#[derive(Debug, Clone, PartialEq)]
pub struct CheckoutResult {
    pub rule_stats: HashMap<String, RuleStats>,
    pub new_check_ins: Vec<CheckIn>,
    pub answered: Vec<i32>,
}

pub struct Checkout;

impl Checkout {
    pub const HOURS_BEFORE_BED: i32 = 2;
    pub const HOURS_AFTER_BED: i32 = 4;
    pub const LATEST_START: i32 = 22;
    const CAME_LEVEL: i32 = 7;

    /// The day to look back on, or `None` outside the evening.
    pub fn day_for(p: &OnboardingProfile, local_now: NaiveDateTime) -> Option<NaiveDate> {
        let mut day = local_now.date();
        if (local_now.hour() as i32) < p.wake_hour {
            day = day.pred_opt()?;
        }
        let hour = Self::hour_of(day, local_now);
        if hour >= Self::start(p) && hour < p.bed_hour_extended() + Self::HOURS_AFTER_BED {
            Some(day)
        } else {
            None
        }
    }

    /// One quiet notification an hour before bed, and never later than 10:30 PM (except night shift).
    pub fn send_at(p: &OnboardingProfile, day: NaiveDate) -> DateTime<FixedOffset> {
        let late = !p.up_at_night() && p.bed_hour_extended() - 1 > Self::LATEST_START;
        let minutes = if late {
            (Self::LATEST_START as i64) * 60 + 30
        } else {
            (p.bed_hour_extended() as i64 - 1) * 60
        };
        let local = day.and_time(NaiveTime::MIN) + Duration::minutes(minutes);
        local_to_offset(p.time_zone(), local)
    }

    /// The parts of someone's waking day that have begun, in order.
    pub fn parts(p: &OnboardingProfile, day: NaiveDate, local_now: NaiveDateTime) -> Vec<DayPart> {
        let mut out = Vec::new();
        for h in Self::waking_hours(p, day, local_now) {
            let part = Self::part_of(h);
            if !out.contains(&part) {
                out.push(part);
            }
        }
        out
    }

    pub fn apply(
        p: &OnboardingProfile,
        f: &Forecast,
        came: &[DayPart],
        rated: &HashSet<i32>,
        local_now: NaiveDateTime,
        current: &HashMap<String, RuleStats>,
    ) -> CheckoutResult {
        let begun = Self::parts(p, f.date, local_now);
        let begun_set: HashSet<DayPart> = begun.into_iter().collect();
        let came_set: HashSet<DayPart> = came.iter().copied().collect();
        let now = Self::hour_of(f.date, local_now);
        let mut stats = current.clone();
        let mut check_ins = Vec::new();
        let mut answered = Vec::new();

        let mut today: Vec<_> = f
            .zones
            .iter()
            .filter(|z| z.start_hour >= p.wake_hour)
            .cloned()
            .collect();
        if p.up_at_night() {
            for z in f
                .zones
                .iter()
                .filter(|z| z.start_hour + 24 < p.bed_hour_extended())
            {
                let mut shifted = z.clone();
                shifted.start_hour += 24;
                shifted.end_hour += 24;
                today.push(shifted);
            }
        }

        for z in today
            .iter()
            .filter(|z| !rated.contains(&z.start_hour.rem_euclid(24)))
        {
            let parts: HashSet<DayPart> = (z.start_hour..=z.end_hour).map(Self::part_of).collect();
            let right = z.start_hour <= now && parts.iter().any(|pt| came_set.contains(pt));
            if !right && (z.end_hour >= now || !parts.is_subset(&begun_set)) {
                continue;
            }
            let result = FeedbackProcessor::apply(
                p,
                f,
                z,
                if right {
                    FeedbackVerdict::Accurate
                } else {
                    FeedbackVerdict::Missed
                },
                &stats,
            );
            stats = result.rule_stats;
            check_ins.extend(result.new_check_ins);
            answered.push(z.start_hour.rem_euclid(24));
        }

        let tz = p.time_zone();
        for hour in Self::waking_hours(p, f.date, local_now) {
            let part = Self::part_of(hour);
            let covered = today
                .iter()
                .any(|z| (z.start_hour..=z.end_hour).any(|h| Self::part_of(h) == part));
            if !came_set.contains(&part) || covered {
                continue;
            }
            let local = f
                .date
                .and_time(NaiveTime::from_hms_opt(0, 30, 0).unwrap())
                + Duration::hours(hour as i64);
            check_ins.push(CheckIn {
                at: local_to_offset(tz, local),
                level: Self::CAME_LEVEL,
                context: Vec::new(),
                weight: 1.0,
                source: CheckInSource::Feedback,
                cues: None,
                mood: None,
                local_hour: None,
            });
        }

        CheckoutResult {
            rule_stats: stats,
            new_check_ins: check_ins,
            answered,
        }
    }

    fn start(p: &OnboardingProfile) -> i32 {
        if p.up_at_night() {
            p.bed_hour_extended() - Self::HOURS_BEFORE_BED
        } else {
            (p.bed_hour_extended() - Self::HOURS_BEFORE_BED).min(Self::LATEST_START)
        }
    }

    fn hour_of(day: NaiveDate, local_now: NaiveDateTime) -> i32 {
        let secs = (local_now - day.and_time(NaiveTime::MIN)).num_seconds() as f64;
        (secs / 3600.0).floor() as i32
    }

    fn waking_hours(p: &OnboardingProfile, day: NaiveDate, local_now: NaiveDateTime) -> Vec<i32> {
        let end = (p.bed_hour_extended() - 1).min(Self::hour_of(day, local_now));
        if end < p.wake_hour {
            Vec::new()
        } else {
            (p.wake_hour..=end).collect()
        }
    }

    pub fn part_of(hour: i32) -> DayPart {
        if hour < 5 || (24..29).contains(&hour) {
            DayPart::Night
        } else if hour >= 29 {
            Self::part_of(hour - 24)
        } else if hour < 12 {
            DayPart::Morning
        } else if hour < 17 {
            DayPart::Afternoon
        } else if hour < 21 {
            DayPart::Evening
        } else {
            DayPart::LateEvening
        }
    }
}
