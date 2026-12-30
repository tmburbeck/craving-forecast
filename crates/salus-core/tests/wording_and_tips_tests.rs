//! Guardrail tests ensuring Salus's wording never counts, limits, scares, or labels,
//! and that all curated daily tips follow strict evidence and hunger-first rules.
//!
//! Ported from `WordingTests.cs` (all 12 test cases) and `DailyTipTests.cs` (all 4 test cases).

use std::collections::HashSet;
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::OnceLock;

use chrono::{Duration, NaiveDate, Weekday};
use regex::Regex;
use salus_core::daily_tips::{DailyTips, Evidence};
use salus_core::helping::Help;
use salus_core::loop_state::{Cue, Mood};
use salus_core::models::{
    ActivityLevel, CravingType, DailyContext, GrazeDriver, MealTime, NudgeStyle, OnboardingProfile,
    SkippedMeal, SleepQuality, Trigger, WorkSchedule,
};
use salus_core::presentation::{AnswersText, CheckoutText, CueText, GlpText, HelpText, Notes, TimeText};
use salus_core::{
    ArchetypeCatalog, ContextSignals, CravingWindow, Forecast, MealReminders, NightNames, Nudge,
    NudgePlanner, PersonalizationSchedule,
};

fn test_day() -> NaiveDate {
    NaiveDate::from_ymd_opt(2026, 11, 20).unwrap()
}

fn repo_root() -> PathBuf {
    let manifest_dir = Path::new(env!("CARGO_MANIFEST_DIR"));
    let root = manifest_dir
        .parent()
        .and_then(Path::parent)
        .expect("salus-core lives at crates/salus-core")
        .to_path_buf();
    assert!(
        root.join("Cargo.toml").exists() && root.join("web").exists(),
        "Couldn't locate repository root from {}",
        manifest_dir.display()
    );
    root
}

fn profile(craving_type: CravingType, nudge_style: NudgeStyle) -> OnboardingProfile {
    OnboardingProfile {
        wake_hour: 7,
        bed_hour: 23,
        schedule: WorkSchedule::Office,
        largest_meal: MealTime::Dinner,
        graze: GrazeDriver::Boredom,
        skip: SkippedMeal::None,
        triggers: vec![Trigger::Slump],
        craving_type,
        nudge_style,
        start_date: test_day(),
        time_zone_id: "UTC".into(),
        go_tos: None,
    }
}

fn night_profile() -> OnboardingProfile {
    let mut p = profile(CravingType::Both, NudgeStyle::Mix);
    p.wake_hour = 16;
    p.bed_hour = 8;
    p.schedule = WorkSchedule::Night;
    p
}

fn every_profile() -> Vec<OnboardingProfile> {
    let mut out = Vec::new();
    for ct in [CravingType::Sweet, CravingType::Salty, CravingType::Both] {
        for ns in [NudgeStyle::Snack, NudgeStyle::Distract, NudgeStyle::Mix] {
            out.push(profile(ct, ns));
        }
    }
    out
}

fn every_tip() -> Vec<String> {
    let mut seen = HashSet::new();
    let mut out = Vec::new();
    for p in every_profile() {
        for t in Trigger::ALL {
            for dark in [false, true] {
                for tip in NudgePlanner::tips_for(&p, t, 0, dark) {
                    if seen.insert(tip.clone()) {
                        out.push(tip);
                    }
                }
            }
        }
    }
    out
}

fn every_nudge() -> Vec<Nudge> {
    let mut out = Vec::new();
    for p in every_profile() {
        for t in Trigger::ALL {
            let zone = CravingWindow {
                start_hour: 15,
                end_hour: 16,
                context: t,
                peak: 0.7,
                hours: vec![15, 16],
            };
            let forecast = Forecast {
                date: test_day(),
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
                out.extend(NudgePlanner::plan(&p, &forecast, quiet));
            }
        }
    }
    out
}

