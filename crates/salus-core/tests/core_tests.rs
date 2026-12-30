use std::collections::{HashMap, HashSet};
use chrono::{DateTime, NaiveDate};
use regex::Regex;
use salus_core::contracts::{ForecastDto, OnboardingRequest};
use salus_core::models::{
    ActivityLevel, CheckIn, CheckInSource, CravingType, DailyContext, FeedbackVerdict, GoTos,
    GrazeDriver, MealTime, NudgeStyle, OnboardingProfile, RuleStats, SkippedMeal, SleepQuality,
    TimeZones, Trigger, WorkSchedule,
};
use salus_core::presentation::Notes;
use salus_core::{
    ArchetypeCatalog, ArchetypeMatcher, Checkout, CravingWindow, DayPart, FeedbackProcessor,
    ForecastEngine, GlpMode, GlpStage, Moved, NudgePlanner, PersonalizationSchedule, RuleTrust,
    SignalClassifier,
};

fn base_profile() -> OnboardingProfile {
    OnboardingProfile {
        wake_hour: 7,
        bed_hour: 23,
        schedule: WorkSchedule::Office,
        largest_meal: MealTime::Dinner,
        graze: GrazeDriver::Boredom,
        skip: SkippedMeal::None,
        triggers: vec![Trigger::Slump],
        craving_type: CravingType::Sweet,
        nudge_style: NudgeStyle::Mix,
        start_date: NaiveDate::from_ymd_opt(2026, 12, 1).unwrap(),
        time_zone_id: "UTC".into(),
        go_tos: None,
    }
}

#[test]
fn golden_saved_account_forecast_vector_matches_csharp_exactly() {
    let profile = base_profile();
    let check_ins = vec![
        CheckIn {
            at: DateTime::parse_from_rfc3339("2026-12-02T15:10:00+00:00").unwrap(),
            level: 8,
            context: vec![Trigger::Slump],
            weight: 1.0,
            source: CheckInSource::User,
            cues: None,
            mood: None,
            local_hour: None,
        },
        CheckIn {
            at: DateTime::parse_from_rfc3339("2026-12-03T21:00:00+00:00").unwrap(),
            level: 3,
            context: vec![],
            weight: 2.0,
            source: CheckInSource::Feedback,
            cues: None,
            mood: None,
            local_hour: None,
        },
    ];
    let context = DailyContext {
        date: NaiveDate::from_ymd_opt(2026, 12, 10).unwrap(),
        sleep: Some(SleepQuality::Poor),
        back_to_back_meetings: true,
        activity: None,
    };
    let mut stats = HashMap::new();
    stats.insert(
        "slump".into(),
        RuleStats {
            accurate: 2,
            missed: 1,
        },
    );

    let forecast = ForecastEngine::build(&profile, context.date, Some(&context), &check_ins, &stats);
    let rounded: Vec<String> = forecast
        .hours
        .iter()
        .map(|h| format!("{}", (h.risk * 100.0).round() as i32))
        .collect();
    assert_eq!(
        rounded.join(" "),
        "0 0 0 0 0 0 0 22 22 22 22 22 22 22 81 100 53 66 42 55 51 46 46 0"
    );
}

#[test]
fn wording_patterns_name_time_of_day_never_the_person() {
    let re = Regex::new(r"(?i)\b(?!hunger|later|after)\w+(er|or)\b").unwrap_or_else(|_| {
        // Rust regex has no negative lookahead; filter explicitly.
        Regex::new(r"(?i)\b\w+(er|or)\b").unwrap()
    });
    for a in ArchetypeCatalog::all() {
        for m in re.find_iter(&a.name) {
            let word = m.as_str().to_lowercase();
            assert!(
                matches!(word.as_str(), "hunger" | "later" | "after"),
                "Archetype name '{}' contains forbidden label word '{}'",
                a.name,
                word
            );
        }
    }
}

