namespace CravingForecast.Core;

public static class Hours
{
    /// <summary>Inclusive hour range that wraps past midnight, e.g. Range(22, 25) = 22, 23, 0, 1.</summary>
    public static int[] Range(int from, int to)
    {
        var list = new List<int>();
        for (var h = from; h <= to; h++) list.Add(((h % 24) + 24) % 24);
        return list.ToArray();
    }

    public static string Format(int hour)
    {
        hour = ((hour % 24) + 24) % 24;
        var h12 = hour % 12 == 0 ? 12 : hour % 12;
        return $"{h12} {(hour < 12 ? "AM" : "PM")}";
    }
}

/// <summary>A baseline rule: "this person is at elevated risk during these hours, for this reason".</summary>
public sealed record RuleWindow(
    string Id,
    string Name,
    int[] Hours,
    double Strength,
    Trigger Context,
    DayOfWeek[]? Days = null);

public sealed record Archetype(
    string Id,
    string Name,
    string Description,
    Func<OnboardingProfile, double> Score,
    Func<OnboardingProfile, IEnumerable<RuleWindow>> Windows);

public sealed record ArchetypeMatch(Archetype Archetype, double Score, double Strength);

/// <summary>
/// Layer 1: rule-based archetypes built from patterns seen in counseling sessions. Names describe a time of day,
/// never the person. The ids are saved with each account's rule trust, so they don't change when a name does.
/// </summary>
public static class ArchetypeCatalog
{
    private static int B(bool x) => x ? 1 : 0;

    public static readonly IReadOnlyList<Archetype> All =
    [
        new("slump", "Afternoon dip",
            "Energy dips 2–3 hours after lunch, and something sweet or a coffee sounds good.",
            p => 1 + B(p.LargestMeal == MealTime.Lunch) + B(p.Skip == SkippedMeal.Breakfast) + 2 * B(p.Has(Trigger.Slump)) + B(p.Has(Trigger.Sleep)),
            p => [new("slump", "Afternoon dip", Hours.Range(p.WakeHour + 7, p.WakeHour + 8), 0.40, Trigger.Slump)]),

        new("revenge", "Late-evening wind-down",
            "The last two hours before bed are finally yours, and a snack is part of winding down.",
            p => 1 + 2 * B(p.Graze == GrazeDriver.Fatigue) + 2 * B(p.Has(Trigger.Late)) + B(p.Has(Trigger.Tv)) + 2 * B(p.LargestMeal == MealTime.Late),
            p => [new("revenge", "Late-evening wind-down", Hours.Range(p.BedHourExtended - 2, p.BedHourExtended - 1), 0.44, Trigger.Late)]),

        new("decompress", "After-work unwind",
            "The end of the workday is when stress and cravings often show up together.",
            p => 2 * B(p.Graze == GrazeDriver.Stress) + 2 * B(p.Has(Trigger.Stress))
                 + B(p.Schedule is WorkSchedule.Office or WorkSchedule.Early or WorkSchedule.Evening or WorkSchedule.Night),
            p => [new("decompress", "After-work unwind", Hours.Range(p.WorkEndHour, p.WorkEndHour + 2), 0.40, Trigger.Stress)]),

        new("backload", "Hunger later in the day",
            "Light or skipped early meals push hunger into the afternoon and evening.",
            p => 2 * B(p.Skip == SkippedMeal.Breakfast) + B(p.LargestMeal is MealTime.Dinner or MealTime.Late) + 2 * B(p.Has(Trigger.Gap)),
            p =>
            [
                new("backload-gap", "Hunger later in the day: midday gap", Hours.Range(p.WakeHour + 4, p.WakeHour + 6), 0.32, Trigger.Gap),
                new("backload-eve", "Hunger later in the day: evening", Hours.Range(p.BedHourExtended - 5, p.BedHourExtended - 4), 0.22, Trigger.Gap)
            ]),

        new("grazer", "Quiet time at home",
            "Unstructured time at home makes the kitchen more tempting.",
            p => 2 * B(p.Graze == GrazeDriver.Boredom) + 2 * B(p.Has(Trigger.Bored)) + 2 * B(p.Schedule == WorkSchedule.Remote) + 0.5 * B(p.Has(Trigger.Tv)),
            p =>
            [
                new("graze-pm", "Quiet time at home: afternoon", Hours.Range(p.WakeHour + 8, p.WakeHour + 10), 0.30, Trigger.Bored),
                new("graze-eve", "Quiet time at home: evening", Hours.Range(p.BedHourExtended - 4, p.BedHourExtended - 3), 0.24, Trigger.Tv)
            ]),

        new("weekend", "Weekends",
            "Structure loosens Friday to Sunday; social meals and long afternoons bring more cravings.",
            p => 0.5 + 2 * B(p.Has(Trigger.Social)),
            p => [new("weekend", "Weekends", Hours.Range(12, 21), 0.24, Trigger.Social,
                      [DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday])])
    ];