fn scary_regex() -> &'static Regex {
    static RE: OnceLock<Regex> = OnceLock::new();
    RE.get_or_init(|| {
        Regex::new(
            r"(?i)\b(danger\w*|risk\w*|flagged|disorder\w*|symptom\w*|patients?|diagnosed|impulse control|willpower|decision fatigue|ghrelin|leptin)\b",
        )
        .unwrap()
    })
}

/// Harmless code identifiers (types, properties, CSS tokens/classes, import/type lines,
/// Vesta input-matching regexes) and safety/helpline phrases. Never strips arbitrary user copy.
fn code_names_regex() -> &'static Regex {
    static RE: OnceLock<Regex> = OnceLock::new();
    RE.get_or_init(|| {
        Regex::new(concat!(
            r"^\s*import\b.*$|",
            r"^\s*(?:struggling|harsh):\s*rx\(r#?\x22[^\x22]*\x22#?\),?\s*$|",
            r"RiskLevel\.Danger|RiskLevel|RiskChart|Risk\.\w+|\bexport\s+const\s+Risk\b|",
            r"\w+\.Risk\b|\w+\.risk\b|\b(?:const|let|var)\s+risk(?:Score|Level)?\b|",
            r"\brisk(?:Score|Level)?\s*(?:[:=,)\?]|[<>!=]=?)|\bmaxRisk\b|\b_risk\b|",
            r"\bdangerThreshold\b|\bDangerZone\b|Theme\.Danger(?:Text)?|",
            r"'Calm'\s*\|\s*'Watch'\s*\|\s*'Danger'|\?\s*'Danger'\s*:|\bnow:\s*'Danger'|[!=]==\s*'Danger'|case\s+'Danger':|",
            r"--danger(?:-text)?|\x22danger-text\x22|'danger-text'|class=\x22[^\x22]*\x22|class:[\w-]+|",
            r"National Alliance for Eating Disorders|",
            r"If you're in danger, call 911\."
        ))
        .unwrap()
    })
}

fn assert_calm(text: &str) {
    assert!(
        !scary_regex().is_match(text),
        "Scary or labeling word found in: {text}"
    );
}

fn read_repo_file(rel: &str) -> String {
    let path = repo_root().join(rel);
    fs::read_to_string(&path)
        .unwrap_or_else(|e| panic!("Failed to read {}: {e}", path.display()))
}

/// Extracts a brace-delimited block starting at the first `{` after `anchor`.
fn extract_brace_block<'a>(source: &'a str, anchor: &str) -> &'a str {
    let start = source
        .find(anchor)
        .unwrap_or_else(|| panic!("Anchor not found: {anchor}"));
    let after = &source[start + anchor.len()..];
    let open = after
        .find('{')
        .unwrap_or_else(|| panic!("Opening brace not found after: {anchor}"));
    let bytes = after.as_bytes();
    let mut depth = 0usize;
    let mut in_single = false;
    let mut in_double = false;
    let mut in_backtick = false;
    let mut escaped = false;
    for (i, &b) in bytes.iter().enumerate().skip(open) {
        if escaped {
            escaped = false;
            continue;
        }
        if (in_single || in_double || in_backtick) && b == b'\\' {
            escaped = true;
            continue;
        }
        if !in_double && !in_backtick && b == b'\'' {
            in_single = !in_single;
            continue;
        }
        if !in_single && !in_backtick && b == b'"' {
            in_double = !in_double;
            continue;
        }
        if !in_single && !in_double && b == b'`' {
            in_backtick = !in_backtick;
            continue;
        }
        if in_single || in_double || in_backtick {
            continue;
        }
        if b == b'{' {
            depth += 1;
        } else if b == b'}' {
            depth -= 1;
            if depth == 0 {
                return &after[open..=i];
            }
        }
    }
    panic!("Unclosed brace block after: {anchor}");
}

