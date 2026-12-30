/**
 * Exact TypeScript mirror of `crates/salus-core/src/contracts.rs` and domain enums.
 * All JSON property names are camelCase; all enum string values are PascalCase.
 */

// ---------- Enums ----------

export type WorkSchedule = 'Office' | 'Early' | 'Evening' | 'Remote' | 'Rotating' | 'Night';
export type MealTime = 'Breakfast' | 'Lunch' | 'Dinner' | 'Late';
export type GrazeDriver = 'Boredom' | 'Stress' | 'Fatigue' | 'None';
export type SkippedMeal = 'Breakfast' | 'Lunch' | 'None';
export type CravingType = 'Sweet' | 'Salty' | 'Both';
export type NudgeStyle = 'Snack' | 'Distract' | 'Mix';
export type SleepQuality = 'Good' | 'Ok' | 'Poor';
export type ActivityLevel = 'Low' | 'Normal' | 'High';
export type Trigger = 'Slump' | 'Stress' | 'Tv' | 'Sleep' | 'Bored' | 'Gap' | 'Social' | 'Late';

export type PhysicalHunger = 'Yes' | 'No' | 'NotSure';
export type LoopChoice = 'Ate' | 'Waited' | 'Skipped';
export type FollowUpAnswer = 'Better' | 'Same' | 'NotAsGood' | 'NotSure' | 'Stronger' | 'Weaker' | 'Passed';
export type BodyFeeling =
  | 'VeryHungry'
  | 'Hungry'
  | 'Neutral'
  | 'ComfortablyFull'
  | 'TooFull'
  | 'NotSure'
  | 'Passed';
export type MealMoment = 'Before' | 'After' | 'Anytime' | 'EndOfDay';
export type Mood = 'Calm' | 'Stressed' | 'Low' | 'Lonely' | 'Bored' | 'Irritable' | 'Restless';
export type Cue =
  | 'SeeingFood'
  | 'Tv'
  | 'Social'
  | 'ClockTime'
  | 'Growling'
  | 'LowEnergy'
  | 'LongGap'
  | 'PoorSleep'
  | 'UpLate';

export type DayPart = 'Morning' | 'Afternoon' | 'Evening' | 'LateEvening' | 'Night';
export type GlpStage = 'Starting' | 'DoseChange' | 'Steady' | 'Pausing' | 'Stopped' | 'Restarting';
export type Comfort = 'Fine' | 'Nauseous' | 'TooFull' | 'HardToEat' | 'Passed';
export type Help =
  | 'WhatIWanted'
  | 'NoRush'
  | 'Company'
  | 'InTime'
  | 'Time'
  | 'Moving'
  | 'Talking'
  | 'Hobby'
  | 'Rest'
  | 'Eating';
export type SalusLook = 'Garden' | 'Ocean';
export type VestaTime = 'Morning' | 'Afternoon' | 'Dinner' | 'AfterDinner';
export type StoryScene = 'Opening' | 'When' | 'Tried' | 'Around' | 'Rhythm' | 'Sleep' | 'Working' | 'Focus';

export type RiskLevel = 'Calm' | 'Watch' | 'Danger';
export type DayLight = 'Dawn' | 'Day' | 'Dusk' | 'Night';
export type PlantKind = 'Leafy' | 'Flower' | 'Grass';
export type StoryPaint = 'FarHill' | 'Hill' | 'Soil' | 'Sun' | 'Contour' | 'Meadow';

export const ALL_TRIGGERS: readonly Trigger[] = [
  'Slump',
  'Stress',
  'Tv',
  'Sleep',
  'Bored',
  'Gap',
  'Social',
  'Late',
];

export const ALL_MOODS: readonly Mood[] = [
  'Calm',
  'Stressed',
  'Low',
  'Lonely',
  'Bored',
  'Irritable',
  'Restless',
];

export const ALL_GLP_STAGES: readonly GlpStage[] = [
  'Starting',
  'DoseChange',
  'Steady',
  'Pausing',
  'Stopped',
  'Restarting',
];

export const ALL_COMFORTS: readonly Comfort[] = ['Fine', 'Nauseous', 'TooFull', 'HardToEat'];

export const ALL_LOOKS: readonly SalusLook[] = ['Garden', 'Ocean'];

// ---------- Requests ----------

export interface OnboardingRequest {
  wakeHour: number;
  bedHour: number;
  schedule: WorkSchedule;
  largestMeal: MealTime;
  graze: GrazeDriver;
  skip: SkippedMeal;
  triggers?: Trigger[] | null;
  cravingType: CravingType;
  nudgeStyle: NudgeStyle;
  timeZoneId?: string | null;
}

export interface TimeZoneRequest {
  timeZoneId: string;
}

export interface GoTosRequest {
  foods?: string[] | null;
  activities?: string[] | null;
}

export interface NotificationsRequest {
  headsUps?: boolean | null;
  checkout?: boolean | null;
  paused?: boolean | null;
}

export interface CheckInRequest {
  level: number;
  context?: Trigger[] | null;
  at?: string | null;
  cues?: Cue[] | null;
  mood?: Mood | null;
}

export interface ContextRequest {
  sleep?: SleepQuality | null;
  backToBackMeetings?: boolean | null;
  activity?: ActivityLevel | null;
}

export interface KeepAnswersRequest {
  keep: boolean;
}