#[test]
fn wording_tips_never_set_portion_or_limit_food() {
    let digits = Regex::new(r"\d").unwrap();
    let banned = Regex::new(
        r"(?i)\b(cups?|portion\w*|calorie\w*|instead|wait it out|distract\w*|limit|only|one treat|put the bag away|close the kitchen|brush your teeth|resist|avoid|guilt\w*|healthy|better)\b",
    )
    .unwrap();
    for ct in [CravingType::Sweet, CravingType::Salty, CravingType::Both] {
        for ns in [NudgeStyle::Snack, NudgeStyle::Distract, NudgeStyle::Mix] {
            let mut p = base_profile();
            p.craving_type = ct;
            p.nudge_style = ns;
            for t in Trigger::ALL {
                for dark in [false, true] {
                    for tip in NudgePlanner::tips_for(&p, t, 0, dark) {
                        assert!(!digits.is_match(&tip), "digit in tip: {tip}");
                        assert!(!banned.is_match(&tip), "banned word in tip: {tip}");
                    }
                }
            }
        }
    }
}

#[test]
fn every_nudge_says_eat_if_hungry_before_offering_tips() {
    let p = base_profile();
    let date = NaiveDate::from_ymd_opt(2026, 11, 20).unwrap();
    let zone = CravingWindow {
        start_hour: 15,
        end_hour: 16,
        context: Trigger::Slump,
        peak: 0.7,
        hours: vec![15, 16],
    };
    let f = salus_core::Forecast {
        date,
        day: 5,
        phase: "Learning".into(),
        ceiling: 0.3,
        personal_share: 0.2,
        archetypes: vec![],
        rules: vec![],
        factors: vec![],
        hours: vec![],
        zones: vec![zone],
    };
    for quiet in [false, true] {
        for n in NudgePlanner::plan(&p, &f, quiet) {
            let eat = n
                .body
                .find("If you're hungry, eat.")
                .expect("must include eat cue");
            let tip = n.body.find(&n.tips[0]).expect("must include first tip");
            assert!(eat < tip, "eat cue must precede tip: {}", n.body);
        }
    }
    assert_eq!(
        Notes::HUNGER,
        "Salus won't ask you to resist physical hunger. If you're hungry, eat."
    );
}

#[test]
fn signal_classifier_thresholds_and_overlap_merging() {
    assert_eq!(SignalClassifier::sleep(5.5), SleepQuality::Poor);
    assert_eq!(SignalClassifier::sleep(6.0), SleepQuality::Poor);
    assert_eq!(SignalClassifier::sleep(6.5), SleepQuality::Ok);
    assert_eq!(SignalClassifier::sleep(7.0), SleepQuality::Good);
    assert_eq!(SignalClassifier::sleep(10.0), SleepQuality::Good);
    assert_eq!(SignalClassifier::activity(3999.0), ActivityLevel::Low);
    assert_eq!(SignalClassifier::activity(5000.0), ActivityLevel::Normal);
    assert_eq!(SignalClassifier::activity(10001.0), ActivityLevel::High);

    let t = |s: &str| DateTime::parse_from_rfc3339(s).unwrap();
    let intervals = vec![
        (t("2026-12-01T00:00:00Z"), t("2026-12-01T04:00:00Z")),
        (t("2026-12-01T03:00:00Z"), t("2026-12-01T07:30:00Z")),
    ];
    assert!((SignalClassifier::hours_asleep(&intervals) - 7.5).abs() < 1e-9);

    let meetings = vec![
        (t("2026-12-01T09:00:00Z"), t("2026-12-01T10:00:00Z")),
        (t("2026-12-01T10:10:00Z"), t("2026-12-01T11:00:00Z")),
        (t("2026-12-01T11:15:00Z"), t("2026-12-01T12:00:00Z")),
    ];
    assert!(SignalClassifier::is_back_to_back(&meetings));
}

#[test]
fn rule_trust_phases_out_after_misses() {
    assert!((RuleTrust::weight(None) - 1.0).abs() < 1e-9);
    let missed = RuleStats {
        accurate: 0,
        missed: 6,
    };
    assert!(RuleTrust::is_phased_out(Some(&missed)));
    assert!((PersonalizationSchedule::ceiling(1) - 0.0).abs() < 1e-9);
    assert!((PersonalizationSchedule::ceiling(7) - 0.5).abs() < 1e-9);
    assert!((PersonalizationSchedule::ceiling(14) - 1.0).abs() < 1e-9);
}

