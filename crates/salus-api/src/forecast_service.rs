//! Glue between stored user state, clock, Premium gating, and the pure `salus-core` engine.

use chrono::{DateTime, Duration, FixedOffset, NaiveDate, NaiveDateTime, Timelike, Utc};

use salus_core::checkout::Checkout;
use salus_core::contracts::{
    AsksDto, CheckoutDto, FollowUpDto, ForecastDto, GlpDto, StoryDto, VestaDto, VestaTime,
};
use salus_core::forecasting::{Forecast, ForecastEngine};
use salus_core::helping::Helping;
use salus_core::loop_state::FollowUps;
use salus_core::models::{date_key, CheckInSource, Moved, OnboardingProfile};
use salus_core::nudges::{Nudge, NudgePlanner};
use salus_core::presentation::WeeklyText;
use salus_core::weekly::{WeekAnswers, WeeklyStory};

use crate::config::AppConfig;
use crate::mapping;
use crate::storage::UserState;
use crate::vesta::{VestaChats, VestaFoods, VestaMoment};

pub struct ForecastService {
    pub config: AppConfig,
}

impl ForecastService {
    pub fn new(config: AppConfig) -> Self {
        Self { config }
    }

    pub fn now(&self) -> DateTime<FixedOffset> {
        Utc::now().fixed_offset()
    }

    pub fn local_now(&self, p: &OnboardingProfile) -> NaiveDateTime {
        self.now().with_timezone(&p.time_zone()).naive_local()
    }

    pub fn today(&self, p: &OnboardingProfile) -> NaiveDate {
        self.local_now(p).date()
    }

    pub fn has_premium(&self, u: &UserState, email: &str) -> bool {
        let active_plan = u
            .premium
            .as_ref()
            .is_some_and(|p| p.until.is_none_or(|end| end > self.now()));
        active_plan || self.config.is_tester(email)
    }

    pub fn quiet_hunger(&self, u: &UserState) -> bool {
        u.glp.as_ref().is_some_and(|g| g.quiet_hunger(self.now()))
    }

    pub fn forecast_for(&self, u: &UserState, date: NaiveDate) -> Forecast {
        let fitted = Moved::fitting(&u.check_ins, &u.profile, u.hours_changed_at);
        let check_ins = u
            .glp
            .as_ref()
            .map(|g| g.weigh(&fitted))
            .unwrap_or(fitted);
        let rule_stats = u
            .glp
            .as_ref()
            .map(|g| g.since(&u.rule_stats))
            .unwrap_or_else(|| u.rule_stats.clone());
        ForecastEngine::build(&u.profile, date, u.context_for(date), &check_ins, &rule_stats)
    }

    pub fn upcoming_nudges(&self, u: &UserState, days: i32) -> Vec<Nudge> {
        let today = self.today(&u.profile);
        let now = self.now();
        let count = days.clamp(1, 7) as i64;
        let mut out = Vec::new();
        for i in 0..count {
            let f = self.forecast_for(u, today + Duration::days(i));
            for n in NudgePlanner::plan(&u.profile, &f, self.quiet_hunger(u)) {
                if n.send_at > now && u.notifications.sends_heads_up(n.send_at) {
                    out.push(n);
                }
            }
        }
        out.sort_by_key(|n| n.send_at);
        out
    }

    fn upcoming_checkouts(&self, u: &UserState) -> Vec<DateTime<FixedOffset>> {
        let today = self.today(&u.profile);
        let now = self.now();
        (-1..7)
            .map(|i| today + Duration::days(i))
            .filter(|day| !u.checkouts.contains(&date_key(*day)))
            .map(|day| Checkout::send_at(&u.profile, day))
            .filter(|at| *at > now && u.notifications.sends_checkout(*at))
            .take(7)
            .collect()
    }

    pub fn vesta_now(&self, u: &UserState, during: Option<VestaTime>) -> VestaMoment {
        let local = self.local_now(&u.profile);
        let today = local.date();
        let hour = local.hour() as i32;
        let tz = u.profile.time_zone();
        let monday = WeeklyStory::week(today).0 + Duration::days(7);
        let earlier = u
            .check_ins
            .iter()
            .filter(|c| {
                c.source == CheckInSource::User
                    && c.level >= 5
                    && c.at.with_timezone(&tz).date_naive() == today
            })
            .max_by_key(|c| c.at)
            .cloned();
        let go_tos: Vec<String> = u
            .profile
            .go_tos
            .as_ref()
            .map(|g| {
                g.foods
                    .iter()
                    .filter(|f| VestaFoods::can_offer(f))
                    .cloned()
                    .collect()
            })
            .unwrap_or_default();
        let trying = if self.quiet_hunger(u) {
            None
        } else {
            u.experiments
                .iter()
                .find(|e| e.week == monday)
                .map(|e| WeeklyText::of(&e.focus).0)
        };
        VestaMoment {
            time: during.unwrap_or_else(|| VestaChats::time_at(hour)),
            day: today,
            hour,
            cold: VestaChats::is_cold(local, tz),
            quiet_hunger: self.quiet_hunger(u),
            windows: self.forecast_for(u, today).zones,
            sleep: u.context_for(today).and_then(|c| c.sleep),
            earlier,
            go_tos,
            trying,
        }
    }

