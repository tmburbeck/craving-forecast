using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Core;

/// <summary>What someone's own answers say about their weeks. Hunger, Loops and Fullness hold nothing unless they let Salus remember them.</summary>
public sealed record WeekAnswers(IReadOnlyList<CheckIn> CheckIns, IEnumerable<DailyContext> Days, IReadOnlyList<HungerAnswer> Hunger,
    IReadOnlyList<CravingLoop> Loops, IReadOnlyList<FullnessAnswer> Fullness, IReadOnlyList<Experiment> Experiments, bool QuietHunger = false);

/// <summary>What the last slide suggests, from the week's own pattern. The first two only say to carry on, so they aren't experiments.</summary>
public enum FocusKind { Quiet, QuietHunger, EatEarlier, Sleep, SeeingFood, Screen, Company, UsualTime, UpLate, Feeling, AskFirst }

/// <param name="Part">The time of day it's about, when one stood out.</param>
/// <param name="Mood">For Feeling: which one.</param>
public sealed record Focus(FocusKind Kind, DayPart? Part = null, Mood? Mood = null)
{
    public bool CanTry => Kind is not (FocusKind.Quiet or FocusKind.QuietHunger);
}

/// <summary>One small thing someone chose to try, and the Monday of the week it's for. Erased with their other answers.</summary>
public sealed record Experiment(DateOnly Week, Focus Focus)
{
    /// <summary>Chosen late in a week, it's for the next one, so there's always most of a week to try it.</summary>
    public static Experiment Start(DateOnly today, Focus focus)
    {
        var monday = WeeklyStory.Week(today).From.AddDays(7);
        return new(today > monday.AddDays(3) ? monday.AddDays(7) : monday, focus);
    }
}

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
    private const double Change = .3;    // how much more or less of a week, as a share of its answered days, is a change
    private const int MostClouds = 4;

    private sealed record Moment(DateOnly Day, DayPart Part, CheckIn CheckIn);

    /// <summary>The last full week as of <paramref name="today"/>. A new one starts each Monday.</summary>
    public static (DateOnly From, DateOnly To) Week(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return (monday.AddDays(-7), monday.AddDays(-1));
    }

    /// <returns>No slides when the week holds too few answers.</returns>
    public static StoryDto For(WeekAnswers a, TimeZoneInfo zone, DateOnly today) => Tell(a, zone, today).Story;

    /// <summary>What someone's experiments become when they take on the last slide's idea, or let it go. Last week's stays, for its result.</summary>
    public static List<Experiment> Choose(WeekAnswers a, TimeZoneInfo zone, DateOnly today, bool yes)
    {
        var (from, _) = Week(today);
        List<Experiment> kept = [.. a.Experiments.Where(e => e.Week == from)];
        if (yes && Tell(a, zone, today).Focus is { CanTry: true } focus) kept.Add(a.Experiments.FirstOrDefault(e => e.Week > from) ?? Experiment.Start(today, focus));
        return kept;
    }

    private static (StoryDto Story, Focus? Focus) Tell(WeekAnswers a, TimeZoneInfo zone, DateOnly today)
    {
        var (from, to) = Week(today);
        var all = a.CheckIns.Select(c => Place(c, zone)).ToList();
        var week = Between(all, from, to);
        if (week.Select(m => m.Day).Distinct().Count() < EnoughDays) return (new(from, to, []), null);
        var before = Between(all, from.AddDays(-7), to.AddDays(-7));

        var cravings = Cravings(week);
        var top = TopParts(cravings);
        var around = Around(cravings);
        var often = around.FirstOrDefault(x => x.Days >= Often);
        var rhythm = Rhythm(a, around, zone, from, to);
        var shortNights = a.Days.Where(d => d.Sleep == SleepQuality.Poor).Select(d => d.Date).ToHashSet();
        var afterShortNights = PulledMoreAfter(shortNights, week);

        var when = new List<string> { cravings.Count == 0 ? WeeklyText.Quiet : top.Count == 0 ? WeeklyText.AnyTime : WeeklyText.Mostly(top) };
        // With a medicine that quiets hunger, a lighter week may only mean hunger is harder to hear.
        if (!a.QuietHunger && Compared(week, before) is { } compared) when.Add(compared);

        List<StorySlide> slides =
        [
            new(StoryScene.Opening, WeeklyText.OpeningTitle, [WeeklyText.OpeningLine]),
            new(StoryScene.When, WeeklyText.WhenTitle, when, Hills: Hills(cravings))
        ];
        var last = a.QuietHunger ? null : a.Experiments.FirstOrDefault(e => e.Week == from)?.Focus;
        var tried = last is null ? null : Tried(last, before, week);
        if (tried is { } result) slides.Add(result.Slide);
        if (often is not null)
            slides.Add(new(StoryScene.Around, WeeklyText.AroundTitle, [rhythm is not null && often.Hunger ? WeeklyText.CloudSizes : often.Text],
                Clouds: [.. around.OrderByDescending(x => x.Days).Take(MostClouds).Select(x => new StoryCloud(x.Name, x.Days >= Often ? x.Days >= 4 ? 3 : 2 : 1))]));
        if (rhythm is not null) slides.Add(new(StoryScene.Rhythm, WeeklyText.RhythmTitle, [rhythm]));
        // A few slides, not all of them: sleep waits when there's already a result and a rhythm to read.
        if (afterShortNights && (tried is null || rhythm is null)) slides.Add(new(StoryScene.Sleep, WeeklyText.SleepTitle, [WeeklyText.ShortNights]));
        slides.Add(new(StoryScene.Working, WeeklyText.WorkingTitle, Working(a, week, zone, from, to)));

        // Something already taken on for this week or the next stays put. Otherwise, what didn't seem to help makes room for something else.
        var current = a.QuietHunger ? null : a.Experiments.FirstOrDefault(e => e.Week > from)?.Focus;
        var focus = current ?? Ideas(a.QuietHunger, cravings, top, around, rhythm is not null, afterShortNights)
            .First(f => tried is null or { Helped: true } || f.Kind != last!.Kind || f.Kind == FocusKind.Quiet);
        var (title, how) = WeeklyText.Of(focus);
        slides.Add(new(StoryScene.Focus, title, [how]));
        return (new(from, to, slides, focus.CanTry, current is null ? null : title), focus);
    }

    /// <summary>What the last slide could suggest, best first. It always ends on simply carrying on.</summary>
    private static IEnumerable<Focus> Ideas(bool quietHunger, List<Moment> cravings, List<DayPart> top, List<Seen> around, bool hungry, bool shortNights)
    {
        if (quietHunger) { yield return new(FocusKind.QuietHunger); yield break; }
        DayPart? part = top.Count == 1 ? top[0] : null;
        if (cravings.Count > 0)
        {
            if (hungry || around.Any(x => x.Hunger && x.Days >= Often)) yield return new(FocusKind.EatEarlier, part);
            if (shortNights) yield return new(FocusKind.Sleep);
            foreach (var x in around.Where(x => x.Days >= Often && !x.Hunger)) yield return x.Focus;
            yield return new(FocusKind.AskFirst, part);
        }
        yield return new(FocusKind.Quiet);
    }

    /// <summary>Explains cravings that look like hunger, kindly. Null when nothing points there.</summary>
    private static string? Rhythm(WeekAnswers a, List<Seen> around, TimeZoneInfo zone, DateOnly from, DateOnly to)
    {
        var evenings = a.Fullness.Where(f => f.Moment == MealMoment.EndOfDay).Select(f => (Place(f.At, zone).Day, f.Feeling)).Where(f => f.Day >= from && f.Day <= to).ToList();
        int Evenings(params BodyFeeling[] feelings) => evenings.Where(f => feelings.Contains(f.Feeling)).Select(f => f.Day).Distinct().Count();
        return around.Any(x => x.Cue == Cue.LongGap && x.Days >= Often) ? WeeklyText.AfterLongGaps
            : Evenings(BodyFeeling.VeryHungry, BodyFeeling.Hungry) >= Often ? WeeklyText.HungryEvenings
            : around.Any(x => x.Hunger && x.Days >= Often) ? WeeklyText.HungerSigns
            : Evenings(BodyFeeling.TooFull) >= Often ? WeeklyText.VeryFullEvenings
            : null;
    }

    /// <summary>
    /// How the week of an experiment compares with the one before: on how many of the answered days its kind of craving came.
    /// It says what changed and never that the experiment caused it, or that someone did it well or badly.
    /// </summary>
    private static (StorySlide Slide, bool Helped)? Tried(Focus focus, List<Moment> before, List<Moment> week)
    {
        double? Share(List<Moment> moments)
        {
            var days = Days(moments);
            return days < EnoughDays ? null : (double)Days(Cravings(moments).Where(m => IsAbout(focus, m))) / days;
        }
        if (Share(before) is not { } then || Share(week) is not { } now) return null;
        var change = now - then;
        var line = change <= -Change ? WeeklyText.CameLess(focus.Part) : change >= Change ? WeeklyText.CameMore : WeeklyText.CameTheSame;
        return (new(StoryScene.Tried, WeeklyText.TriedTitle, [WeeklyText.Chose(focus), line], Hills: [then, now]), change <= -Change);
    }

    private static bool IsAbout(Focus focus, Moment m)
    {
        bool Has(Cue cue) => m.CheckIn.Cues?.Contains(cue) == true;
        return focus.Kind switch
        {
            FocusKind.SeeingFood => Has(Cue.SeeingFood),
            FocusKind.Screen => Has(Cue.Tv),
            FocusKind.Company => Has(Cue.Social),
            FocusKind.UsualTime => Has(Cue.ClockTime),
            FocusKind.UpLate => Has(Cue.UpLate),
            FocusKind.Feeling => m.CheckIn.Mood == focus.Mood,
            _ => focus.Part is null || focus.Part == m.Part
        };
    }

    private static List<Moment> Cravings(List<Moment> moments) => [.. moments.Where(m => m.CheckIn.Level >= Craving)];

    private static List<Moment> Between(IEnumerable<Moment> moments, DateOnly from, DateOnly to) => [.. moments.Where(m => m.Day >= from && m.Day <= to)];

    private static Moment Place(CheckIn c, TimeZoneInfo zone)
    {
        var (day, part) = Place(c.LocalIn(zone)); // a craving before a trip stays at the time of day it had there
        return new(day, part, c);
    }

    // The small hours belong to the night before, as they do in the evening checkout.
    private static (DateOnly Day, DayPart Part) Place(DateTimeOffset at, TimeZoneInfo zone) => Place(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    private static (DateOnly Day, DayPart Part) Place(DateTime local)
    {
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

    private sealed record Seen(string Name, string Text, bool Hunger, Focus Focus, int Days, Cue? Cue = null);

    /// <summary>What was there, signs of hunger first because those say to eat, then what was there on the most days.</summary>
    private static List<Seen> Around(List<Moment> cravings)
    {
        var cues = cravings.SelectMany(m => (m.CheckIn.Cues ?? []).Distinct().Select(cue => (Cue: cue, m))).GroupBy(x => x.Cue)
            .Select(g => new Seen(CueText.Of(g.Key), WeeklyText.Around(g.Key), WeeklyText.MayBeHunger(g.Key), About(g.Key), Days(g.Select(x => x.m)), g.Key));
        var moods = cravings.Where(m => m.CheckIn.Mood is not (null or Mood.Calm)).GroupBy(m => m.CheckIn.Mood!.Value)
            .Select(g => new Seen(CueText.Of(g.Key), WeeklyText.Around(g.Key), Cues.Unclear(g.Key), new Focus(FocusKind.Feeling, Mood: g.Key), Days(g)));
        return [.. cues.Concat(moods).OrderByDescending(x => x.Hunger && x.Days >= Often).ThenByDescending(x => x.Days)];
    }

    private static Focus About(Cue cue) => new(cue switch
    {
        Cue.SeeingFood => FocusKind.SeeingFood,
        Cue.Tv => FocusKind.Screen,
        Cue.Social => FocusKind.Company,
        Cue.ClockTime => FocusKind.UsualTime,
        Cue.PoorSleep => FocusKind.Sleep,
        Cue.UpLate => FocusKind.UpLate,
        _ => FocusKind.EatEarlier
    });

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
