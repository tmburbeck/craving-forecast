namespace CravingForecast.Core;

public enum PhysicalHunger { Yes, No, NotSure }

/// <summary>What someone chose after the wave. Every choice, eating included, completes the loop.</summary>
public enum LoopChoice { Ate, Waited, Skipped }

/// <summary>
/// The one-tap follow-up. After eating: Better, Same, NotAsGood or NotSure than expected.
/// Otherwise, how the craving is now: Stronger, Same or Weaker. Passed means the question was skipped.
/// </summary>
public enum FollowUpAnswer { Better, Same, NotAsGood, NotSure, Stronger, Weaker, Passed }

public sealed record HungerAnswer(DateTimeOffset At, PhysicalHunger Answer);

/// <summary>One craving someone rode the wave with. Level is the pull at the start, if they gave one.</summary>
public sealed record CravingLoop(Guid Id, DateTimeOffset At, LoopChoice Choice, int? Level = null, FollowUpAnswer? After = null, DateTimeOffset? AfterAt = null);

/// <summary>
/// Whether someone lets Salus keep their hunger, fullness, mood, choices, follow-ups and evening answers, and since when.
/// Covers says which list they were shown. Raise <see cref="Latest"/> when the list grows, and they're asked again.
/// </summary>
public sealed record AnswerConsent(bool Keep, DateTimeOffset At, int Covers = 1)
{
    /// <summary>1: hunger, choices and follow-ups. 2: also mood and the evening question. 3: also how hungry or full they feel around meals.</summary>
    public const int Latest = 3;

    /// <summary>Null when a yes was for a shorter list. A no stays a no.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool? Now => Keep && Covers < Latest ? null : Keep;
}

/// <summary>
/// The question that closes a loop. These answers are recorded only: they don't change the forecast,
/// because nobody knows yet whether they predict anything.
/// </summary>
public static class FollowUps
{
    /// <summary>Long enough for a meal or a craving to settle.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(20);

    /// <summary>After this, a memory says more about the day than about the moment, so Salus lets it go.</summary>
    public static readonly TimeSpan Until = TimeSpan.FromHours(4);

    /// <summary>The loop to ask about now, or null. Only ever the latest one, so questions never pile up.</summary>
    public static CravingLoop? Due(IReadOnlyList<CravingLoop> loops, DateTimeOffset now) =>
        loops.MaxBy(l => l.At) is { After: null } latest && now - latest.At >= Delay && now - latest.At <= Until ? latest : null;

    public static IReadOnlyList<FollowUpAnswer> AnswersFor(LoopChoice choice) => choice == LoopChoice.Ate
        ? [FollowUpAnswer.Better, FollowUpAnswer.Same, FollowUpAnswer.NotAsGood, FollowUpAnswer.NotSure]
        : [FollowUpAnswer.Stronger, FollowUpAnswer.Same, FollowUpAnswer.Weaker];

    public static bool Fits(LoopChoice choice, FollowUpAnswer answer) => answer == FollowUpAnswer.Passed || AnswersFor(choice).Contains(answer);
}

/// <summary>One optional tap for how someone feels. A word, never a rating.</summary>
public enum Mood { Calm, Stressed, Low, Lonely, Bored, Irritable, Restless }

/// <summary>What was around a craving: things outside (food in sight, a screen, people, the clock) or in the body.</summary>
public enum Cue { SeeingFood, Tv, Social, ClockTime, Growling, LowEnergy, LongGap, PoorSleep, UpLate }

public static class Cues
{
    public static readonly IReadOnlyList<Cue> Outside = [Cue.SeeingFood, Cue.Tv, Cue.Social, Cue.ClockTime];
    public static readonly IReadOnlyList<Cue> Body = [Cue.Growling, Cue.LowEnergy, Cue.LongGap, Cue.PoorSleep, Cue.UpLate];

    /// <summary>A growling stomach is a hunger answer, so it's kept only with permission, like the others. The rest are plain tags.</summary>
    public static bool NeedsPermission(Cue cue) => cue == Cue.Growling;

    /// <summary>Irritable and restless can be feelings or hunger, so Salus asks when the person last ate.</summary>
    public static bool Unclear(Mood? mood) => mood is Mood.Irritable or Mood.Restless;

    /// <summary>These sound like hunger, whatever was answered before.</summary>
    public static bool SoundsLikeHunger(IEnumerable<Cue> cues) => cues.Any(c => c is Cue.Growling or Cue.LongGap);

    /// <summary>
    /// The situations the forecast already learns from. Cues and feelings with no match there are recorded only.
    /// Stressed and bored have always been among them.
    /// </summary>
    public static IReadOnlyList<Trigger> Context(IEnumerable<Cue> cues, Mood? mood, int hour)
    {
        var context = cues.Select(c => c switch
        {
            Cue.Tv => Trigger.Tv,
            Cue.Social => Trigger.Social,
            Cue.LongGap => Trigger.Gap,
            Cue.PoorSleep => Trigger.Sleep,
            Cue.UpLate => Trigger.Late,
            Cue.LowEnergy when hour is >= 11 and < 18 => Trigger.Slump, // the "afternoon slump" is only that in the afternoon
            _ => (Trigger?)null
        }).Append(mood switch { Mood.Stressed => Trigger.Stress, Mood.Bored => Trigger.Bored, _ => null });
        return [.. context.OfType<Trigger>().Distinct()];
    }
}

public enum NightAnswer { Noticed, DidntNotice, Passed }

/// <summary>One light question in the evening. Each answer stands alone: nothing counts them or compares days.</summary>
public static class NightQuestion
{
    public const int HoursBeforeBed = 3;
    public const int HoursAfterBed = 4; // for a late night, but not for an early morning

    /// <summary>The day to ask about, or null outside the evening. Past midnight it's still the day that just ended.</summary>
    public static DateOnly? DayFor(OnboardingProfile p, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var pastMidnight = localNow.Hour < p.WakeHour;
        var hour = pastMidnight ? localNow.Hour + 24 : localNow.Hour;
        return hour >= p.BedHourExtended - HoursBeforeBed && hour < p.BedHourExtended + HoursAfterBed ? pastMidnight ? today.AddDays(-1) : today : null;
    }
}