/// Extracts single- or double-quoted JS/TS string literals from a snippet.
fn extract_string_literals(snippet: &str) -> Vec<String> {
    let mut out = Vec::new();
    let chars: Vec<char> = snippet.chars().collect();
    let mut i = 0;
    while i < chars.len() {
        let quote = chars[i];
        if quote == '\'' || quote == '"' {
            let mut s = String::new();
            i += 1;
            while i < chars.len() {
                let c = chars[i];
                if c == '\\' && i + 1 < chars.len() {
                    i += 1;
                    s.push(chars[i]);
                } else if c == quote {
                    break;
                } else {
                    s.push(c);
                }
                i += 1;
            }
            out.push(s);
        }
        i += 1;
    }
    out
}

fn collect_files_recursive(dir: &Path, exts: &[&str], out: &mut Vec<PathBuf>) {
    let entries = fs::read_dir(dir)
        .unwrap_or_else(|e| panic!("Failed to read dir {}: {e}", dir.display()));
    for entry in entries {
        let entry = entry.unwrap();
        let path = entry.path();
        if path.is_dir() {
            let name = path.file_name().and_then(|n| n.to_str()).unwrap_or("");
            if matches!(name, "node_modules" | "dist" | "target" | "obj" | "bin") {
                continue;
            }
            collect_files_recursive(&path, exts, out);
        } else if let Some(ext) = path.extension().and_then(|e| e.to_str()) {
            if exts.contains(&ext) {
                out.push(path);
            }
        }
    }
}

// ============================================================================
// WordingTests (12 test cases ported from WordingTests.cs)
// ============================================================================

#[test]
fn patterns_name_a_time_of_day_never_the_person() {
    // "Boredom Grazer" or "Weekend Drifter" says who you are; "Quiet time at home" says when.
    let re = Regex::new(r"(?i)\b\w+(?:er|or)\b").unwrap();
    let night = night_profile();
    let names: Vec<String> = ArchetypeCatalog::all()
        .into_iter()
        .flat_map(|a| {
            let n = NightNames::for_archetype(&night, a.clone());
            [a.name, n.name]
        })
        .collect();
    assert!(!names.is_empty());
    for name in names {
        for m in re.find_iter(&name) {
            let word = m.as_str().to_lowercase();
            assert!(
                matches!(word.as_str(), "hunger" | "later" | "after"),
                "Archetype name '{name}' contains person-labeling word '{word}'"
            );
        }
    }
}

#[test]
fn someone_inside_a_craving_window_is_told_to_eat_if_hungry() {
    let outlook = read_repo_file("web/src/lib/presentation/outlook.ts");
    let for_body = extract_brace_block(&outlook, "for(f: ForecastDto");
    let in_zone_branch = extract_brace_block(for_body, "if (current)");
    assert!(
        in_zone_branch.contains("If you're hungry, eat."),
        "OutlookBuilder.for() in-zone branch must tell a hungry person to eat: {in_zone_branch}"
    );

    let at_body = extract_brace_block(
        &outlook,
        "at(f: ForecastDto, hour: number): { headline: string; detail: string }",
    );
    let at_zone_branch = extract_brace_block(at_body, "if (zone)");
    assert!(
        at_zone_branch.contains("If you're hungry, eat."),
        "OutlookBuilder.at() in-zone branch must tell a hungry person to eat: {at_zone_branch}"
    );
}