export interface HungerRequest {
  answer: PhysicalHunger;
}

export interface LoopRequest {
  choice: LoopChoice;
  level?: number | null;
}

export interface FollowUpRequest {
  answer: FollowUpAnswer;
}

export interface HelpedRequest {
  help?: Help | null;
  own?: string | null;
}

export interface FullnessRequest {
  moment: MealMoment;
  feeling: BodyFeeling;
}

export interface CheckoutRequest {
  date: string; // YYYY-MM-DD
  parts?: DayPart[] | null;
  passed?: boolean;
}

export interface GlpStageRequest {
  stage: GlpStage;
}

export interface MealHoursRequest {
  hours?: number[] | null;
}

export interface ComfortRequest {
  answer: Comfort;
}

export interface LookRequest {
  look: SalusLook;
}

export interface TryRequest {
  try: boolean;
}

export interface VestaTypedRequest {
  time: VestaTime;
  text?: string | null;
}

export interface AuthRequest {
  email: string;
  password: string;
}

export interface ForgotPasswordRequest {
  email?: string | null;
}

export interface ResetPasswordRequest {
  email?: string | null;
  code?: string | null;
  newPassword?: string | null;
}

export interface DeleteAccountRequest {
  password?: string | null;
}

export interface ChangePasswordRequest {
  currentPassword?: string | null;
  newPassword?: string | null;
}

export interface ContactRequest {
  email?: string | null;
  message?: string | null;
  website?: string | null;
}

export interface PushKeys {
  p256dh: string;
  auth: string;
}

export interface PushSubscriptionRequest {
  endpoint: string;
  keys: PushKeys;
}

export interface PushUnsubscribeRequest {
  endpoint: string;
}

// ---------- Responses ----------

export interface NotificationChoices {
  headsUps: boolean;
  checkout: boolean;
  pausedUntil?: string | null;
}

export interface HelpingDto {
  cravings: string[];
  eating: string[];
}

export interface FollowUpDto {
  loopId: string;
  choice: LoopChoice;
  own?: string[] | null;
}

export interface VestaDto {
  time: VestaTime;
  hello: string;
}

export interface VestaReply {
  text: string;
  next: string;
}

export const VESTA_REPLY_LONGEST = 80;

export interface VestaSaid {
  line: string;
  replies: VestaReply[];
  help?: boolean;
}

export interface VestaChatDto {
  time: VestaTime;
  start: string;
  steps: Record<string, VestaSaid>;
}

export interface CheckoutDto {
  date: string; // YYYY-MM-DD
  parts: DayPart[];
}

export interface StoryCloud {
  text: string;
  size: number;
}

export interface StorySlide {
  scene: StoryScene;
  title: string;
  lines: string[];
  hills?: number[] | null;
  clouds?: StoryCloud[] | null;
}

export interface StoryDto {
  from: string; // YYYY-MM-DD
  to: string; // YYYY-MM-DD
  slides: StorySlide[];
  offer?: boolean;
  trying?: string | null;
}

export interface GlpDto {
  stage: GlpStage;
  mealHours: number[];
  askComfort: boolean;
  askChange: boolean;
  quietHunger: boolean;
  relearning: boolean;
  worthACall: boolean;
}

export interface AsksDto {
  keepAnswers: boolean | null;
  followUp: FollowUpDto | null;
  again?: boolean;
  glp?: GlpDto | null;
  checkout?: CheckoutDto | null;
  evenings?: string[] | null;
  notifications?: NotificationChoices | null;
  helping?: HelpingDto | null;
  vesta?: VestaDto | null;
  look?: SalusLook | null;
}

export interface ArchetypeDto {
  id: string;
  name: string;
  description: string;
  strength: number;
}

export interface RuleDto {
  id: string;
  name: string;
  startsAt: string;
  trust: number;
  phasedOut: boolean;
}

export interface FactorDto {
  label: string;
  multiplier: number;
}

export interface HourDto {
  hour: number;
  risk: number;
  baseline: number;
  personalWeight: number;
  context: Trigger;
  ownLevel: number;
  ownCount: number;
}

export interface ZoneDto {
  startHour: number;
  endHour: number;
  label: string;
  context: Trigger;
  peak: number;
}

export interface NudgeDto {
  sendAt: string; // ISO DateTimeOffset
  title: string;
  body: string;
  tips: string[];
  zone: ZoneDto;
}

export interface ForecastDto {
  date: string; // YYYY-MM-DD
  day: number;
  phase: string;
  ceiling: number;
  personalShare: number;
  archetypes: ArchetypeDto[];
  contextFactors: FactorDto[];
  rules: RuleDto[];
  zones: ZoneDto[];
  hours: HourDto[];
  nextNudge: NudgeDto | null;
  sleep?: SleepQuality | null;
  timeZoneId?: string | null;
}

export interface AboutMeDto {
  answers: OnboardingRequest;
  foods: string[];
  activities: string[];
}

export interface OnboardingResponse {
  userId: string;
  forecast: ForecastDto;
}

export interface MeResponse {
  email: string;
  hasProfile: boolean;
}

export interface PushPublicKeyResponse {
  publicKey: string;
}

export interface PushTestResponse {
  sent: number;
}

export interface DailyTipDto {
  text: string;
  tryIdea: string;
  evidenceText: string;
  source: string;
  url: string;
  checked: string;
}
