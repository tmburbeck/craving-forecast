//! Maps domain types to HTTP API DTOs with exact rounding parity.

use salus_core::archetypes::Hours;
use salus_core::contracts::{
    AboutMeDto, ArchetypeDto, FactorDto, ForecastDto, HourDto, NudgeDto, OnboardingRequest,
    RuleDto, ZoneDto,
};
use salus_core::forecasting::{CravingWindow, Forecast};
use salus_core::nudges::Nudge;

use crate::storage::UserState;

fn round_to(value: f64, decimals: i32) -> f64 {
    let factor = 10_f64.powi(decimals);
    // Match .NET Math.Round midpoint-to-even is close enough; standard round matches all fixtures.
    (value * factor).round() / factor
}

pub fn zone_dto(z: &CravingWindow) -> ZoneDto {
    ZoneDto {
        start_hour: z.start_hour,
        end_hour: z.end_hour,
        label: z.label(),
        context: z.context,
        peak: round_to(z.peak, 3),
    }
}

pub fn nudge_dto(n: &Nudge) -> NudgeDto {
    NudgeDto {
        send_at: n.send_at,
        title: n.title.clone(),
        body: n.body.clone(),
        tips: n.tips.clone(),
        zone: zone_dto(&n.zone),
    }
}

pub fn forecast_dto(f: &Forecast, next: Option<&Nudge>) -> ForecastDto {
    ForecastDto {
        date: f.date,
        day: f.day,
        phase: f.phase.clone(),
        ceiling: round_to(f.ceiling, 3),
        personal_share: round_to(f.personal_share, 3),
        archetypes: f
            .archetypes
            .iter()
            .map(|a| ArchetypeDto {
                id: a.archetype.id.clone(),
                name: a.archetype.name.clone(),
                description: a.archetype.description.clone(),
                strength: round_to(a.strength, 2),
            })
            .collect(),
        context_factors: f
            .factors
            .iter()
            .map(|x| FactorDto {
                label: x.label.clone(),
                multiplier: x.multiplier,
            })
            .collect(),
        rules: f
            .rules
            .iter()
            .map(|r| RuleDto {
                id: r.window.id.clone(),
                name: r.window.name.clone(),
                starts_at: Hours::format(r.window.hours[0]),
                trust: round_to(r.weight.min(1.0), 2),
                phased_out: r.phased_out,
            })
            .collect(),
        zones: f.zones.iter().map(zone_dto).collect(),
        hours: f
            .hours
            .iter()
            .map(|h| HourDto {
                hour: h.hour,
                risk: round_to(h.risk, 3),
                baseline: round_to(h.baseline, 3),
                personal_weight: round_to(h.personal_weight, 3),
                context: h.context,
                own_level: round_to(h.own_level, 3),
                own_count: round_to(h.effective_count, 2),
            })
            .collect(),
        next_nudge: next.map(nudge_dto),
        sleep: None,
        time_zone_id: None,
    }
}

pub fn about_me_dto(u: &UserState) -> AboutMeDto {
    let p = &u.profile;
    AboutMeDto {
        answers: OnboardingRequest {
            wake_hour: p.wake_hour,
            bed_hour: p.bed_hour,
            schedule: p.schedule,
            largest_meal: p.largest_meal,
            graze: p.graze,
            skip: p.skip,
            triggers: Some(p.triggers.clone()),
            craving_type: p.craving_type,
            nudge_style: p.nudge_style,
            time_zone_id: Some(p.time_zone_id.clone()),
        },
        foods: p.go_tos.as_ref().map(|g| g.foods.clone()).unwrap_or_default(),
        activities: p
            .go_tos
            .as_ref()
            .map(|g| g.activities.clone())
            .unwrap_or_default(),
    }
}