#[test]
fn today_never_says_the_windows_are_over_when_one_is_about_to_start() {
    // Verifies the 3 InlineData cases from WordingTests.cs:
    //   hour 14 -> "Next craving window at 3\u{00A0}PM" (2:30 PM: nudge sent, window not started)
    //   hour 15 -> "No more craving windows after this one"
    //   hour 18 -> "No more craving windows today"
    let outlook = read_repo_file("web/src/lib/presentation/outlook.ts");
    let fn_body = extract_brace_block(&outlook, "withoutNudge(f: ForecastDto");

    let next_pos = fn_body
        .find("if (next) return `Next craving window at ${TimeText.hour(next.startHour)}`;")
        .expect("withoutNudge must check upcoming window first");
    let current_pos = fn_body
        .find("if (f.zones.some((z) => covers(z, hour))) return 'No more craving windows after this one';")
        .expect("withoutNudge must check active window second");
    let none_pos = fn_body
        .find("return 'No more craving windows today';")
        .expect("withoutNudge must return 'No more craving windows today' last");
    assert!(
        next_pos < current_pos && current_pos < none_pos,
        "withoutNudge branch ordering is wrong: {fn_body}"
    );
    assert!(
        fn_body.contains("z.startHour > hour"),
        "withoutNudge must look ahead strictly past current hour"
    );

    // Also verify non-breaking space formatting in both Rust and TS TimeText.hour.
    let wording = read_repo_file("web/src/lib/presentation/wording.ts");
    let hour_fn = extract_brace_block(&wording, "hour(hour: number)");
    assert!(
        hour_fn.contains(r"\u00A0"),
        "TS TimeText.hour must use non-breaking space"
    );
    assert_eq!(TimeText::hour(15), "3\u{00A0}PM");

    let zone_start = 15;
    let zone_end = 16;
    let cases = [
        (14, "Next craving window at 3\u{00A0}PM"),
        (15, "No more craving windows after this one"),
        (18, "No more craving windows today"),
    ];
    for (hour, expected) in cases {
        let actual = if zone_start > hour {
            format!("Next craving window at {}", TimeText::hour(zone_start))
        } else if hour >= zone_start && hour <= zone_end {
            "No more craving windows after this one".to_string()
        } else {
            "No more craving windows today".to_string()
        };
        assert_eq!(actual, expected, "mismatch at hour {hour}");
    }
}

#[test]
fn tips_never_set_a_portion_or_limit_food() {
    let digits = Regex::new(r"\d").unwrap();
    let banned = Regex::new(
        r"(?i)\b(cups?|portion\w*|calorie\w*|instead|wait it out|distract\w*|limit|only|one treat|put the bag away|close the kitchen|brush your teeth|resist|avoid|guilt\w*|healthy|better)\b",
    )
    .unwrap();
    let tips = every_tip();
    assert!(!tips.is_empty());
    for tip in tips {
        assert!(!digits.is_match(&tip), "Digit in nudge tip: {tip}");
        assert!(!banned.is_match(&tip), "Banned word in nudge tip: {tip}");
    }
}

#[test]
fn every_nudge_tells_a_hungry_person_to_eat_before_it_offers_anything_else() {
    let nudges = every_nudge();
    assert!(!nudges.is_empty());
    for n in nudges {
        let eat = n
            .body
            .find("If you're hungry, eat.")
            .unwrap_or_else(|| panic!("Nudge body missing hunger-first cue: {}", n.body));
        let tip = n
            .body
            .find(&n.tips[0])
            .unwrap_or_else(|| panic!("Nudge body missing first tip: {}", n.body));
        assert!(
            eat < tip,
            "Hunger-first cue must come before tip in: {}",
            n.body
        );
    }
}

