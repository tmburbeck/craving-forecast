using System.Text.Json.Serialization;
// Shared by the API and the mobile app.
using CravingForecast.Core;

namespace CravingForecast.Core.Contracts;

// ---------- Requests ----------

public sealed record OnboardingRequest(
    int WakeHour,
    int BedHour,
    WorkSchedule Schedule,
    MealTime LargestMeal,
    GrazeDriver Graze,
    SkippedMeal Skip,
    List<Trigger>? Triggers,
    CravingType CravingType,
    NudgeStyle NudgeStyle,
    string? TimeZoneId);

public sealed record TimeZoneRequest(string TimeZoneId);

/// <summary>Someone's own ideas, each list replacing the one before it.</summary>
public sealed record GoTosRequest(List<string>? Foods, List<string>? Activities);

/// <summary>A field left null keeps its current value.</summary>
public sealed record NotificationsRequest(bool? HeadsUps = null, bool? Checkout = null, bool? Paused = null);

public sealed record CheckInRequest(int Level, List<Trigger>? Context, DateTimeOffset? At, List<Cue>? Cues = null, Mood? Mood = null);

/// <summary>Any field left null keeps its current value, so the app can send sleep and calendar separately.</summary>
public sealed record ContextRequest(SleepQuality? Sleep, bool? BackToBackMeetings, ActivityLevel? Activity);

// Answers someone has to agree to first (see AnswerConsent)
public sealed record KeepAnswersRequest(bool Keep);
public sealed record HungerRequest(PhysicalHunger Answer);
public sealed record LoopRequest(LoopChoice Choice, int? Level);
public sealed record FollowUpRequest(FollowUpAnswer Answer);

/// <summary>What helped: one of Salus's answers, or one of the person's own go-tos as they typed it.</summary>
public sealed record HelpedRequest(Help? Help = null, string? Own = null);

/// <summary>What someone said helped when a craving came, and what made eating feel good.</summary>
public sealed record HelpingDto(IReadOnlyList<string> Cravings, IReadOnlyList<string> Eating);
public sealed record FullnessRequest(MealMoment Moment, BodyFeeling Feeling);

/// <summary>The evening checkout. Parts: when cravings showed up, or none for hardly any. Passed: skipped, so it teaches nothing.</summary>
public sealed record CheckoutRequest(DateOnly Date, List<DayPart>? Parts, bool Passed = false);

// The optional GLP-1 mode (see GlpMode). Sending a stage turns it on.
public sealed record GlpStageRequest(GlpStage Stage);
public sealed record MealHoursRequest(List<int> Hours);
public sealed record ComfortRequest(Comfort Answer);

// ---------- Responses ----------

/// <param name="Own">The person's own activities, to offer if they're asked what helped.</param>
public sealed record FollowUpDto(Guid LoopId, LoopChoice Choice, IReadOnlyList<string>? Own = null);

/// <summary>
/// What Salus may keep (null: needs asking) and the small question to ask now, if there is one.
/// Again: they said yes to a shorter list before. Glp: null unless they turned that mode on.
/// Checkout: the evening look back, which needs no permission.
/// Notifications: which ones they want, on every device.
/// Helping: what they said has helped, or null when there's nothing to show.
/// Evenings: when to remind someone of the checkout over the next days, for a phone that schedules its own notifications.
/// Vesta: her opening line, only for someone with Premium.
/// Look: the look they picked, or null for someone without Premium, who has the garden.
/// </summary>
public sealed record AsksDto(bool? KeepAnswers, FollowUpDto? FollowUp, bool Again = false, GlpDto? Glp = null, CheckoutDto? Checkout = null, IReadOnlyList<DateTimeOffset>? Evenings = null, NotificationChoices? Notifications = null, HelpingDto? Helping = null, VestaDto? Vesta = null, SalusLook? Look = null);

// ---------- Vesta, the companion for people with Premium ----------
public enum VestaTime { Morning, Afternoon, Dinner, AfterDinner }

public sealed record VestaDto(VestaTime Time, string Hello);

/// <summary>A whole chat. Taps stay on the device: each reply names the step it leads to.</summary>
public sealed record VestaChatDto(VestaTime Time, string Start, IReadOnlyDictionary<string, VestaSaid> Steps)
{
    [JsonIgnore]
    public string Hello => Steps[Start].Line;
}

/// <param name="Replies">Empty when the chat ends here.</param>
/// <param name="Help">Something typed deserves more than a chat, so the way to people who can help stands out.</param>
public sealed record VestaSaid(string Line, IReadOnlyList<VestaReply> Replies, bool Help = false);