    public static readonly RuleWindow Circadian =
        new("circadian", "Evening appetite rise", Hours.Range(19, 22), 0.12, Trigger.Late);
}

/// <summary>The same patterns for someone who's up at night, whose "afternoon dip" may come at 2 AM.</summary>
public static class NightNames
{
    private static readonly Dictionary<string, (string Name, string Description)> Patterns = new()
    {
        ["slump"] = ("Mid-shift dip", "Energy dips about seven hours after waking, and something sweet or a coffee sounds good."),
        ["revenge"] = ("Wind-down before bed", "The last two hours before bed are finally yours, and a snack is part of winding down."),
        ["backload"] = ("Hunger later in your day", "Light or skipped early meals push hunger into the later hours you're up.")
    };

    private static readonly Dictionary<string, string> Rules = new()
    {
        ["slump"] = "Mid-shift dip",
        ["revenge"] = "Wind-down before bed",
        ["backload-gap"] = "Hunger later in your day: a long gap",
        ["backload-eve"] = "Hunger later in your day: before bed",
        ["graze-pm"] = "Quiet time at home: midway",
        ["graze-eve"] = "Quiet time at home: before bed"
    };

    public static Archetype For(OnboardingProfile p, Archetype a) =>
        p.UpAtNight && Patterns.TryGetValue(a.Id, out var n) ? a with { Name = n.Name, Description = n.Description } : a;

    public static RuleWindow For(OnboardingProfile p, RuleWindow w) =>
        p.UpAtNight && Rules.TryGetValue(w.Id, out var name) ? w with { Name = name } : w;
}

public static class ArchetypeMatcher
{
    /// <summary>Returns up to three archetypes scoring at least 2 and at least half of the top score.</summary>
    public static IReadOnlyList<ArchetypeMatch> Match(OnboardingProfile profile)
    {
        var scored = ArchetypeCatalog.All
            .Select(a => (a, s: a.Score(profile)))
            .OrderByDescending(x => x.s)
            .ToList();
        var top = Math.Max(scored[0].s, 1);
        return scored
            .Where(x => x.s >= 2 && x.s >= 0.5 * top)
            .Take(3)
            .Select(x => new ArchetypeMatch(NightNames.For(profile, x.a), x.s, x.s / top))
            .ToList();
    }
}

/// <summary>
/// Trust in a rule, from "Was this accurate?" answers. Beta(3 + accurate, 1 + 1.5 × missed),
/// normalized so a rule with no feedback has weight 1. Misses count 1.5× because a wrong
/// prediction carries more information than a confirmed one.
/// </summary>
public static class RuleTrust
{
    public const double PriorAlpha = 3, PriorBeta = 1, MissWeight = 1.5, PhaseOutBelow = 0.4;

    public static double Weight(RuleStats? stats)
    {
        stats ??= new RuleStats();
        var a = PriorAlpha + stats.Accurate;
        var b = PriorBeta + stats.Missed * MissWeight;
        var priorMean = PriorAlpha / (PriorAlpha + PriorBeta);
        return Math.Min(1.3, a / (a + b) / priorMean);
    }

    public static bool IsPhasedOut(RuleStats? stats) => Weight(stats) < PhaseOutBelow;
}

public sealed record ActiveRule(RuleWindow Window, double Weight, bool PhasedOut);

public sealed record Baseline(IReadOnlyList<ActiveRule> Rules, double[] Risk, Trigger?[] Context);

public static class BaselineBuilder
{
    public const double AwakeFloor = 0.18;

    public static Baseline Build(OnboardingProfile profile, DayOfWeek day, IReadOnlyDictionary<string, RuleStats> stats)
    {
        var windows = new List<RuleWindow> { ArchetypeCatalog.Circadian };
        foreach (var m in ArchetypeMatcher.Match(profile))
            foreach (var w in m.Archetype.Windows(profile))
                if (w.Days is null || w.Days.Contains(day))
                    windows.Add(NightNames.For(profile, w) with { Strength = w.Strength * m.Strength });

        var rules = windows.Select(w =>
        {
            stats.TryGetValue(w.Id, out var s);
            return new ActiveRule(w, RuleTrust.Weight(s), RuleTrust.IsPhasedOut(s));
        }).ToList();

        var risk = new double[24];
        var ctx = new Trigger?[24];
        var best = new double[24];
        for (var h = 0; h < 24; h++) risk[h] = profile.IsAwake(h) ? AwakeFloor : 0;

        foreach (var r in rules.Where(r => !r.PhasedOut))
            foreach (var h in r.Window.Hours)
            {
                var v = r.Window.Strength * r.Weight;
                risk[h] += v;
                if (v > best[h]) { best[h] = v; ctx[h] = r.Window.Context; }
            }

        for (var h = 0; h < 24; h++)
            risk[h] = profile.IsAwake(h) ? Math.Min(1, risk[h]) : 0;

        return new Baseline(rules, risk, ctx);
    }
}
