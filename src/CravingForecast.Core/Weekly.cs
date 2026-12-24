using CravingForecast.Core.Presentation;

namespace CravingForecast.Core;

/// <summary>
/// The weekly look back: two or three sentences about the last full week (Monday to Sunday), only from someone's own answers.
/// It's worked out when asked for and never stored. No counts, comparisons with other weeks, or praise, and a quiet week is
/// no better than another.
/// </summary>
public static class WeeklyReflection
{
    /// <summary>Fewer days with an answer than this say too little about a week, so Salus says nothing.</summary>
    public const int EnoughDays = 3;

    private const int Craving = 5;       // from here up, a check-in counts as a craving
    private const int Often = 2;         // days something has to turn up on before it's worth a sentence
    private const double Stronger = 1.5; // how much more pull, on the 1 to 10 scale, after a short night

    private sealed record Moment(DateOnly Day, DayPart Part, CheckIn CheckIn);

    /// <summary>The last full week as of <paramref name="today"/>. A new one starts each Monday.</summary>
    public static (DateOnly From, DateOnly To) Week(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return (monday.AddDays(-7), monday.AddDays(-1));
    }

    /// <returns>Nothing when the week holds too few answers.</returns>
    public static IReadOnlyList<string> For(IEnumerable<CheckIn> checkIns, IEnumerable<DailyContext> days, TimeZoneInfo zone, DateOnly today)
    {
        var (from, to) = Week(today);
        var week = checkIns.Select(c => Place(c, zone)).Where(m => m.Day >= from && m.Day <= to).ToList();
        if (week.Select(m => m.Day).Distinct().Count() < EnoughDays) return [];

        var cravings = week.Where(m => m.CheckIn.Level >= Craving).ToList();
        if (cravings.Count == 0) return [WeeklyText.Quiet];

        var poorNights = days.Where(d => d.Sleep == SleepQuality.Poor).Select(d => d.Date).ToHashSet();
        var afterPoorSleep = PulledMoreAfter(poorNights, week);
        List<string?> said = [When(cravings), Around(cravings, afterPoorSleep), afterPoorSleep ? WeeklyText.PoorSleep : null];
        return [.. said.OfType<string>()];
    }

    // The small hours belong to the night before, as they do in the evening checkout.
    private static Moment Place(CheckIn c, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(c.At, zone).DateTime;
        var part = Checkout.PartOf(local.Hour);
        var day = DateOnly.FromDateTime(local);
        return new(part == DayPart.Night ? day.AddDays(-1) : day, part, c);
    }

    private static string When(List<Moment> cravings)
    {
        var parts = cravings.GroupBy(m => m.Part).Select(g => (Part: g.Key, Days: Days(g))).ToList();
        var most = parts.Max(p => p.Days);
        var top = parts.Where(p => p.Days == most).Select(p => p.Part).Order().ToList();
        return most < Often || top.Count > 2 ? WeeklyText.AnyTime : WeeklyText.Mostly(top);
    }

    /// <summary>One thing that was often there. Signs of hunger come first, because those say to eat.</summary>
    private static string? Around(List<Moment> cravings, bool sleepIsSaid)
    {
        var cues = cravings.SelectMany(m => (m.CheckIn.Cues ?? []).Distinct().Select(cue => (Cue: cue, m)))
            .Where(x => !(sleepIsSaid && x.Cue == Cue.PoorSleep))
            .GroupBy(x => x.Cue).Select(g => (Text: WeeklyText.Around(g.Key), Hunger: WeeklyText.MayBeHunger(g.Key), Days: Days(g.Select(x => x.m))));
        var moods = cravings.Where(m => m.CheckIn.Mood is not (null or Mood.Calm))
            .GroupBy(m => m.CheckIn.Mood!.Value).Select(g => (Text: WeeklyText.Around(g.Key), Hunger: Cues.Unclear(g.Key), Days: Days(g)));
        return cues.Concat(moods).Where(x => x.Days >= Often).OrderByDescending(x => x.Hunger).ThenByDescending(x => x.Days).FirstOrDefault().Text;
    }

    /// <summary>Compares only what someone tapped themselves; the evening checkout doesn't say how strong a craving was.</summary>
    private static bool PulledMoreAfter(HashSet<DateOnly> poorSleep, List<Moment> week)
    {
        var strongest = week.Where(m => m.CheckIn.Source == CheckInSource.User)
            .GroupBy(m => m.Day).ToLookup(g => poorSleep.Contains(g.Key), g => g.Max(m => m.CheckIn.Level));
        return strongest[true].Count() >= Often && strongest[false].Count() >= Often
            && strongest[true].Average() - strongest[false].Average() >= Stronger;
    }

    private static int Days(IEnumerable<Moment> moments) => moments.Select(m => m.Day).Distinct().Count();
}
