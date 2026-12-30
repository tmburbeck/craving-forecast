//! Turns raw device data (HealthKit, Health Connect, calendar) into Layer 2 signals.

use chrono::{DateTime, Duration, FixedOffset};

use crate::models::{ActivityLevel, SleepQuality};

pub type Interval = (DateTime<FixedOffset>, DateTime<FixedOffset>);

pub struct SignalClassifier;

impl SignalClassifier {
    /// 2015 sleep consensus for adults: >= 7h is Good, <= 6h is Poor. Long sleep is never marked down.
    pub fn sleep(hours_asleep: f64) -> SleepQuality {
        if hours_asleep <= 6.0 {
            SleepQuality::Poor
        } else if hours_asleep < 7.0 {
            SleepQuality::Ok
        } else {
            SleepQuality::Good
        }
    }

    pub fn activity(steps: f64) -> ActivityLevel {
        if steps < 4000.0 {
            ActivityLevel::Low
        } else if steps > 10000.0 {
            ActivityLevel::High
        } else {
            ActivityLevel::Normal
        }
    }

    /// One night's sleep without the parts spent awake.
    pub fn asleep(
        mut start: DateTime<FixedOffset>,
        end: DateTime<FixedOffset>,
        awake: &[Interval],
    ) -> Vec<Interval> {
        let mut sorted: Vec<Interval> = awake.iter().copied().filter(|(s, e)| e > s).collect();
        sorted.sort_by_key(|(s, _)| *s);
        let mut out = Vec::new();
        for (from, to) in sorted {
            if from >= end {
                break;
            }
            if from > start {
                out.push((start, from));
            }
            if to > start {
                start = to;
            }
        }
        if end > start {
            out.push((start, end));
        }
        out
    }

    /// Total time asleep from possibly overlapping samples (merges overlaps).
    pub fn hours_asleep(intervals: &[Interval]) -> f64 {
        let mut sorted: Vec<Interval> = intervals.iter().copied().filter(|(s, e)| e > s).collect();
        if sorted.is_empty() {
            return 0.0;
        }
        sorted.sort_by_key(|(s, _)| *s);
        let mut total = Duration::zero();
        let (mut s, mut e) = sorted[0];
        for (start, end) in sorted.into_iter().skip(1) {
            if start <= e {
                if end > e {
                    e = end;
                }
                continue;
            }
            total += e - s;
            s = start;
            e = end;
        }
        total += e - s;
        total.num_milliseconds() as f64 / 3_600_000.0
    }

    /// Back-to-back day: a run of 3+ meetings with gaps <= 15 minutes, or 5+ total hours of meetings.
    pub fn is_back_to_back(meetings: &[Interval]) -> bool {
        let mut list: Vec<Interval> = meetings.iter().copied().filter(|(s, e)| e > s).collect();
        if list.is_empty() {
            return false;
        }
        list.sort_by_key(|(s, _)| *s);
        let total_hours: f64 = list
            .iter()
            .map(|(s, e)| (*e - *s).num_milliseconds() as f64 / 3_600_000.0)
            .sum();
        if total_hours >= 5.0 {
            return true;
        }
        let mut run = 1;
        let mut longest = 1;
        for i in 1..list.len() {
            if list[i].0 - list[i - 1].1 <= Duration::minutes(15) {
                run += 1;
            } else {
                run = 1;
            }
            longest = longest.max(run);
        }
        longest >= 3
    }
}
