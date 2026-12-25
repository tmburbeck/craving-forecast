using System.Text.Json.Serialization;

namespace CravingForecast.Core;

public enum WorkSchedule { Office, Early, Evening, Remote, Rotating, Night }
public enum MealTime { Breakfast, Lunch, Dinner, Late }
public enum GrazeDriver { Boredom, Stress, Fatigue, None }
public enum SkippedMeal { Breakfast, Lunch, None }
public enum CravingType { Sweet, Salty, Both }
public enum NudgeStyle { Snack, Distract, Mix }
public enum SleepQuality { Good, Ok, Poor }
public enum ActivityLevel { Low, Normal, High }
public enum CheckInSource { User, Feedback }
public enum FeedbackVerdict { Accurate, Missed }

/// <summary>The situation around a craving. Used for quiz triggers, check-in context and nudge matching.</summary>
public enum Trigger { Slump, Stress, Tv, Sleep, Bored, Gap, Social, Late }

/// <summary>Answers from the ~60 second onboarding quiz.</summary>
public sealed record OnboardingProfile(
    int WakeHour,
    int BedHour,
    WorkSchedule Schedule,
    MealTime LargestMeal,
    GrazeDriver Graze,
    SkippedMeal Skip,
    IReadOnlyList<Trigger> Triggers,
    CravingType CravingType,
    NudgeStyle NudgeStyle,
    DateOnly StartDate,
    string TimeZoneId = "America/Chicago",
    GoTos? GoTos = null)
{
    /// <summary>Bedtime on a 24+ scale so windows before a midnight bedtime don't wrap oddly (midnight = 24, 8 AM after a night shift = 32).</summary>
    [JsonIgnore]
    public int BedHourExtended => BedHour <= WakeHour ? BedHour + 24 : BedHour;

    /// <summary>Up through the night: their day starts at noon or later, so it runs on past midnight.</summary>
    [JsonIgnore]
    public bool UpAtNight => WakeHour >= 12;

    [JsonIgnore]
    public int WorkEndHour => Schedule switch
    {
        WorkSchedule.Early => 15,
        WorkSchedule.Evening => 23,
        WorkSchedule.Night => 7,
        _ => 17
    };

    public bool Has(Trigger t) => Triggers.Contains(t);

    public bool IsAwake(int hour) => BedHour > WakeHour
        ? hour >= WakeHour && hour < BedHour
        : hour >= WakeHour || hour < BedHour;

    [JsonIgnore]
    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
}

/// <summary>Someone's own foods and activities, in their words, for Salus to suggest before its own ideas.</summary>
public sealed record GoTos(IReadOnlyList<string> Foods, IReadOnlyList<string> Activities)
{
    public const int Most = 10, Longest = 40;

    /// <summary>What to keep of a list someone typed: tidy spaces, no blanks and nothing twice.</summary>
    public static IReadOnlyList<string> Tidy(IEnumerable<string?> typed) =>
        [.. typed.Select(t => string.Join(' ', (t ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' '))
            .Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
}

/// <summary>
/// A 1–10 craving rating. Feedback answers become weighted check-ins too. Cues and Mood are recorded only: the forecast reads Context.
/// LocalHour is the hour it was where it happened, kept once someone's time zone has changed (see <see cref="Moved.Freeze"/>).
/// </summary>
public sealed record CheckIn(
    DateTimeOffset At,
    int Level,
    IReadOnlyList<Trigger> Context,
    double Weight = 1,
    CheckInSource Source = CheckInSource.User,
    IReadOnlyList<Cue>? Cues = null,
    Mood? Mood = null,
    int? LocalHour = null)
{
    public int HourIn(TimeZoneInfo tz) => LocalHour ?? TimeZoneInfo.ConvertTime(At, tz).Hour;

    /// <summary>The date and hour it was where it happened. With a kept hour, the date follows from how far that is from UTC.</summary>
    public DateTime LocalIn(TimeZoneInfo tz)
    {
        if (LocalHour is not { } hour) return TimeZoneInfo.ConvertTime(At, tz).DateTime;
        var utc = At.UtcDateTime;
        var ahead = (hour - utc.Hour + 24) % 24;
        return utc.AddHours(ahead < 14 ? ahead : ahead - 24); // 13 ahead is New Zealand's summer, and 14 is Hawaii's 10 behind
    }
}

/// <summary>Whether an account should follow a device into another time zone.</summary>
public static class TimeZones
{
    /// <returns>The zone to move the account to, or null to leave it.</returns>
    public static string? MoveTo(string? account, TimeZoneInfo device) =>
        account is null || account == device.Id
        || device.Id is "UTC" or "Etc/UTC" or "GMT" or "Local" // what a browser that hides its place, or can't tell, says
        || TimeZoneInfo.TryFindSystemTimeZoneById(account, out var saved) && saved.HasSameRules(device) ? null : device.Id;

    /// <summary>Two names can share a clock. Only a different time is worth telling someone about.</summary>
    public static bool ClockDiffers(string account, TimeZoneInfo device, DateTimeOffset now) =>
        !TimeZoneInfo.TryFindSystemTimeZoneById(account, out var saved) || saved.GetUtcOffset(now) != device.GetUtcOffset(now);
}

/// <summary>What stays true about someone's history when their time zone or their hours change.</summary>
public static class Moved
{
    /// <summary>An afternoon craving at home stays an afternoon craving in a new time zone.</summary>
    public static List<CheckIn> Freeze(IEnumerable<CheckIn> checkIns, TimeZoneInfo from) =>
        [.. checkIns.Select(c => c with { LocalHour = c.HourIn(from) })];

    /// <summary>
    /// After new sleep hours, check-ins from before them don't count for hours someone is now usually asleep,
    /// so an old afternoon pattern doesn't follow them into a night shift.
    /// </summary>
    public static IReadOnlyList<CheckIn> Fitting(IReadOnlyList<CheckIn> checkIns, OnboardingProfile p, DateTimeOffset? hoursChangedAt) =>
        hoursChangedAt is not { } changed ? checkIns : [.. checkIns.Where(c => c.At >= changed || p.IsAwake(c.HourIn(p.TimeZone)))];

    /// <summary>The rules whose hours are different under the new answers. What someone said about the old hours isn't about the new ones.</summary>
    public static IReadOnlySet<string> Rules(OnboardingProfile before, OnboardingProfile after)
    {
        static Dictionary<string, int[]> Hours(OnboardingProfile p) => ArchetypeCatalog.All.SelectMany(a => a.Windows(p)).ToDictionary(w => w.Id, w => w.Hours);
        var now = Hours(after);
        return Hours(before).Where(w => !now[w.Key].SequenceEqual(w.Value)).Select(w => w.Key).ToHashSet();
    }
}

/// <summary>Passive daily signals: a sleep tap or HealthKit/Health Connect sync, calendar load, activity.</summary>
public sealed record DailyContext(
    DateOnly Date,
    SleepQuality? Sleep = null,
    bool BackToBackMeetings = false,
    ActivityLevel? Activity = null);

/// <summary>Counts of "Was this accurate?" answers for one baseline rule.</summary>
public sealed record RuleStats(int Accurate = 0, int Missed = 0);
