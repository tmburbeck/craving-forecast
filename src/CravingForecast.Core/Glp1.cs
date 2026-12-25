namespace CravingForecast.Core;

/// <summary>Where someone says they are with a GLP-1 medicine. They pick it and change it; Salus never asks which medicine or how much.</summary>
public enum GlpStage { Starting, DoseChange, Steady, Pausing, Stopped, Restarting }

/// <summary>How eating feels today. Passed means the question was skipped.</summary>
public enum Comfort { Fine, Nauseous, TooFull, HardToEat, Passed }

/// <summary>Ratings: the "Was this accurate?" tallies as they stood at a new start, so they can be set aside with the check-ins.</summary>
public sealed record GlpStageChange(DateTimeOffset At, GlpStage Stage, IReadOnlyDictionary<string, RuleStats>? Ratings = null);
public sealed record ComfortAnswer(DateTimeOffset At, Comfort Answer);

/// <summary>
/// An optional mode for people on a GLP-1 medicine, which can turn hunger down until it no longer says when to eat.
/// It exists only for someone who turned it on, and turning it off deletes all of it. AskedAt is when they last said
/// that nothing had changed.
/// </summary>
public sealed record GlpMode(
    IReadOnlyList<GlpStageChange> History,
    IReadOnlyList<int> MealHours,
    IReadOnlyList<ComfortAnswer> Comfort,
    DateTimeOffset? AskedAt = null)
{
    public const int MostMeals = 6;

    /// <summary>A second pick this soon corrects the first one, so a slip doesn't throw away what the forecast knows.</summary>
    public static readonly TimeSpan SlipWindow = TimeSpan.FromHours(1);

    /// <summary>Comfort answers older than this are deleted: they only decide what to ask and say now.</summary>
    public static readonly TimeSpan ComfortKept = TimeSpan.FromDays(14);

    private static readonly TimeSpan Relearn = TimeSpan.FromDays(14), HungerReturns = TimeSpan.FromDays(28), AskAgain = TimeSpan.FromDays(30);

    public static GlpMode Start(GlpStage stage, DateTimeOffset now, IReadOnlyDictionary<string, RuleStats>? ratings = null) =>
        new([Change(stage, now, ratings)], [], []);

    private static GlpStageChange Change(GlpStage stage, DateTimeOffset now, IReadOnlyDictionary<string, RuleStats>? ratings) =>
        new(now, stage, KeptAcross(stage) == 0 && ratings is { Count: > 0 } ? new Dictionary<string, RuleStats>(ratings) : null);

    private GlpStageChange Latest => History[^1];

    [System.Text.Json.Serialization.JsonIgnore]
    public GlpStage Stage => Latest.Stage;

    public GlpMode MoveTo(GlpStage stage, DateTimeOffset now, IReadOnlyDictionary<string, RuleStats>? ratings = null)
    {
        var history = History.ToList();
        var slip = now - Latest.At < SlipWindow;
        if (slip && stage != Stage) history.RemoveAt(history.Count - 1);
        // Doses can change more than once in a row. Any other stage picked twice is the same stage, and so is one picked again after a slip.
        if (history.Count == 0 || history[^1].Stage != stage || stage == GlpStage.DoseChange && !slip) history.Add(Change(stage, now, ratings));
        // Once someone has stopped, the question isn't asked again, so its answers have no more use.
        return this with { History = history, AskedAt = now, Comfort = stage == GlpStage.Stopped ? [] : Comfort };
    }

    public GlpMode Add(Comfort answer, DateTimeOffset now) =>
        this with { Comfort = [.. Comfort.Where(c => now - c.At < ComfortKept), new(now, answer)] };

    /// <summary>
    /// The check-ins the forecast should use. A new start sets aside what came before, because appetite is different now.
    /// A new dose or stopping keeps it, but lets newer check-ins count for more.
    /// </summary>
    public IReadOnlyList<CheckIn> Weigh(IReadOnlyList<CheckIn> checkIns)
    {
        if (History.All(h => KeptAcross(h.Stage) == 1)) return checkIns;
        return [.. checkIns.Select(c => c with { Weight = c.Weight * History.Where(h => h.At > c.At).Aggregate(1.0, (w, h) => w * KeptAcross(h.Stage)) })
            .Where(c => c.Weight > 0)];
    }

    /// <summary>The "Was this accurate?" tallies the forecast should use: after a new start, only what was added since.</summary>
    public IReadOnlyDictionary<string, RuleStats> Since(IReadOnlyDictionary<string, RuleStats> ratings) =>
        History.LastOrDefault(h => KeptAcross(h.Stage) == 0)?.Ratings is not { } before ? ratings
            : ratings.ToDictionary(r => r.Key, r => before.TryGetValue(r.Key, out var b) ? new RuleStats(r.Value.Accurate - b.Accurate, r.Value.Missed - b.Missed) : r.Value);

    /// <summary>Drops these rules from the tallies set aside, for when the tallies themselves start over.</summary>
    public GlpMode Forget(IReadOnlySet<string> rules) =>
        this with { History = [.. History.Select(h => h with { Ratings = h.Ratings?.Where(r => !rules.Contains(r.Key)).ToDictionary() })] };

    private static double KeptAcross(GlpStage stage) => stage switch
    {
        GlpStage.Starting or GlpStage.Restarting => 0,
        GlpStage.DoseChange or GlpStage.Stopped => 0.25,
        _ => 1
    };

    /// <summary>While true, not feeling hungry says little about whether to eat. After stopping, hunger gets four weeks to find its way back.</summary>
    public bool QuietHunger(DateTimeOffset now) => Stage != GlpStage.Stopped || now - Latest.At < HungerReturns;

    /// <summary>Whether the last change is recent enough that the forecast is still catching up with it.</summary>
    public bool Relearning(DateTimeOffset now) => KeptAcross(Stage) < 1 && now - Latest.At < Relearn;

    /// <summary>Once a day while things are changing or the last answer was a hard day, once a week otherwise, and never once someone has stopped.</summary>
    public bool AskComfort(DateTimeOffset now, TimeZoneInfo tz)
    {
        if (Stage == GlpStage.Stopped) return false;
        if (Comfort.Count == 0) return true;
        var last = Comfort.MaxBy(c => c.At)!;
        var weekly = Stage is GlpStage.Steady or GlpStage.Pausing && last.Answer is not (Core.Comfort.HardToEat or Core.Comfort.Nauseous);
        return DaysAgo(last.At, now, tz) >= (weekly ? 7 : 1);
    }

    /// <summary>"Has anything changed?", about once a month.</summary>
    public bool AskChange(DateTimeOffset now) =>
        Stage != GlpStage.Stopped && now - Latest.At >= AskAgain && (AskedAt is not { } asked || now - asked >= AskAgain);

    /// <summary>Food or drink was hard on two of the last three days, or any stomach trouble on all three: time to call, not to wait.</summary>
    public bool WorthACall(DateTimeOffset now, TimeZoneInfo tz)
    {
        var recent = Comfort.Where(c => DaysAgo(c.At, now, tz) < 3).ToList();
        int Days(Func<Comfort, bool> which) => recent.Where(c => which(c.Answer)).Select(c => DaysAgo(c.At, now, tz)).Distinct().Count();
        return Days(a => a == Core.Comfort.HardToEat) >= 2 || Days(a => a is Core.Comfort.HardToEat or Core.Comfort.Nauseous) >= 3;
    }

    private static int DaysAgo(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo tz) =>
        (TimeZoneInfo.ConvertTime(now, tz).Date - TimeZoneInfo.ConvertTime(at, tz).Date).Days;
}

public sealed record MealReminder(DateTimeOffset SendAt, string Title, string Body);

/// <summary>Reminders at times someone picked. They can show on a lock screen, so they never mention a medicine.</summary>
public static class MealReminders
{
    public const string Title = "Time for something to eat?";
    public const string Body = "Hungry or not, food helps you through the day. Small is fine.";

    /// <summary>The hours to pick from: the ones the forecast treats as awake, starting from the morning.</summary>
    public static IReadOnlyList<int> Choices(Contracts.ForecastDto f)
    {
        var awake = f.Hours.Where(h => h.Baseline > 0).Select(h => h.Hour).ToHashSet();
        return [.. Enumerable.Range(4, 24).Select(h => h % 24).Where(awake.Contains)];
    }

    public static IReadOnlyList<MealReminder> Plan(OnboardingProfile p, IReadOnlyList<int> hours, DateOnly date) =>
        [.. hours.Select(h =>
        {
            var local = date.ToDateTime(new TimeOnly(h, 0));
            return new MealReminder(new DateTimeOffset(local, p.TimeZone.GetUtcOffset(local)), Title, Body);
        })];
}