/// <param name="Next">The step it leads to, or empty when it opens a box to type a food in.</param>
public sealed record VestaReply(string Text, string Next)
{
    /// <summary>The longest thing the box takes.</summary>
    public const int Longest = 80;
}

public sealed record VestaTypedRequest(VestaTime Time, string? Text);

/// <summary>The day to look back on, and the parts of it to choose from.</summary>
public sealed record CheckoutDto(DateOnly Date, IReadOnlyList<DayPart> Parts);

/// <summary>The weekly look back (see <see cref="WeeklyStory"/>). No slides: that week holds too little to say.</summary>
/// <param name="Offer">Whether the last slide's idea can be taken on as this week's experiment.</param>
/// <param name="Trying">The title of the experiment this week is for, once someone has taken it on.</param>
public sealed record StoryDto(DateOnly From, DateOnly To, IReadOnlyList<StorySlide> Slides, bool Offer = false, string? Trying = null);

public sealed record TryRequest(bool Try);

public enum StoryScene { Opening, When, Tried, Around, Rhythm, Sleep, Working, Focus }

/// <param name="Hills">For When: how high the hills stand in the morning, afternoon, evening and late, each from 0 to 1. For Tried: the week before, then last week.</param>
/// <param name="Clouds">For Around: what was there.</param>
public sealed record StorySlide(StoryScene Scene, string Title, IReadOnlyList<string> Lines, IReadOnlyList<double>? Hills = null, IReadOnlyList<StoryCloud>? Clouds = null);

/// <param name="Size">1 to 3, the biggest for what was there most.</param>
public sealed record StoryCloud(string Text, int Size);

/// <summary>The GLP-1 mode as the screens need it. QuietHunger, Relearning and WorthACall are explained on <see cref="GlpMode"/>.</summary>
public sealed record GlpDto(GlpStage Stage, IReadOnlyList<int> MealHours, bool AskComfort, bool AskChange, bool QuietHunger, bool Relearning, bool WorthACall);

public sealed record ArchetypeDto(string Id, string Name, string Description, double Strength);
public sealed record RuleDto(string Id, string Name, string StartsAt, double Trust, bool PhasedOut);
public sealed record FactorDto(string Label, double Multiplier);
/// <param name="OwnLevel">The average of the person's own check-ins around this hour, 0 to 1.</param>
/// <param name="OwnCount">How many check-ins that average rests on. One an hour away counts half, and a "Was this accurate?" answer counts more.</param>
public sealed record HourDto(int Hour, double Risk, double Baseline, double PersonalWeight, Trigger Context, double OwnLevel = 0, double OwnCount = 0);
public sealed record ZoneDto(int StartHour, int EndHour, string Label, Trigger Context, double Peak);
public sealed record NudgeDto(DateTimeOffset SendAt, string Title, string Body, IReadOnlyList<string> Tips, ZoneDto Zone);

public sealed record ForecastDto(
    DateOnly Date,
    int Day,
    string Phase,
    double Ceiling,
    double PersonalShare,
    IReadOnlyList<ArchetypeDto> Archetypes,
    IReadOnlyList<FactorDto> ContextFactors,
    IReadOnlyList<RuleDto> Rules,
    IReadOnlyList<ZoneDto> Zones,
    IReadOnlyList<HourDto> Hours,
    NudgeDto? NextNudge,
    SleepQuality? Sleep = null,
    string? TimeZoneId = null);

/// <summary>What someone told Salus about themselves, for the screens where they change it.</summary>
public sealed record AboutMeDto(OnboardingRequest Answers, IReadOnlyList<string> Foods, IReadOnlyList<string> Activities);

public sealed record OnboardingResponse(Guid UserId, ForecastDto Forecast);

/// <summary>Who is signed in, and whether they've done the onboarding quiz yet.</summary>
public sealed record MeResponse(string Email, bool HasProfile);

// ---------- Accounts (ASP.NET Core Identity endpoints under /api/auth) ----------

public sealed record AuthRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record TokenResponse(string TokenType, string AccessToken, long ExpiresIn, string RefreshToken);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Code, string NewPassword);

/// <summary>Deleting an account asks for the password again, so a borrowed, signed-in phone can't do it.</summary>
public sealed record DeleteAccountRequest(string Password);

// ---------- Contact ----------

/// <summary>A message from the contact form. <c>Website</c> is a hidden field only bots fill in.</summary>
public sealed record ContactRequest(string Email, string Message, string? Website = null);

// ---------- Web notifications ----------

public sealed record PushKeys(string P256dh, string Auth);
public sealed record PushSubscriptionRequest(string Endpoint, PushKeys Keys);
public sealed record PushUnsubscribeRequest(string Endpoint);
public sealed record PushPublicKeyResponse(string PublicKey);
public sealed record PushTestResponse(int Sent);
