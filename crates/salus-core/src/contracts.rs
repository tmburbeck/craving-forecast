//! HTTP API request/response contracts (exact camelCase JSON parity with C# `Contracts.cs`).

use std::collections::BTreeMap;
use chrono::{DateTime, FixedOffset, NaiveDate};
use serde::{Deserialize, Serialize};
use uuid::Uuid;

use crate::checkout::DayPart;
use crate::glp1::{Comfort, GlpStage};
use crate::helping::Help;
use crate::looks::SalusLook;
use crate::loop_state::{BodyFeeling, Cue, FollowUpAnswer, LoopChoice, MealMoment, Mood, PhysicalHunger};
use crate::models::{
    ActivityLevel, CravingType, GrazeDriver, MealTime, NudgeStyle, SkippedMeal, SleepQuality,
    Trigger, WorkSchedule,
};
use crate::nudges::NotificationChoices;

// ---------- Requests ----------

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct OnboardingRequest {
    pub wake_hour: i32,
    pub bed_hour: i32,
    pub schedule: WorkSchedule,
    pub largest_meal: MealTime,
    pub graze: GrazeDriver,
    pub skip: SkippedMeal,
    #[serde(default)]
    pub triggers: Option<Vec<Trigger>>,
    pub craving_type: CravingType,
    pub nudge_style: NudgeStyle,
    #[serde(default)]
    pub time_zone_id: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct TimeZoneRequest {
    pub time_zone_id: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GoTosRequest {
    #[serde(default)]
    pub foods: Option<Vec<String>>,
    #[serde(default)]
    pub activities: Option<Vec<String>>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct NotificationsRequest {
    #[serde(default)]
    pub heads_ups: Option<bool>,
    #[serde(default)]
    pub checkout: Option<bool>,
    #[serde(default)]
    pub paused: Option<bool>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CheckInRequest {
    pub level: i32,
    #[serde(default)]
    pub context: Option<Vec<Trigger>>,
    #[serde(default)]
    pub at: Option<DateTime<FixedOffset>>,
    #[serde(default)]
    pub cues: Option<Vec<Cue>>,
    #[serde(default)]
    pub mood: Option<Mood>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ContextRequest {
    #[serde(default)]
    pub sleep: Option<SleepQuality>,
    #[serde(default)]
    pub back_to_back_meetings: Option<bool>,
    #[serde(default)]
    pub activity: Option<ActivityLevel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct KeepAnswersRequest {
    pub keep: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct HungerRequest {
    pub answer: PhysicalHunger,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct LoopRequest {
    pub choice: LoopChoice,
    #[serde(default)]
    pub level: Option<i32>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FollowUpRequest {
    pub answer: FollowUpAnswer,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct HelpedRequest {
    #[serde(default)]
    pub help: Option<Help>,
    #[serde(default)]
    pub own: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FullnessRequest {
    pub moment: MealMoment,
    pub feeling: BodyFeeling,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CheckoutRequest {
    pub date: NaiveDate,
    #[serde(default)]
    pub parts: Option<Vec<DayPart>>,
    #[serde(default)]
    pub passed: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GlpStageRequest {
    pub stage: GlpStage,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct MealHoursRequest {
    #[serde(default)]
    pub hours: Option<Vec<i32>>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ComfortRequest {
    pub answer: Comfort,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct LookRequest {
    pub look: SalusLook,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct TryRequest {
    #[serde(rename = "try")]
    pub should_try: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VestaTypedRequest {
    pub time: VestaTime,
    #[serde(default)]
    pub text: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AuthRequest {
    pub email: String,
    pub password: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RefreshRequest {
    pub refresh_token: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ForgotPasswordRequest {
    #[serde(default)]
    pub email: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ResetPasswordRequest {
    #[serde(default)]
    pub email: Option<String>,
    #[serde(default)]
    pub code: Option<String>,
    #[serde(default)]
    pub new_password: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DeleteAccountRequest {
    #[serde(default)]
    pub password: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ChangePasswordRequest {
    #[serde(default)]
    pub current_password: Option<String>,
    #[serde(default)]
    pub new_password: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ContactRequest {
    #[serde(default)]
    pub email: Option<String>,
    #[serde(default)]
    pub message: Option<String>,
    #[serde(default)]
    pub website: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PushKeys {
    pub p256dh: String,
    pub auth: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PushSubscriptionRequest {
    pub endpoint: String,
    pub keys: PushKeys,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PushUnsubscribeRequest {
    pub endpoint: String,
}

// ---------- Responses ----------

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct HelpingDto {
    pub cravings: Vec<String>,
    pub eating: Vec<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FollowUpDto {
    pub loop_id: Uuid,
    pub choice: LoopChoice,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub own: Option<Vec<String>>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize)]
pub enum VestaTime {
    Morning,
    Afternoon,
    Dinner,
    AfterDinner,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VestaDto {
    pub time: VestaTime,
    pub hello: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VestaReply {
    pub text: String,
    pub next: String,
}

impl VestaReply {
    pub const LONGEST: usize = 80;
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VestaSaid {
    pub line: String,
    pub replies: Vec<VestaReply>,
    #[serde(default)]
    pub help: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VestaChatDto {
    pub time: VestaTime,
    pub start: String,
    pub steps: BTreeMap<String, VestaSaid>,
}

impl VestaChatDto {
    pub fn hello(&self) -> Option<&str> {
        self.steps.get(&self.start).map(|s| s.line.as_str())
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct CheckoutDto {
    pub date: NaiveDate,
    pub parts: Vec<DayPart>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum StoryScene {
    Opening,
    When,
    Tried,
    Around,
    Rhythm,
    Sleep,
    Working,
    Focus,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct StoryCloud {
    pub text: String,
    pub size: i32,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct StorySlide {
    pub scene: StoryScene,
    pub title: String,
    pub lines: Vec<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub hills: Option<Vec<f64>>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub clouds: Option<Vec<StoryCloud>>,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct StoryDto {
    pub from: NaiveDate,
    pub to: NaiveDate,
    pub slides: Vec<StorySlide>,
    #[serde(default)]
    pub offer: bool,
    #[serde(default)]
    pub trying: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct GlpDto {
    pub stage: GlpStage,
    pub meal_hours: Vec<i32>,
    pub ask_comfort: bool,
    pub ask_change: bool,
    pub quiet_hunger: bool,
    pub relearning: bool,
    pub worth_a_call: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AsksDto {
    pub keep_answers: Option<bool>,
    pub follow_up: Option<FollowUpDto>,
    #[serde(default)]
    pub again: bool,
    #[serde(default)]
    pub glp: Option<GlpDto>,
    #[serde(default)]
    pub checkout: Option<CheckoutDto>,
    #[serde(default)]
    pub evenings: Option<Vec<DateTime<FixedOffset>>>,
    #[serde(default)]
    pub notifications: Option<NotificationChoices>,
    #[serde(default)]
    pub helping: Option<HelpingDto>,
    #[serde(default)]
    pub vesta: Option<VestaDto>,
    #[serde(default)]
    pub look: Option<SalusLook>,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ArchetypeDto {
    pub id: String,
    pub name: String,
    pub description: String,
    pub strength: f64,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RuleDto {
    pub id: String,
    pub name: String,
    pub starts_at: String,
    pub trust: f64,
    pub phased_out: bool,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FactorDto {
    pub label: String,
    pub multiplier: f64,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct HourDto {
    pub hour: i32,
    pub risk: f64,
    pub baseline: f64,
    pub personal_weight: f64,
    pub context: Trigger,
    #[serde(default)]
    pub own_level: f64,
    #[serde(default)]
    pub own_count: f64,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ZoneDto {
    pub start_hour: i32,
    pub end_hour: i32,
    pub label: String,
    pub context: Trigger,
    pub peak: f64,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct NudgeDto {
    pub send_at: DateTime<FixedOffset>,
    pub title: String,
    pub body: String,
    pub tips: Vec<String>,
    pub zone: ZoneDto,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ForecastDto {
    pub date: NaiveDate,
    pub day: i32,
    pub phase: String,
    pub ceiling: f64,
    pub personal_share: f64,
    pub archetypes: Vec<ArchetypeDto>,
    pub context_factors: Vec<FactorDto>,
    pub rules: Vec<RuleDto>,
    pub zones: Vec<ZoneDto>,
    pub hours: Vec<HourDto>,
    pub next_nudge: Option<NudgeDto>,
    #[serde(default)]
    pub sleep: Option<SleepQuality>,
    #[serde(default)]
    pub time_zone_id: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AboutMeDto {
    pub answers: OnboardingRequest,
    pub foods: Vec<String>,
    pub activities: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct OnboardingResponse {
    pub user_id: Uuid,
    pub forecast: ForecastDto,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct MeResponse {
    pub email: String,
    pub has_profile: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct TokenResponse {
    pub token_type: String,
    pub access_token: String,
    pub expires_in: i64,
    pub refresh_token: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PushPublicKeyResponse {
    pub public_key: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PushTestResponse {
    pub sent: usize,
}