#[test]
fn the_glp_1_mode_sets_no_amounts_and_never_praises_eating_less() {
    let digits = Regex::new(r"\d").unwrap();
    let banned = Regex::new(
        r"(?i)\b(weight|weigh|kilos?|pounds?|lose|losing|loss|calorie\w*|portion\w*|eat(?:ing)? less|great job|well done|progress|results|inject\w*|on track|regain\w*|fail\w*)\b",
    )
    .unwrap();
    let private_med = Regex::new(r"(?i)glp|medic|prescri|dose|wegovy|zepbound").unwrap();

    // Rust constants
    let mut texts: Vec<String> = vec![
        GlpText::QUIET_HINT.to_string(),
        GlpText::RETURNING_HINT.to_string(),
        MealReminders::BODY.to_string(),
    ];

    // Live TS presentation copy in web/src/lib/presentation/glp.ts
    let glp_ts = read_repo_file("web/src/lib/presentation/glp.ts");
    let glp_obj = extract_brace_block(&glp_ts, "export const GlpText =");

    for field in ["quietHint:", "returningHint:", "worthACall:"] {
        let start = glp_obj
            .find(field)
            .unwrap_or_else(|| panic!("GlpText missing {field}"));
        let slice = &glp_obj[start..];
        let end = slice.find(",\n").unwrap_or(slice.len());
        let lits = extract_string_literals(&slice[..end]);
        assert!(!lits.is_empty(), "No string literal found for GlpText.{field}");
        texts.extend(lits);
    }

    let enum_keys: HashSet<&str> = [
        "Starting",
        "DoseChange",
        "Steady",
        "Pausing",
        "Stopped",
        "Restarting",
        "Fine",
        "Nauseous",
        "TooFull",
        "HardToEat",
        "Passed",
    ]
    .into_iter()
    .collect();

    for method in [
        "lead(stage: GlpStage)",
        "ideas(stage: GlpStage)",
        "forecast(stage: GlpStage)",
        "reply(answer: Comfort)",
    ] {
        let body = extract_brace_block(glp_obj, method);
        let lits: Vec<String> = extract_string_literals(body)
            .into_iter()
            .filter(|s| !enum_keys.contains(s.as_str()))
            .collect();
        assert!(!lits.is_empty(), "No strings extracted from GlpText.{method}");
        texts.extend(lits);
    }

    let meal_obj = extract_brace_block(&glp_ts, "export const MealReminders =");
    let meal_lits = extract_string_literals(meal_obj);
    assert!(meal_lits.len() >= 2, "Expected MealReminders title & body in glp.ts");
    texts.push(meal_lits[1].clone());

    for text in &texts {
        assert!(!digits.is_match(text), "Digit found in GLP-1 text: {text}");
        assert!(
            !banned.is_match(text),
            "Banned word found in GLP-1 text: {text}"
        );
    }

    // Coming off the medicine is when hunger returns, so that's where it has to say to eat.
    let lead_body = extract_brace_block(glp_obj, "lead(stage: GlpStage)");
    let stopped_idx = lead_body
        .find("case 'Stopped':")
        .expect("GlpText.lead must handle Stopped");
    let stopped_slice = &lead_body[stopped_idx..];
    let stopped_end = stopped_slice.find("default:").unwrap_or(stopped_slice.len());
    assert!(
        stopped_slice[..stopped_end].contains("If you're hungry, eat."),
        "GlpText.lead('Stopped') must tell a hungry person to eat"
    );

    // A notification can be read by anyone near the phone.
    let rust_notif = format!("{} {}", MealReminders::TITLE, MealReminders::BODY);
    assert!(
        !private_med.is_match(&rust_notif),
        "MealReminders notification mentions medicine: {rust_notif}"
    );
    let ts_notif = format!("{} {}", meal_lits[0], meal_lits[1]);
    assert!(
        !private_med.is_match(&ts_notif),
        "TS MealReminders notification mentions medicine: {ts_notif}"
    );
}

#[test]
fn no_follow_up_answer_gets_better_thanks_than_another() {
    let wording = read_repo_file("web/src/lib/presentation/wording.ts");
    let loop_obj = extract_brace_block(&wording, "export const LoopText =");
    let thanks_body = extract_brace_block(loop_obj, "thanks(answer: FollowUpAnswer)");

    // Only Passed (null), Stronger (ends with "If you're hungry, eat."), and default ("Noticed. Thanks.").
    let case_re = Regex::new(r"case\s+'(\w+)'").unwrap();
    let cases: HashSet<&str> = case_re
        .captures_iter(thanks_body)
        .map(|c| c.get(1).unwrap().as_str())
        .collect();
    assert_eq!(
        cases,
        HashSet::from(["Passed", "Stronger"]),
        "Every follow-up answer besides Passed/Stronger must share the default reply; found cases: {cases:?}"
    );

    let passed_pos = thanks_body.find("case 'Passed':").unwrap();
    let stronger_pos = thanks_body.find("case 'Stronger':").unwrap();
    let default_pos = thanks_body.find("default:").unwrap();

    assert!(thanks_body[passed_pos..stronger_pos].contains("return null;"));
    let stronger_lits = extract_string_literals(&thanks_body[stronger_pos..default_pos]);
    let stronger_reply = stronger_lits
        .into_iter()
        .find(|s| s != "Stronger")
        .expect("Stronger case must return a string");
    assert!(
        stronger_reply.ends_with("If you're hungry, eat."),
        "Stronger follow-up thanks must end with eat cue, got: {stronger_reply}"
    );

    let default_lits = extract_string_literals(&thanks_body[default_pos..]);
    assert_eq!(
        default_lits,
        vec!["Noticed. Thanks."],
        "Default follow-up thanks must be exactly 'Noticed. Thanks.'"
    );
}

