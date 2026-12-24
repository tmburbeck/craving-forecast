using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Core;

/// <summary>What someone's own answers say about their weeks. Hunger and Loops hold nothing unless they let Salus remember them.</summary>
public sealed record WeekAnswers(IReadOnlyList<CheckIn> CheckIns, IEnumerable<DailyContext> Days, IReadOnlyList<HungerAnswer> Hunger,
    IReadOnlyList<CravingLoop> Loops, bool QuietHunger = false);

/// <summary>
/// The weekly look back: a few slides about the last full week (Monday to Sunday), only from someone's own answers.
/// It's worked out when asked for and never stored. Praise is for noticing, listening to hunger and pausing, never for fewer
/// cravings or for eating less, and what isn't there is never pointed out.
/// </summary>
public static class WeeklyStory
{
    /// <summary>Fewer days with an answer than this say too little about a week, so there's no story.</summary>
    public const int EnoughDays = 3;

    private const int Craving = 5;       // from here up, a check-in counts as a craving
    private const int Often = 2;         // days something has to turn up on before it counts as often
    private const double Stronger = 1.5; // how much more pull, on the 1 to 10 scale, is clearly more
    private const int MostClouds = 4;

    private sealed record Moment(DateOnly Day, DayPart Part, CheckIn CheckIn);

    /// <summary>The last full week as of <paramref name="today"/>. A new one starts each Monday.</summary>
    public static (DateOnly From, DateOnly To) Week(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return (monday.AddDays(-7), monday.AddDays(-1));
    }

    /// <returns>No slides when the week holds too few answers.</returns>
    public static StoryDto For(WeekAnswers a, TimeZoneInfo zone, DateOnly today)
    {
        var (from, to) = Week(today);
        var all = a.CheckIns.Select(c => Place(c, zone)).ToList();
        var week = Between(all, from, to);
        if (week.Select(m => m.Day).Distinct().Count() < EnoughDays) return new(from, to, []);

        var cravings = week.Where(m => m.CheckIn.Level >= Craving).ToList();
        var top = TopParts(cravings);
        var around = Around(cravings);
        var often = around.FirstOrDefault(x => x.Days >= Often);
        var shortNights = a.Days.Where(d => d.Sleep == SleepQuality.Poor).Select(d => d.Date).ToHashSet();
        var afterShortNights = PulledMoreAfter(shortNights, week);

        var when = new List<string> { cravings.Count == 0 ? WeeklyText.Quiet : top.Count == 0 ? WeeklyText.AnyTime : WeeklyText.Mostly(top) };
        // With a medicine that quiets hunger, a lighter week may only mean hunger is harder to hear.
        if (!a.QuietHunger && Compared(week, Between(all, from.AddDays(-7), to.AddDays(-7))) is { } compared) when.Add(compared);

        List<StorySlide> slides =
        [
            new(StoryScene.Opening, WeeklyText.OpeningTitle, [WeeklyText.OpeningLine]),
            new(StoryScene.When, WeeklyText.WhenTitle, when, Hills: Hills(cravings))
        ];
        if (often is not null)
            slides.Add(new(StoryScene.Around, WeeklyText.AroundTitle, [often.Text],
                Clouds: [.. around.OrderByDescending(x => x.Days).Take(MostClouds).Select(x => new StoryCloud(x.Name, x.Days >= Often ? x.Days >= 4 ? 3 : 2 : 1))]));
        if (afterShortNights) slides.Add(new(StoryScene.Sleep, WeeklyText.SleepTitle, [WeeklyText.ShortNights]));
        slides.Add(new(StoryScene.Working, WeeklyText.WorkingTitle, Working(a, week, zone, from, to)));

        var (focus, how) = a.QuietHunger ? WeeklyText.QuietHungerFocus
            : cravings.Count == 0 ? WeeklyText.QuietFocus
            : often is { Hunger: true } ? WeeklyText.HungerFocus(top)
            : afterShortNights ? WeeklyText.SleepFocus
            : often?.Focus ?? WeeklyText.TimeFocus(top);
        slides.Add(new(StoryScene.Focus, focus, [how]));
        return new(from, to, slides);
    }

    private static List<Moment> Between(IEnumerable<Moment> moments, DateOnly from, DateOnly to) => [.. moments.Where(m => m.Day >= from && m.Day <= to)];

    private static Moment Place(CheckIn c, TimeZoneInfo zone)
    {
        var (day, part) = Place(c.At, zone);
        return new(day, part, c);
    }