#[test]
fn glp_mode_weights_and_quiet_hunger_rules() {
    let t0 = DateTime::parse_from_rfc3339("2026-12-01T12:00:00Z").unwrap();
    let t1 = DateTime::parse_from_rfc3339("2026-12-20T12:00:00Z").unwrap();
    let mut ratings = HashMap::new();
    ratings.insert(
        "slump".into(),
        RuleStats {
            accurate: 3,
            missed: 1,
        },
    );
    let mode = GlpMode::start(GlpStage::Starting, t0, Some(&ratings));
    assert!(mode.quiet_hunger(t1));
    assert!(!mode.relearning(t1));

    let earlier = CheckIn {
        at: DateTime::parse_from_rfc3339("2026-11-30T15:00:00Z").unwrap(),
        level: 8,
        context: vec![],
        weight: 1.0,
        source: CheckInSource::User,
        cues: None,
        mood: None,
        local_hour: None,
    };
    assert!(mode.weigh(&[earlier]).is_empty());

    let stopped = mode.move_to(GlpStage::Stopped, t1, None);
    assert!(stopped.quiet_hunger(t1 + chrono::Duration::days(10)));
    assert!(!stopped.quiet_hunger(t1 + chrono::Duration::days(30)));
}

#[test]
fn checkout_feedback_and_timezone_helpers_work() {
    let p = base_profile();
    let date = NaiveDate::from_ymd_opt(2026, 12, 10).unwrap();
    let f = ForecastEngine::build(&p, date, None, &[], &HashMap::new());
    let local_now = date.and_hms_opt(21, 30, 0).unwrap();
    assert_eq!(Checkout::day_for(&p, local_now), Some(date));
    let parts = Checkout::parts(&p, date, local_now);
    assert!(parts.contains(&DayPart::Morning));
    assert!(parts.contains(&DayPart::Afternoon));
    let res = Checkout::apply(
        &p,
        &f,
        &[DayPart::Afternoon],
        &HashSet::new(),
        local_now,
        &HashMap::new(),
    );
    assert!(!res.new_check_ins.is_empty());

    let mut p_night = p.clone();
    p_night.wake_hour = 16;
    p_night.bed_hour = 8;
    let moved = Moved::rules(&p, &p_night);
    assert!(moved.contains("slump"));

    let _ = ArchetypeMatcher::match_profile(&p_night);
    assert_eq!(
        GoTos::tidy(["  Toast. ", "toast", "", "  Apple  and peanut butter"]),
        vec!["Toast", "Apple and peanut butter"]
    );
    assert_eq!(TimeZones::move_to(Some("America/Chicago"), "UTC"), None);
    assert_eq!(
        TimeZones::move_to(Some("America/Chicago"), "Europe/Paris"),
        Some("Europe/Paris".into())
    );
    let _ = FeedbackProcessor::CONFIRM_WEIGHT;
    let _ = FeedbackVerdict::Accurate;
}

#[test]
fn serde_contracts_match_camel_case_and_pascal_case_enums() {
    let json = serde_json::to_string(&OnboardingRequest {
        wake_hour: 7,
        bed_hour: 23,
        schedule: WorkSchedule::Office,
        largest_meal: MealTime::Dinner,
        graze: GrazeDriver::Boredom,
        skip: SkippedMeal::None,
        triggers: Some(vec![Trigger::Slump]),
        craving_type: CravingType::Sweet,
        nudge_style: NudgeStyle::Mix,
        time_zone_id: Some("UTC".into()),
    })
    .unwrap();
    assert!(json.contains("\"wakeHour\":7"));
    assert!(json.contains("\"schedule\":\"Office\""));
    assert!(json.contains("\"triggers\":[\"Slump\"]"));
    assert!(json.contains("\"skip\":\"None\""));
    let _ = std::any::type_name::<ForecastDto>();
}