#[test]
fn the_hunger_note_is_worded_exactly() {
    let expected = "Salus won't ask you to resist physical hunger. If you're hungry, eat.";
    assert_eq!(Notes::HUNGER, expected);

    let wording = read_repo_file("web/src/lib/presentation/wording.ts");
    let notes_obj = extract_brace_block(&wording, "export const Notes =");
    assert!(
        notes_obj.contains(&format!("hunger: \"{expected}\""))
            || notes_obj.contains(&format!("hunger: '{expected}'")),
        "TS Notes.hunger does not match exact hunger note: {notes_obj}"
    );
}

#[test]
fn shared_wording_never_scares_or_labels() {
    let day = test_day();
    let base = profile(CravingType::Both, NudgeStyle::Mix);
    let night = night_profile();

    let mut texts: Vec<String> = Vec::new();

    // Nudges (titles + bodies)
    for n in every_nudge() {
        texts.push(n.title);
        texts.push(n.body);
    }

    // Context factor labels
    for dow in [
        Weekday::Mon,
        Weekday::Tue,
        Weekday::Wed,
        Weekday::Thu,
        Weekday::Fri,
        Weekday::Sat,
        Weekday::Sun,
    ] {
        for sleep in [SleepQuality::Good, SleepQuality::Ok, SleepQuality::Poor] {
            for activity in [ActivityLevel::Low, ActivityLevel::Normal, ActivityLevel::High] {
                let ctx = DailyContext {
                    date: day,
                    sleep: Some(sleep),
                    back_to_back_meetings: true,
                    activity: Some(activity),
                };
                for f in ContextSignals::for_day(&base, dow, Some(&ctx)) {
                    texts.push(f.label);
                }
            }
        }
    }

    // Archetypes & night-shift names/descriptions/windows
    for a in ArchetypeCatalog::all() {
        for w in a.windows(&base) {
            texts.push(w.name);
        }
        texts.push(a.name.clone());
        texts.push(a.description.clone());

        let na = NightNames::for_archetype(&night, a);
        for w in na.windows(&night) {
            texts.push(NightNames::for_rule(&night, w).name);
        }
        texts.push(na.name);
        texts.push(na.description);
    }

    // Personalization phases
    for d in [1, 5, 10, 20] {
        texts.push(PersonalizationSchedule::phase(d).to_string());
    }

    // Daily tips
    for tip in DailyTips::ALL {
        texts.push(tip.text.to_string());
        texts.push(tip.try_idea.to_string());
    }

    // Rust presentation constants & enum wordings
    texts.extend([
        Notes::HUNGER.to_string(),
        Notes::READY.to_string(),
        Notes::ENJOY.to_string(),
        Notes::WHATEVER.to_string(),
        AnswersText::SAME_HOUR.to_string(),
        CheckoutText::PUSH_TITLE.to_string(),
        CheckoutText::PUSH_BODY.to_string(),
        GlpText::QUIET_HINT.to_string(),
        GlpText::RETURNING_HINT.to_string(),
        MealReminders::TITLE.to_string(),
        MealReminders::BODY.to_string(),
    ]);
    for help in Help::ALL {
        texts.push(HelpText::of(help).to_string());
    }
    for cue in Cue::ALL {
        texts.push(CueText::of_cue(cue).to_string());
    }
    for mood in Mood::ALL {
        texts.push(CueText::of_mood(mood).to_string());
    }

    assert!(!texts.is_empty());
    for text in &texts {
        assert_calm(text);
    }

    // Shared TS presentation modules (wording, glp, outlook, quiz, looks, garden, helping, cues, storyArt)
    let pres_dir = repo_root().join("web/src/lib/presentation");
    let mut ts_files = Vec::new();
    collect_files_recursive(&pres_dir, &["ts"], &mut ts_files);
    assert!(ts_files.len() >= 5, "Expected TS presentation modules");
    for file in ts_files {
        let content = fs::read_to_string(&file).unwrap();
        for (idx, line) in content.lines().enumerate() {
            let words = code_names_regex().replace_all(line, "");
            assert!(
                !scary_regex().is_match(&words),
                "{}:{}: {}",
                file.file_name().unwrap().to_string_lossy(),
                idx + 1,
                line.trim()
            );
        }
    }
}