    // The small hours belong to the night before, as they do in the evening checkout.
    private static (DateOnly Day, DayPart Part) Place(DateTimeOffset at, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone).DateTime;
        var part = Checkout.PartOf(local.Hour);
        var day = DateOnly.FromDateTime(local);
        return (part == DayPart.Night ? day.AddDays(-1) : day, part);
    }

    /// <summary>The one or two times of day with cravings on the most days, or none when nothing stands out.</summary>
    private static List<DayPart> TopParts(List<Moment> cravings)
    {
        var parts = cravings.GroupBy(m => m.Part).Select(g => (Part: g.Key, Days: Days(g))).ToList();
        if (parts.Count == 0) return [];
        var most = parts.Max(p => p.Days);
        var top = parts.Where(p => p.Days == most).Select(p => p.Part).Order().ToList();
        return most < Often || top.Count > 2 ? [] : top;
    }

    /// <summary>How high the hills stand in the morning, afternoon, evening and late, each from 0 to 1.</summary>
    private static double[] Hills(List<Moment> cravings)
    {
        double[] days = [.. new Func<DayPart, bool>[] { p => p == DayPart.Morning, p => p == DayPart.Afternoon, p => p == DayPart.Evening, p => p is DayPart.LateEvening or DayPart.Night }
            .Select(within => (double)Days(cravings.Where(m => within(m.Part))))];
        return [.. days.Select(d => d / Math.Max(Often, days.Max()))];
    }

    private sealed record Seen(string Name, string Text, bool Hunger, (string, string) Focus, int Days);

    /// <summary>What was there, signs of hunger first because those say to eat, then what was there on the most days.</summary>
    private static List<Seen> Around(List<Moment> cravings)
    {
        var cues = cravings.SelectMany(m => (m.CheckIn.Cues ?? []).Distinct().Select(cue => (Cue: cue, m))).GroupBy(x => x.Cue)
            .Select(g => new Seen(CueText.Of(g.Key), WeeklyText.Around(g.Key), WeeklyText.MayBeHunger(g.Key), WeeklyText.Focus(g.Key), Days(g.Select(x => x.m))));
        var moods = cravings.Where(m => m.CheckIn.Mood is not (null or Mood.Calm)).GroupBy(m => m.CheckIn.Mood!.Value)
            .Select(g => new Seen(CueText.Of(g.Key), WeeklyText.Around(g.Key), Cues.Unclear(g.Key), WeeklyText.Focus(g.Key), Days(g)));
        return [.. cues.Concat(moods).OrderByDescending(x => x.Hunger && x.Days >= Often).ThenByDescending(x => x.Days)];
    }

    /// <summary>Only what someone tapped themselves says how strong a craving was; the evening checkout doesn't.</summary>
    private static List<(DateOnly Day, int Level)> Strongest(List<Moment> week) =>
        [.. week.Where(m => m.CheckIn.Source == CheckInSource.User).GroupBy(m => m.Day).Select(g => (g.Key, g.Max(m => m.CheckIn.Level)))];

    private static bool PulledMoreAfter(HashSet<DateOnly> shortNights, List<Moment> week)
    {
        var days = Strongest(week).ToLookup(d => shortNights.Contains(d.Day), d => d.Level);
        return days[true].Count() >= Often && days[false].Count() >= Often && days[true].Average() - days[false].Average() >= Stronger;
    }

    private static string? Compared(List<Moment> week, List<Moment> before)
    {
        var (now, then) = (Strongest(week), Strongest(before));
        if (now.Count < EnoughDays || then.Count < EnoughDays) return null;
        var change = now.Average(d => d.Level) - then.Average(d => d.Level);
        return change >= Stronger ? WeeklyText.Louder : change <= -Stronger ? WeeklyText.Lighter : null;
    }

    /// <summary>What went well, best first. There's always something, because a story needs a few days of noticing.</summary>
    private static List<string> Working(WeekAnswers a, List<Moment> week, TimeZoneInfo zone, DateOnly from, DateOnly to)
    {
        bool InWeek(DateTimeOffset at) => Place(at, zone).Day is var day && day >= from && day <= to;
        var loops = a.Loops.Where(l => InWeek(l.At)).ToList();
        List<string> said = [];
        if (a.Hunger.Count(h => h.Answer == PhysicalHunger.Yes && InWeek(h.At)) >= Often) said.Add(WeeklyText.HeardHunger);
        if (loops.Count(l => l is { Choice: LoopChoice.Ate, After: FollowUpAnswer.Better }) >= Often) said.Add(WeeklyText.EatingFeltGood);
        if (loops.Count(l => l.After == FollowUpAnswer.Weaker) >= Often) said.Add(WeeklyText.CravingEased);
        if (loops.Count >= Often) said.Add(WeeklyText.Paused);
        said.Add(week.Any(m => m.CheckIn.Source == CheckInSource.User) ? WeeklyText.Noticed : WeeklyText.LookedBack);
        return [.. said.Take(3)];
    }

    private static int Days(IEnumerable<Moment> moments) => moments.Select(m => m.Day).Distinct().Count();
}