    pub fn asks(&self, u: &UserState, email: &str) -> AsksDto {
        let now = self.now();
        let tz = u.profile.time_zone();
        let local = self.local_now(&u.profile);

        let glp = u.glp.as_ref().map(|g| GlpDto {
            stage: g.stage(),
            meal_hours: g.meal_hours.clone(),
            ask_comfort: g.ask_comfort(now, tz),
            ask_change: g.ask_change(now),
            quiet_hunger: g.quiet_hunger(now),
            relearning: g.relearning(now),
            worth_a_call: g.worth_a_call(now, tz),
        });

        let checkout = Checkout::day_for(&u.profile, local).and_then(|evening| {
            if u.checkouts.contains(&date_key(evening)) {
                None
            } else {
                Some(CheckoutDto {
                    date: evening,
                    parts: Checkout::parts(&u.profile, evening, local),
                })
            }
        });
        let evenings = self.upcoming_checkouts(u);

        let mut dto = if u.consent_now() != Some(true) {
            AsksDto {
                keep_answers: u.consent_now(),
                follow_up: None,
                again: u
                    .consent
                    .as_ref()
                    .is_some_and(|c| c.now().is_none()),
                glp,
                checkout,
                evenings: Some(evenings),
                notifications: Some(u.notifications.clone()),
                helping: None,
                vesta: None,
                look: None,
            }
        } else {
            let follow_up = FollowUps::due(&u.loops, now).map(|loop_item| FollowUpDto {
                loop_id: loop_item.id,
                choice: loop_item.choice,
                own: Some(Helping::own_for(loop_item.choice, u.profile.go_tos.as_ref()).to_vec()),
            });
            AsksDto {
                keep_answers: Some(true),
                follow_up,
                again: false,
                glp,
                checkout,
                evenings: Some(evenings),
                notifications: Some(u.notifications.clone()),
                helping: Helping::for_loops(&u.loops, u.profile.go_tos.as_ref(), tz, now),
                vesta: None,
                look: None,
            }
        };

        if self.has_premium(u, email) {
            let at = self.vesta_now(u, None);
            let chat = VestaChats::for_moment(&at);
            if let Some(hello) = chat.hello() {
                dto.vesta = Some(VestaDto {
                    time: at.time,
                    hello: hello.to_string(),
                });
            }
            dto.look = Some(u.look);
        }
        dto
    }

    pub fn week(&self, u: &UserState) -> StoryDto {
        let days: Vec<_> = u.contexts.values().cloned().collect();
        let answers = WeekAnswers {
            check_ins: &u.check_ins,
            days: &days,
            hunger: &u.hunger,
            loops: &u.loops,
            fullness: &u.fullness,
            experiments: &u.experiments,
            quiet_hunger: self.quiet_hunger(u),
        };
        WeeklyStory::for_answers(&answers, u.profile.time_zone(), self.today(&u.profile))
    }

    pub fn try_experiment(&self, u: &mut UserState, yes: bool) {
        let days: Vec<_> = u.contexts.values().cloned().collect();
        let answers = WeekAnswers {
            check_ins: &u.check_ins,
            days: &days,
            hunger: &u.hunger,
            loops: &u.loops,
            fullness: &u.fullness,
            experiments: &u.experiments,
            quiet_hunger: self.quiet_hunger(u),
        };
        u.experiments =
            WeeklyStory::choose(&answers, u.profile.time_zone(), self.today(&u.profile), yes);
    }

    pub fn dto(&self, u: &UserState, date: NaiveDate) -> ForecastDto {
        let f = self.forecast_for(u, date);
        let mut plan = NudgePlanner::plan(&u.profile, &f, self.quiet_hunger(u));
        if date == self.today(&u.profile) && u.profile.bed_hour_extended() > 24 {
            let tomorrow = self.forecast_for(u, date + Duration::days(1));
            for n in NudgePlanner::plan(&u.profile, &tomorrow, self.quiet_hunger(u)) {
                if n.zone.start_hour + 24 < u.profile.bed_hour_extended() {
                    plan.push(n);
                }
            }
        }
        let now = self.now();
        let next = plan
            .iter()
            .filter(|n| n.send_at > now)
            .min_by_key(|n| n.send_at);
        let mut dto = mapping::forecast_dto(&f, next);
        dto.sleep = u.context_for(date).and_then(|c| c.sleep);
        dto.time_zone_id = Some(u.profile.time_zone_id.clone());
        dto
    }
}