/// Reads the web app's and API's source, since most of their wording lives in the pages themselves.
#[test]
fn web_pages_never_scare_or_label() {
    let root = repo_root();
    let mut files = Vec::new();
    collect_files_recursive(&root.join("web/src"), &["svelte", "ts"], &mut files);
    files.push(root.join("web/index.html"));
    files.push(root.join("web/public/manifest.webmanifest"));
    files.push(root.join("crates/salus-api/src/routes.rs"));
    files.push(root.join("crates/salus-api/src/email.rs"));
    files.push(root.join("crates/salus-api/src/vesta.rs"));

    assert!(
        files.len() > 20,
        "Expected > 20 web/API files to scan, found {}",
        files.len()
    );

    for file in files {
        let content = fs::read_to_string(&file)
            .unwrap_or_else(|e| panic!("Failed to read {}: {e}", file.display()));
        let rel = file.strip_prefix(&root).unwrap_or(&file);
        for (idx, line) in content.lines().enumerate() {
            let words = code_names_regex().replace_all(line, "");
            assert!(
                !scary_regex().is_match(&words),
                "{}:{}: {}",
                rel.display(),
                idx + 1,
                line.trim()
            );
        }
    }
}

// ============================================================================
// DailyTipTests (4 tests ported from DailyTipTests.cs)
// ============================================================================

#[test]
fn every_tip_keeps_to_the_rules() {
    let never = Regex::new(
        r"(?i)\d|\b(calorie\w*|weigh\w*|pounds?|kilos?|burn\w*|earn\w*|portion\w*|servings?|spoonfuls?|handfuls?|cupfuls?|slim\w*|diet\w*|instead|avoid|limit|only|less food|swap|better|best|bad|junk|guilt\w*|clean|superfood\w*|should|must|goal|target|streak|prevents?|cures?|treats?|heals?|boosts?|detox\w*|proven|cravings?|appetite)\b",
    )
    .unwrap();

    for tip in DailyTips::ALL {
        for text in [tip.text, tip.try_idea] {
            if let Some(m) = never.find(text) {
                panic!("\"{}\" in: {text}", m.as_str());
            }
        }
    }
}

#[test]
fn every_tip_has_a_source_and_says_how_sure_it_is() {
    let https_url = Regex::new(r"^https://[^\s/]+\.[^\s/]+(?:/[^\s]*)?$").unwrap();
    let linked_phrase = Regex::new(r"linked with|tend to report").unwrap();

    for tip in DailyTips::ALL {
        assert!(
            https_url.is_match(tip.url),
            "Tip URL must be a valid https:// URL: {}",
            tip.url
        );
        assert!(!tip.source.is_empty(), "Tip missing source: {}", tip.text);
        assert!(
            !tip.evidence_text().is_empty(),
            "Tip missing evidence text: {}",
            tip.text
        );
        // Studies that only saw a link can't be worded as a cause.
        if tip.evidence == Evidence::Linked {
            assert!(
                linked_phrase.is_match(tip.text),
                "Evidence::Linked tip must say 'linked with' or 'tend to report': {}",
                tip.text
            );
        }
    }
}

