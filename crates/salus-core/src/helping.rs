//! "What's been helping": surfaces the person's own recent answers without counting or ranking.

use std::collections::{HashMap, HashSet};
use chrono::{DateTime, Duration, FixedOffset, NaiveDate};
use chrono_tz::Tz;
use serde::{Deserialize, Serialize};

use crate::contracts::HelpingDto;
use crate::loop_state::{CravingLoop, FollowUpAnswer, LoopChoice};
use crate::models::GoTos;
use crate::presentation::HelpText;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum Help {
    WhatIWanted,
    NoRush,
    Company,
    InTime,
    Time,
    Moving,
    Talking,
    Hobby,
    Rest,
    Eating,
}

impl Help {
    pub const ALL: [Help; 10] = [
        Help::WhatIWanted,
        Help::NoRush,
        Help::Company,
        Help::InTime,
        Help::Time,
        Help::Moving,
        Help::Talking,
        Help::Hobby,
        Help::Rest,
        Help::Eating,
    ];
}

pub struct Helping;

impl Helping {
    pub const MOST: usize = 4;

    pub fn remembered() -> Duration {
        Duration::days(90)
    }

    pub fn asks(answer: Option<FollowUpAnswer>) -> bool {
        matches!(
            answer,
            Some(FollowUpAnswer::Better | FollowUpAnswer::Weaker)
        )
    }

    pub fn answers_for(choice: LoopChoice) -> &'static [Help] {
        if choice == LoopChoice::Ate {
            &[Help::WhatIWanted, Help::NoRush, Help::Company, Help::InTime]
        } else {
            &[
                Help::Time,
                Help::Moving,
                Help::Talking,
                Help::Hobby,
                Help::Rest,
                Help::Eating,
            ]
        }
    }

    pub fn own_for(choice: LoopChoice, go_tos: Option<&GoTos>) -> &[String] {
        if choice == LoopChoice::Ate {
            &[]
        } else {
            go_tos.map(|g| g.activities.as_slice()).unwrap_or(&[])
        }
    }

    pub fn for_loops(
        loops: &[CravingLoop],
        go_tos: Option<&GoTos>,
        tz: Tz,
        now: DateTime<FixedOffset>,
    ) -> Option<HelpingDto> {
        let mut said: Vec<(DateTime<FixedOffset>, bool, String)> = Vec::new();
        for l in loops {
            if now - l.at > Self::remembered() {
                continue;
            }
            let text = if let Some(help) = l.helped {
                Some(HelpText::of(help).to_string())
            } else if let Some(own_name) = &l.helped_own {
                Self::own_for(l.choice, go_tos)
                    .iter()
                    .find(|x| x.eq_ignore_ascii_case(own_name))
                    .cloned()
            } else {
                None
            };
            if let Some(t) = text {
                said.push((l.at, l.choice == LoopChoice::Ate, t));
            }
        }
        if said.is_empty() {
            return None;
        }

        let pick = |ate: bool| -> Vec<String> {
            let mut groups: HashMap<String, (HashSet<NaiveDate>, DateTime<FixedOffset>)> =
                HashMap::new();
            for (at, is_ate, text) in &said {
                if *is_ate != ate {
                    continue;
                }
                let day = at.with_timezone(&tz).date_naive();
                let entry = groups.entry(text.clone()).or_insert_with(|| (HashSet::new(), *at));
                entry.0.insert(day);
                if *at > entry.1 {
                    entry.1 = *at;
                }
            }
            let mut ranked: Vec<(String, usize, DateTime<FixedOffset>)> = groups
                .into_iter()
                .map(|(k, (days, latest))| (k, days.len(), latest))
                .collect();
            ranked.sort_by(|a, b| b.1.cmp(&a.1).then_with(|| b.2.cmp(&a.2)));
            ranked.into_iter().take(Self::MOST).map(|(k, _, _)| k).collect()
        };

        Some(HelpingDto {
            cravings: pick(false),
            eating: pick(true),
        })
    }
}