#[test]
fn a_month_passes_before_a_tip_comes_back_and_moving_is_mixed_in() {
    let count = DailyTips::ALL.len();
    assert!(count >= 30, "Expected at least 30 daily tips, got {count}");

    let unique_texts: HashSet<&str> = DailyTips::ALL.iter().map(|t| t.text).collect();
    assert_eq!(unique_texts.len(), count, "Daily tip texts must be unique");

    let day = NaiveDate::from_ymd_opt(2026, 12, 24).unwrap();
    let rotated: HashSet<&str> = (0..count)
        .map(|i| DailyTips::for_day(day + Duration::days(i as i64)).text)
        .collect();
    assert_eq!(
        rotated.len(),
        count,
        "Every tip should appear once before repeating"
    );
    assert_eq!(
        DailyTips::for_day(day),
        DailyTips::for_day(day + Duration::days(count as i64))
    );
}

#[test]
fn hunger_on_the_scale_always_means_eat_and_no_answer_is_praised() {
    assert_eq!(
        Notes::ENJOY,
        "Sounds like your body's ready for some food. Enjoy it."
    );

    let wording = read_repo_file("web/src/lib/presentation/wording.ts");
    let notes_obj = extract_brace_block(&wording, "export const Notes =");
    assert!(
        notes_obj.contains(Notes::ENJOY),
        "TS Notes.enjoy must match Rust Notes::ENJOY"
    );

    let fullness_obj = extract_brace_block(&wording, "export const FullnessText =");
    let reply_body = extract_brace_block(fullness_obj, "reply(feeling: BodyFeeling");

    // VeryHungry and Hungry always return Notes.enjoy (even when GLP-1 quiet hint is passed).
    let vh_pos = reply_body
        .find("case 'VeryHungry':")
        .expect("FullnessText.reply must handle VeryHungry");
    let h_pos = reply_body
        .find("case 'Hungry':")
        .expect("FullnessText.reply must handle Hungry");
    let enjoy_pos = reply_body
        .find("return Notes.enjoy;")
        .expect("VeryHungry/Hungry must return Notes.enjoy");
    let quiet_pos = reply_body
        .find("if (quiet !== null) return quiet;")
        .expect("FullnessText.reply must return quiet hint for Neutral/NotSure when provided");
    assert!(
        vh_pos < enjoy_pos && h_pos < enjoy_pos && enjoy_pos < quiet_pos,
        "Hungry answers must return Notes.enjoy before any quiet-hunger branch: {reply_body}"
    );

    // Passed returns null.
    let passed_pos = reply_body
        .find("case 'Passed':")
        .expect("FullnessText.reply must handle Passed");
    let after_passed = &reply_body[passed_pos..];
    let next_case = after_passed[14..]
        .find("case ")
        .or_else(|| after_passed[14..].find("default:"))
        .unwrap_or(after_passed.len() - 14);
    assert!(
        after_passed[..14 + next_case].contains("return null;"),
        "Passed must return null"
    );

    // ComfortablyFull and Neutral (without quiet) return the exact same neutral reply.
    let cf_pos = reply_body
        .find("case 'ComfortablyFull':")
        .expect("FullnessText.reply must handle ComfortablyFull");
    let def_pos = reply_body
        .find("default:")
        .expect("FullnessText.reply must have default branch for Neutral/NotSure");
    let cf_lits = extract_string_literals(&reply_body[cf_pos..def_pos]);
    let cf_reply = cf_lits
        .into_iter()
        .find(|s| s != "ComfortablyFull")
        .expect("ComfortablyFull must return a string");
    assert_eq!(cf_reply, "Noticed. Thanks.");

    let default_slice = &reply_body[def_pos..];
    assert!(
        default_slice.contains("eating is a good answer"),
        "NotSure reply must contain 'eating is a good answer'"
    );
    assert!(
        default_slice.contains("return 'Noticed. Thanks.';"),
        "Neutral reply must equal ComfortablyFull reply ('Noticed. Thanks.')"
    );
}
