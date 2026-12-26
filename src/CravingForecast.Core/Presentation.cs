using System.Globalization;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Core.Presentation;

// Wording and display rules shared by every front end (the MAUI app and the web app), so they can't drift apart.

public static class Notes
{
    /// <summary>The rule everything else follows. Shown wherever Salus asks about hunger or offers an idea.</summary>
    public const string Hunger = "Salus won't ask you to resist physical hunger. If you're hungry, eat.";

    /// <summary>What someone hears after saying they're hungry. It should feel like company, never an order.</summary>
    public const string Ready = "Sounds like your body's ready for some food.";

    /// <summary><see cref="Ready"/> as the only thing on a screen.</summary>
    public const string Enjoy = Ready + " Enjoy it.";

    public const string Whatever = "Have whatever sounds good.";
}

/// <summary>Today below the hills: one question at most, what's next, and the rest as single lines that open.</summary>
public static class TodayText
{
    public const string Explore = "Explore";
    public const string More = "More about today";
    public const string Tip = "Something good to know";
    public const string Fullness = "Hungry, full or in between?";
    public const string HeadsUps = "Heads-ups before cravings";
    public const string HeadsUpsBody = "One idea 30 minutes before each craving window, and one note in the evening.";
    public const string FromQuiz = "Today's hills come from your quiz. They take your shape as you check in.";
}

public static class TriggerLabels
{
    public static readonly IReadOnlyDictionary<Trigger, string> All = new Dictionary<Trigger, string>
    {
        [Trigger.Slump] = "Afternoon energy slump",
        [Trigger.Stress] = "Stressed after work",
        [Trigger.Tv] = "Watching TV / scrolling",
        [Trigger.Sleep] = "Slept poorly",
        [Trigger.Bored] = "Bored at home",
        [Trigger.Gap] = "Long gap since eating",
        [Trigger.Social] = "Social / eating out",
        [Trigger.Late] = "Late night, worn out"
    };

    public static string Of(Trigger trigger) => All[trigger];

    /// <summary>The same, where the words name a time of day that has to fit a window's hour. A night shift's slump isn't in the afternoon.</summary>
    public static string Of(ZoneDto z) => (z.Context, z.StartHour % 24) switch
    {
        (Trigger.Slump, < 12 or >= 18) => "An energy slump",
        (Trigger.Late, >= 5 and < 17) => "End of your day, worn out",
        _ => Of(z.Context)
    };
}

public enum RiskLevel { Calm, Watch, Danger }

public static class Risk
{
    /// <summary>Below this an hour reads as calm.</summary>
    public const double WatchThreshold = 0.35;

    /// <summary>Danger matches the engine's zone threshold, so a danger-coloured hour always belongs to a real zone.</summary>
    public static RiskLevel Level(double risk) =>
        risk >= ZoneDetector.Threshold ? RiskLevel.Danger : risk >= WatchThreshold ? RiskLevel.Watch : RiskLevel.Calm;
}

public static class TimeText
{
    /// <summary>"3 PM", "12 AM", with a non-breaking space so a headline never wraps between "3" and "PM".</summary>
    public static string Hour(int hour)
    {
        var h = ((hour % 24) + 24) % 24;
        return $"{(h % 12 == 0 ? 12 : h % 12)}\u00A0{(h < 12 ? "AM" : "PM")}";
    }

    /// <summary>"December 14–20", or "December 28 – January 3" across two months.</summary>
    public static string Days(DateOnly from, DateOnly to)
    {
        static string Day(DateOnly d) => d.ToString("MMMM d", CultureInfo.InvariantCulture);
        return from.Month == to.Month ? $"{Day(from)}–{to.Day}" : $"{Day(from)} – {Day(to)}";
    }

    /// <summary>"3p", "12a": for chart axes.</summary>
    public static string ShortHour(int hour)
    {
        var h = ((hour % 24) + 24) % 24;
        return $"{(h % 12 == 0 ? 12 : h % 12)}{(h < 12 ? "a" : "p")}";
    }

    /// <summary>"3 in the afternoon", "noon": for sentences.</summary>
    public static string Around(int hour)
    {
        var h = ((hour % 24) + 24) % 24;
        if (h == 0) return "midnight";
        if (h == 12) return "noon";
        return $"{h % 12}\u00A0{(h < 12 ? "in the morning" : h < 18 ? "in the afternoon" : h < 21 ? "in the evening" : "at night")}";
    }

    /// <summary>"3 to 5 PM", "11 AM to 1 PM".</summary>
    public static string Span(int from, int to)
    {
        string start = Hour(from), end = Hour(to);
        return $"{(start[^2..] == end[^2..] ? start[..^3] : start)} to {end}";
    }

    public static string Clock(DateTimeOffset time) => time.ToLocalTime().ToString("h:mm\u00A0tt");
}

/// <summary>The short reply on Today after someone answers a question there.</summary>
public static class Replies
{
    public static string Sleep(SleepQuality answer) =>
        answer == SleepQuality.Poor ? "Thanks. Cravings may feel stronger today, so go easy on yourself." : "Thanks. Forecast updated.";

    public const string Failed = "That didn't go through. Check your connection and try again.";
}

/// <summary>Sleep as a dot and a word, never hours. The words follow <see cref="SignalClassifier.Sleep"/>.</summary>
public static class SleepText
{
    /// <summary>Before this hour it's still last night for someone who's up, so "How did you sleep?" waits.</summary>
    public const int AskFrom = 4;

    /// <summary>When to ask, on the day of this forecast. Someone who's up through the night sleeps in the day, so theirs waits until they wake.</summary>
    public static int AskFromOn(ForecastDto f)
    {
        var awake = f.Hours.Where(h => h.Baseline > 0).Select(h => h.Hour).ToHashSet();
        if (!awake.Contains(AskFrom) || !awake.Contains(AskFrom - 1)) return AskFrom;
        return Enumerable.Range(AskFrom, 24 - AskFrom).Where(h => awake.Contains(h) && !awake.Contains(h - 1)).DefaultIfEmpty(AskFrom).First();
    }

    public const string NoAnswer = "no answer yet";
    public const string Why = "A panel of sleep researchers suggests seven hours or more a night for adults, and found six or fewer isn't enough. There's no need to work out the hours: your own sense of the night is fine.";
    public const string Kind = "A short night happens to everyone.";
    public const string SourceUrl = "https://pmc.ncbi.nlm.nih.gov/articles/PMC4434546/";

    public static readonly IReadOnlyList<SleepQuality> Answers = [SleepQuality.Good, SleepQuality.Ok, SleepQuality.Poor];

    public static string Of(SleepQuality sleep) => sleep switch { SleepQuality.Good => "Rested", SleepQuality.Ok => "A bit short", _ => "Short" };
}

/// <summary>The weather-style headline at the top of Today.</summary>
public sealed record Outlook(RiskLevel Now, bool InZone, string Status, string Headline, string Detail);

/// <summary>What someone can open on Today about what's coming; the headline already says it in brief. <c>Ideas</c> is empty when no heads-up is planned for that window.</summary>
/// <param name="Next">A window is still ahead, rather than here now or done for the day.</param>
public sealed record WindowCard(string Title, string When, IReadOnlyList<string> Ideas, string? Later, bool Next = false)
{
    /// <summary>The line that opens it, or null when the headline has said everything.</summary>
    /// <param name="fromQuiz">The hills still come from the quiz, which is worth saying somewhere.</param>
    public string? Line(bool fromQuiz) => Next ? Title : Later is not null || fromQuiz ? TodayText.More : null;
}

public static class OutlookBuilder
{
    /// <summary>A window past midnight may end on the 24+ scale (11 PM to 1 AM is 23 to 24) or on the clock (22 to 1).</summary>
    public static bool Covers(ZoneDto z, int hour) => z.StartHour <= z.EndHour
        ? hour >= z.StartHour && hour <= z.EndHour || hour + 24 >= z.StartHour && hour + 24 <= z.EndHour
        : hour >= z.StartHour || hour <= z.EndHour;

    /// <param name="localNow">The user's current local time; only its date and hour are used.</param>
    /// <param name="nudgesOn">Whether this device shows notifications, so nobody is told to expect one that can't arrive.</param>
    public static Outlook For(ForecastDto f, DateTime localNow, bool nudgesOn = false)
    {
        var isToday = f.Date == DateOnly.FromDateTime(localNow);
        var hour = localNow.Hour;
        var risk = isToday ? f.Hours.FirstOrDefault(h => h.Hour == hour)?.Risk ?? 0 : 0;

        if (Current(f, localNow) is { } current)
            return new Outlook(RiskLevel.Danger, true, "Right now · Craving window",
                $"Your {PartOfDay(current)} window",
                $"{TriggerLabels.Of(current)} tends to hit now, until about {TimeText.Hour(current.EndHour + 1)}. If you're hungry, eat.");

        var level = Risk.Level(risk) == RiskLevel.Calm ? RiskLevel.Calm : RiskLevel.Watch;
        var status = level == RiskLevel.Calm ? "Right now · Calm" : "Right now · Watch";
        if (Next(f, localNow) is not { } next)
            return new Outlook(level, false, status, "Quiet for the rest of today",
                "No craving windows left. Check in any time.");

        var nudge = nudgesOn && f.NextNudge is { } n && n.Zone.StartHour % 24 == next.StartHour % 24 ? $" A nudge is set for {TimeText.Clock(n.SendAt)}." : "";
        return new Outlook(level, false, status,
            $"{(level == RiskLevel.Calm ? "Quiet" : "Mostly quiet")} until about {TimeText.Hour(next.StartHour)}",
            $"Then your {PartOfDay(next)} window. {TriggerLabels.Of(next)} usually hits around then.{nudge}");
    }

    /// <summary>What Today says about another hour of the day, for someone looking ahead or back along the hills.</summary>
    public static (string Headline, string Detail) At(ForecastDto f, int hour)
    {
        var h = ((hour % 24) + 24) % 24;
        var around = TimeText.Around(h);
        if (f.Zones.FirstOrDefault(z => Covers(z, h)) is { } zone)
            return ($"Your {PartOfDay(zone)} window", $"{TriggerLabels.Of(zone)} often shows up around {around}. If you're hungry, eat.");
        return Risk.Level(f.Hours.FirstOrDefault(x => x.Hour == h)?.Risk ?? 0) == RiskLevel.Calm
            ? ("An easy stretch", $"Usually quiet around {around}.")
            : ("A little pull", $"You might notice something around {around}.");
    }

    public static WindowCard CardFor(ForecastDto f, DateTime localNow)
    {
        var later = Ahead(f, localNow).ToList();
        if (Current(f, localNow) is { } current)
            return new WindowCard($"You're in your {PartOfDay(current)} window", $"It usually eases around {TimeText.Hour(current.EndHour + 1)}.", [], Later(later));
        if (later.Count == 0)
            return new WindowCard(WithoutNudge(f, localNow), "Check in any time.", [], null);

        var next = later[0];
        var ideas = f.NextNudge is { } n && n.Zone.StartHour % 24 == next.StartHour % 24 ? n.Tips : [];
        return new WindowCard($"Your {PartOfDay(next)} window is next", $"Around {TimeText.Span(next.StartHour, next.EndHour + 1)}. {TriggerLabels.Of(next)}.", ideas, Later(later.Skip(1)), Next: true);
    }

    /// <summary>"afternoon", "evening"...: windows are named by the time of day, never by the person.</summary>
    public static string PartOfDay(ZoneDto z) => (z.StartHour % 24) switch
    {
        < 5 => "late-night",
        < 12 => "morning",
        < 17 => "afternoon",
        < 21 => "evening",
        _ => "late-evening"
    };

    private static ZoneDto? Current(ForecastDto f, DateTime localNow) =>
        f.Date == DateOnly.FromDateTime(localNow) ? f.Zones.FirstOrDefault(z => Covers(z, localNow.Hour)) : null;

    private static IEnumerable<ZoneDto> Ahead(ForecastDto f, DateTime localNow) =>
        f.Zones.Where(z => f.Date != DateOnly.FromDateTime(localNow) || z.StartHour > localNow.Hour)
            .Concat(Tonight(f, localNow)).OrderBy(z => z.StartHour);

    /// <summary>Later in the day, the windows past midnight that someone will still be up for, on the 24+ scale. Tomorrow's look much like today's.</summary>
    private static IEnumerable<ZoneDto> Tonight(ForecastDto f, DateTime localNow)
    {
        if (f.Date != DateOnly.FromDateTime(localNow) || localNow.Hour < 12) return [];
        var awake = f.Hours.Where(h => h.Baseline > 0).Select(h => h.Hour).ToHashSet();
        return f.Zones.Where(z => z.StartHour < 12 && Enumerable.Range(0, z.StartHour + 1).All(awake.Contains))
            .Select(z => z with { StartHour = z.StartHour + 24, EndHour = z.EndHour + 24 });
    }

    private static ZoneDto? Next(ForecastDto f, DateTime localNow) => Ahead(f, localNow).FirstOrDefault();

    private static string? Later(IEnumerable<ZoneDto> zones)
    {
        var texts = zones.Select(z => $"{PartOfDay(z)}, {TimeText.Span(z.StartHour, z.EndHour + 1)}").ToList();
        return texts.Count == 0 ? null : $"Later today: {string.Join("; ", texts)}.";
    }

    /// <summary>
    /// Title for Today when no nudge is left to send. A window can still be ahead: its nudge goes out 30 minutes before it starts.
    /// </summary>
    public static string WithoutNudge(ForecastDto f, DateTime localNow) =>
        f.Zones.Where(z => z.StartHour > localNow.Hour).MinBy(z => z.StartHour) is { } next ? $"Next craving window at {TimeText.Hour(next.StartHour)}"
        : f.Zones.Any(z => Covers(z, localNow.Hour)) ? "No more craving windows after this one"
        : "No more craving windows today";
}

/// <summary>
/// The forecast as a smooth line through the day, for drawing. Its hills are softened, so ask <see cref="OutlookBuilder"/>,
/// not this, whether an hour is inside a craving window.
/// </summary>
public sealed class DayCurve
{
    /// <summary>The picture starts here. Earlier hours belong to the night before.</summary>
    public const int FirstHour = 6;

    private readonly double[] _y;
    private readonly double[] _slope;

    public DayCurve(ForecastDto f)
    {
        var byHour = f.Hours.ToDictionary(h => h.Hour, h => h.Risk);
        // 6 AM to midnight, and later when cravings run past midnight.
        var count = 18;
        for (var i = 18; i < 24; i++)
            if (byHour.GetValueOrDefault((FirstHour + i) % 24) >= Risk.WatchThreshold) count = i + 1;

        var raw = Enumerable.Range(0, count).Select(i => Math.Clamp(byHour.GetValueOrDefault((FirstHour + i) % 24), 0, 1)).ToArray();
        _y = Soften(Soften(raw));

        // Flat at every top and dip and gently sloped between, so the line never overshoots the hours it passes through.
        _slope = new double[count];
        for (var i = 1; i < count - 1; i++)
        {
            double before = _y[i] - _y[i - 1], after = _y[i + 1] - _y[i];
            _slope[i] = before * after <= 0 ? 0 : Math.Sign(before) * Math.Min(Math.Abs(before + after) / 2, 3 * Math.Min(Math.Abs(before), Math.Abs(after)));
        }
    }

    /// <summary>Spreads each hour a little into its neighbors.</summary>
    private static double[] Soften(double[] y) =>
        y.Select((v, i) => (y[Math.Max(i - 1, 0)] + 2 * v + y[Math.Min(i + 1, y.Length - 1)]) / 4).ToArray();

    /// <summary>On a 24+ scale, so 1 AM tonight is 25.</summary>
    public int LastHour => FirstHour + _y.Length;

    /// <summary>Where a clock time sits in the picture. Times before 6 AM sit at its start.</summary>
    public double Place(double hour) => Math.Clamp(hour, FirstHour, LastHour);

    /// <summary>How far along the picture an hour is, 0 to 1.</summary>
    public double Along(double hour) => (Place(hour) - FirstHour) / _y.Length;

    /// <summary>The height of the line, 0 to 1. Each hour's value sits at its half-hour.</summary>
    public double Height(double hour)
    {
        var x = Math.Clamp(hour - FirstHour - 0.5, 0, _y.Length - 1);
        var i = Math.Min((int)x, _y.Length - 2);
        double t = x - i, t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * _y[i] + (t3 - 2 * t2 + t) * _slope[i] + (3 * t2 - 2 * t3) * _y[i + 1] + (t3 - t2) * _slope[i + 1];
    }
}

/// <summary>The hunger question's record, the choices after the wave and the follow-up that closes the loop.</summary>
public static class LoopText
{
    public const string AskTitle = "Can Salus remember your answers?";
    public const string AskBody = "Whether you're hungry, how hungry or full you feel, how you're feeling, what you choose after the wave, how it felt later, and what helped. Checking in works the same either way.";
    public const string AskSmall = "They're never sold or used for ads, and you can stop and erase them any time in Insights.";

    public const string AskAgain = "You said yes before, and the list has grown since. The newest part is how hungry or full you feel. Saying no also erases what Salus kept.";

    // Insights says what Salus keeps: with a yes to a shorter list, with a yes, and with a no.
    public const string KeptBefore = "Salus still has your earlier answers. The list has grown since, most recently with how hungry or full you feel, so it isn't keeping anything new until you decide.";
    public const string KeptOn = "Salus remembers whether you were hungry, how hungry or full you felt, how you were feeling, what you chose after the wave, how it felt later, and what helped.";
    public const string KeptOff = "Salus isn't keeping your hunger or fullness answers, how you're feeling, what you choose after the wave, how it felt later, or what helped. Stressed and bored are still saved as tags if you pick them.";

    public static readonly IReadOnlyDictionary<LoopChoice, string> Choices = new Dictionary<LoopChoice, string>
    {
        [LoopChoice.Ate] = "Eat it and enjoy it",
        [LoopChoice.Waited] = "Wait a little",
        [LoopChoice.Skipped] = "Not this time"
    };

    public static string Question(LoopChoice choice) => choice == LoopChoice.Ate
        ? "Compared with what you expected, how did it feel?"
        : "How's the craving now?";

    public static string Answer(FollowUpAnswer answer) => answer switch
    {
        FollowUpAnswer.Better => "Better",
        FollowUpAnswer.Same => "About the same",
        FollowUpAnswer.NotAsGood => "Not as good",
        FollowUpAnswer.NotSure => "Not sure",
        FollowUpAnswer.Stronger => "Stronger",
        FollowUpAnswer.Weaker => "Weaker",
        _ => "Skip"
    };

    /// <summary>The same thanks for every answer, so none sounds like the right one. A stronger craving may be hunger, so that one says to eat.</summary>
    public static string? Thanks(FollowUpAnswer answer) => answer switch
    {
        FollowUpAnswer.Passed => null,
        FollowUpAnswer.Stronger => "Noticed. Thanks. If you're hungry, eat.",
        _ => "Noticed. Thanks."
    };
}

/// <summary>What's been helping, in the person's own answers.</summary>
public static class HelpText
{
    public const string Title = "What's been helping";
    public const string Cravings = "When a craving came";
    public const string Eating = "When you ate";
    public const string Small = "From your own answers over the last three months. If you're hungry, eat.";
    public const string Optional = "Optional. Salus remembers it for your list in Insights.";

    public static string Question(LoopChoice choice) => choice == LoopChoice.Ate ? "What made it feel good?" : "What helped?";

    public static string Of(Help help) => help switch
    {
        Help.WhatIWanted => "Having what I really wanted",
        Help.NoRush => "Taking my time",
        Help.Company => "Good company",
        Help.InTime => "Eating before I was very hungry",
        Help.Time => "A little time",
        Help.Moving => "Moving or fresh air",
        Help.Talking => "Talking to someone",
        Help.Hobby => "Music, a book or a hobby",
        Help.Rest => "A rest",
        _ => "Eating something"
    };

    /// <summary>A reminder after the wave of what someone said before. Null when they haven't said anything that fits.</summary>
    public static string? Before(LoopChoice choice, HelpingDto? helping) => choice == LoopChoice.Ate
        ? helping?.Eating is [var good, ..] ? $"This has felt good before: {Lower(good)}." : null
        : helping?.Cravings is [var helped, ..] ? $"This has helped before: {Lower(helped)}. If you're hungry, eat." : null;

    private static string Lower(string text) => text.Length > 1 && char.IsUpper(text[0]) && !char.IsUpper(text[1]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;
}

public static class CueText
{
    public const string SoundsLikeHunger = "That can be hunger. If you're hungry, eat.";
    public const string LastAte = "When did you last eat?";

    public static string Of(Cue cue) => cue switch
    {
        Cue.SeeingFood => "Seeing or smelling food",
        Cue.Tv => "TV or scrolling",
        Cue.Social => "Other people",
        Cue.ClockTime => "The usual time",
        Cue.Growling => "Growling stomach",
        Cue.LowEnergy => "Low energy",
        Cue.LongGap => "A while since eating",
        Cue.PoorSleep => "Slept poorly",
        _ => "Up late"
    };

    public static string Of(Mood mood) => mood.ToString();
}

/// <summary>Changing the quiz answers later, and the time zone they're read in.</summary>
public static class AnswersText
{
    public const string Title = "Your quiz answers";
    public const string Lead = "Tap anything that has changed, such as your hours or your shift. What Salus has learned from your check-ins stays.";
    public const string Offer = "Has something changed, such as your hours or your shift?";
    public const string Save = "Save changes";
    public const string Saved = "Saved. Your forecast follows your new answers.";
    public const string SameHour = "Pick a bedtime that's different from when you wake up.";
    public const string PickOne = "Pick at least one.";

    /// <summary>The quiz question as a short name for a list.</summary>
    public static string Short(string key) => key switch
    {
        "wake" => "Wake up",
        "bed" => "Go to bed",
        "sched" => "Work",
        "meal" => "Largest meal",
        "graze" => "What brings on grazing",
        "skip" => "Meal you skip most",
        "triggers" => "When cravings show up",
        "type" => "What you reach for",
        _ => "What helps"
    };

    /// <summary>"Europe/Paris" becomes "Paris".</summary>
    public static string Place(string zoneId) => zoneId.Split('/')[^1].Replace('_', ' ');

    public static string NewZone(string zoneId) => zoneId.Contains('/')
        ? $"Salus now follows the time in {Place(zoneId)}. Your patterns came with you."
        : "Salus now follows the time where you are. Your patterns came with you.";
}

/// <summary>Someone's own foods and activities.</summary>
public static class GoToText
{
    public const string Title = "Your go-tos";
    public const string Lead = "Add foods and activities you enjoy. Salus suggests them first in its heads-ups, in your words. A few of each is plenty.";
    public const string Offer = "Foods and activities you enjoy, for Salus to suggest in its heads-ups.";
    public const string Foods = "Foods you enjoy";
    public const string FoodsExample = "Toast with peanut butter";
    public const string Activities = "Things you like to do";
    public const string ActivitiesExample = "A walk around the block";
    public const string AddYours = "Add your own ideas";
    public const string Privacy = "They can show on your lock screen, so leave out anything private.";
    public const string Full = "That's as many as Salus keeps here. Remove one to add another.";
}

/// <summary>Which notifications to send, on every device.</summary>
public static class ChoicesText
{
    public const string Title = "What Salus sends you";
    public const string HeadsUps = "Before craving windows";
    public const string Checkout = "Evening checkout";
    public const string Pause = "Pause for a day";
    public const string Resume = "Turn back on now";

    /// <summary>What to expect on a device where notifications are on. Null choices: the server hasn't said, so it's both.</summary>
    public static string Expect(NotificationChoices? c, DateTimeOffset now) => c switch
    {
        not null when c.PausedAt(now) => "Paused for now.",
        { HeadsUps: false, Checkout: false } => "Heads-ups and the evening note are both turned off.",
        { HeadsUps: false } => "You'll get one note in the evening.",
        { Checkout: false } => "You'll get a heads-up before each craving window.",
        _ => "You'll get a heads-up before each craving window and one note in the evening."
    };

    /// <param name="meals">Someone set meal reminders, which these choices don't touch.</param>
    public static string Describe(NotificationChoices c, DateTimeOffset now, bool meals = false)
    {
        var what = c.PausedAt(now) ? $"Paused until {(c.PausedUntil!.Value.ToLocalTime().Date == now.ToLocalTime().Date ? "" : "tomorrow at ")}{TimeText.Clock(c.PausedUntil.Value)}."
            : c is { HeadsUps: false, Checkout: false } ? "Both are off."
            : "These are the same on every device where notifications are on.";
        return meals ? $"{what} Your meal reminders keep their own times." : what;
    }
}

/// <summary>The words of the weekly look back. Every focus ends by saying to eat when hungry, and none asks anyone to eat less.</summary>
public static class WeeklyText
{
    public const string CardTitle = "Your week is ready";
    public const string CardLine = "A short look back, from your own answers.";
    public const string Open = "See your week";

    public const string OpeningTitle = "Your week";
    public const string OpeningLine = "A short look back, from your own answers.";

    public const string WhenTitle = "When cravings came";
    public const string Quiet = "Your answers showed little pull last week. Some weeks are like that.";
    public const string AnyTime = "They came at different times of day, with no clear pattern.";
    public const string Lighter = "The pull often felt lighter than the week before.";
    public const string Louder = "The pull often felt stronger than the week before. That happens, and it can mean you need more food or rest.";

    public const string AroundTitle = "What was around them";
    public const string SleepTitle = "Sleep made a difference";
    public const string ShortNights = "The pull was often stronger on days after a short night.";

    public const string WorkingTitle = "What's working";
    public const string HeardHunger = "You noticed when you were hungry. Listening to that is a real skill.";
    public const string EatingFeltGood = "Eating what you wanted often felt better than you expected.";
    public const string CravingEased = "When you gave a craving a moment, it often eased.";
    public const string Paused = "You paused with your cravings, then chose for yourself.";
    public const string Noticed = "You checked in with yourself, and that's what makes the forecast yours.";
    public const string LookedBack = "You looked back on your days, and that's what makes the forecast yours.";

    public const string FocusCaption = "One thing for this week";

    public static string Mostly(IReadOnlyList<DayPart> parts) => $"Mostly {string.Join(" and ", parts.Select(During))}.";

    private static string During(DayPart part) => part switch
    {
        DayPart.Morning => "in the morning",
        DayPart.Afternoon => "in the afternoon",
        DayPart.Evening => "in the evening",
        DayPart.LateEvening => "in the late evening",
        _ => "late at night"
    };

    public static bool MayBeHunger(Cue cue) => cue is Cue.Growling or Cue.LongGap or Cue.LowEnergy;

    public static string Around(Cue cue) => cue switch
    {
        Cue.Growling => "Your stomach was often growling. That can be hunger. If you're hungry, eat.",
        Cue.LongGap => "It had often been a while since you ate. That can be hunger. If you're hungry, eat.",
        Cue.LowEnergy => "Your energy was often low. That can be hunger. If you're hungry, eat.",
        Cue.SeeingFood => "Seeing or smelling food was often part of it.",
        Cue.Tv => "TV or scrolling was often part of it.",
        Cue.Social => "Other people were often there.",
        Cue.ClockTime => "They often came at a usual time.",
        Cue.PoorSleep => "You had often slept poorly.",
        _ => "You were often up late."
    };

    public static string Around(Mood mood) => mood switch
    {
        Mood.Irritable or Mood.Restless => $"You often felt {mood.ToString().ToLowerInvariant()}. That can be hunger. If you're hungry, eat.",
        _ => $"You often felt {mood.ToString().ToLowerInvariant()}."
    };

    /// <summary>The last slide's title and what to do.</summary>
    public static (string Title, string How) Of(Focus focus)
    {
        var then = focus.Part is { } part ? $" {During(part)}" : "";
        return focus.Kind switch
        {
            FocusKind.Quiet => ("Keep listening", "There's nothing to change. Check in when something comes up. If you're hungry, eat."),
            FocusKind.QuietHunger => ("Keep meals coming", GlpText.QuietHint),
            FocusKind.EatEarlier => ("Eat before the pull gets loud", $"Signs of hunger were often there. Try eating something you like a little earlier{then}. Any time you're hungry, eat."),
            FocusKind.Sleep => ("Go gently after a short night", "On those days, eat regular meals and rest where you can. If you're hungry, eat."),
            FocusKind.SeeingFood => ("Notice what catches your eye", "When food looks or smells good, ask whether you're hungry too. If you're hungry, eat."),
            FocusKind.Screen => ("Check in before the screen", "Before you settle in, ask whether you want a meal or a snack. If you're hungry, eat."),
            FocusKind.Company => ("Keep yourself in the picture", "With other people around, take a second to ask what you'd like. If you're hungry, eat."),
            FocusKind.UsualTime => ("Get curious about the usual time", "It may be a habit, or your body asking for food at the time it knows. If you're hungry, eat."),
            FocusKind.UpLate => ("Plan for the late hours", "Being up late can mean needing more food. Have something you like at hand. If you're hungry, eat."),
            FocusKind.Feeling => ("Give the feeling a name", $"When you feel {focus.Mood.ToString()!.ToLowerInvariant()}, say so to yourself first. A few slow breaths can help you hear what you need. If you're hungry, eat."),
            _ => ("Ask about hunger first", $"When the pull shows up{then}, ask whether your body wants food. If you're hungry, eat.")
        };
    }

    // Taking the last slide's idea on as an experiment
    public const string Try = "I'll try it";
    public const string Trying = "You're trying this. Your next story will say what changed.";
    public const string StopTrying = "Not this week";

    public static string CardTrying(string title) => $"You're trying: {title}.";

    // What changed after one
    public const string TriedTitle = "What you tried";
    public const string CameTheSame = "The pull showed up about as often as the week before. One week is short, and that's worth knowing too.";
    public const string CameMore = "The pull showed up more often than the week before. That's nobody's fault, and it may have nothing to do with what you tried. If you're hungry, eat.";
    public static string Chose(Focus focus) => $"You chose \u201C{Of(focus).Title}\u201D.";
    public static string CameLess(DayPart? part) =>
        $"The pull was quieter{(part is { } p ? $" {During(p)}" : "")} than the week before. What you tried may be part of that.";

    // Your hunger rhythm
    public const string RhythmTitle = "Your hunger rhythm";
    public const string CloudSizes = "The bigger the cloud, the more often it was there.";
    public const string AfterLongGaps = "Your cravings often followed a long gap without food. That's hunger, not a lack of willpower. If you're hungry, eat.";
    public const string HungryEvenings = "You often ended the day still hungry. Cravings can be your body asking for food it missed, not a lack of willpower. Eating more through the day may help. If you're hungry, eat.";
    public const string HungerSigns = "Your cravings often came with signs of hunger. That's your body asking for food, not a lack of willpower. If you're hungry, eat.";
    public const string VeryFullEvenings = "You often ended the day too full. That can happen after long gaps earlier on, so regular meals may feel better. There's nothing to make up for. If you're hungry, eat.";
}

/// <summary>The hunger and fullness scale. Words only, in order, with no answer better than another.</summary>
public static class FullnessText
{
    public const string Question = "How does your body feel right now?";

    public static readonly IReadOnlyList<BodyFeeling> Scale =
        [BodyFeeling.VeryHungry, BodyFeeling.Hungry, BodyFeeling.Neutral, BodyFeeling.ComfortablyFull, BodyFeeling.TooFull];

    public static string Lead(MealMoment moment) => moment switch
    {
        MealMoment.EndOfDay => "Last one for today. Any answer is fine.",
        _ => "Go by feel. Any answer is fine."
    };

    public static string Of(BodyFeeling feeling) => feeling switch
    {
        BodyFeeling.VeryHungry => "Very hungry",
        BodyFeeling.Hungry => "A little hungry",
        BodyFeeling.Neutral => "Neutral",
        BodyFeeling.ComfortablyFull => "Comfortably full",
        BodyFeeling.TooFull => "Too full",
        BodyFeeling.NotSure => "Not sure",
        _ => "Skip"
    };

    /// <param name="quiet">What to add when a medicine keeps hunger quiet (see <see cref="GlpText.QuietHint"/>), or null.</param>
    public static string? Reply(BodyFeeling feeling, string? quiet = null) => feeling switch
    {
        BodyFeeling.VeryHungry or BodyFeeling.Hungry => Notes.Enjoy,
        BodyFeeling.TooFull => "That happens, and it passes. There's nothing to make up for.",
        BodyFeeling.Passed => null,
        BodyFeeling.ComfortablyFull => "Noticed. Thanks.",
        _ when quiet is not null => quiet,
        BodyFeeling.NotSure => "Not sure is fine. If it's been a while since you ate, eating is a good answer.",
        _ => "Noticed. Thanks."
    };
}

/// <summary>The evening checkout. Broad on purpose: a time of day, never an hour or an amount.</summary>
public static class CheckoutText
{
    public const string Question = "When did cravings show up today?";
    public const string Lead = "A broad look back. Tap any that fit.";
    public const string None = "Hardly any";
    public const string Done = "Done";
    public const string Skip = "Not tonight";
    public const string PushTitle = "How was today?";
    public const string PushBody = "When cravings showed up, and how your body feels now. A few taps, or skip it.";

    public static string Of(DayPart part) => part switch
    {
        DayPart.Morning => "Morning",
        DayPart.Afternoon => "Afternoon",
        DayPart.Evening => "Evening",
        DayPart.LateEvening => "Late evening",
        _ => "After midnight"
    };
}

/// <summary>How strong a craving is, in words. Each word covers two of the ten levels that are saved.</summary>
public static class CheckInScale
{
    /// <summary>Set this to true to show the 1–10 number inside the web app's flower again. What gets saved is the same either way.</summary>
    public static bool ShowNumbers => false;

    private static readonly string[] Words =
        ["Pick a number", "Barely there", "Barely there", "Just noticeable", "Just noticeable", "A steady pull", "A steady pull", "Strong", "Strong", "Hard to ignore", "Hard to ignore"];

    public static string Word(int level) => Words[Math.Clamp(level, 0, 10)];

    public static RiskLevel Level(int level) => level >= 7 ? RiskLevel.Danger : level >= 4 ? RiskLevel.Watch : RiskLevel.Calm;
}

public sealed record QuizOption(object Value, string Label);

/// <param name="Others">Less common answers, behind "Another time", so the usual ones stay a short list.</param>
public sealed record QuizQuestion(string Key, string Text, IReadOnlyList<QuizOption> Options, bool Multi = false, IReadOnlyList<QuizOption>? Others = null);

/// <summary>Layer 1: the nine-question quiz that matches the user to archetypes.</summary>
public static class OnboardingQuiz
{
    public static readonly IReadOnlyList<QuizQuestion> Questions =
    [
        new("wake", "When do you usually wake up?", Opts((5, "5 AM"), (6, "6 AM"), (7, "7 AM"), (8, "8 AM"), (9, "9 AM")), Others: Hours(10, 28)),
        new("bed", "When do you usually go to bed?", Opts((21, "9 PM"), (22, "10 PM"), (23, "11 PM"), (0, "Midnight"), (1, "1 AM")), Others: Hours(2, 20)),
        new("sched", "What is your typical work schedule?", Opts((WorkSchedule.Office, "9–5, on-site"), (WorkSchedule.Early, "Early shift, done by 3"), (WorkSchedule.Evening, "Evening shift"), (WorkSchedule.Night, "Night shift, done in the morning"), (WorkSchedule.Remote, "Remote or flexible"), (WorkSchedule.Rotating, "Rotating or irregular"))),
        new("meal", "When do you usually eat your largest meal?", Opts((MealTime.Breakfast, "Breakfast"), (MealTime.Lunch, "Lunch"), (MealTime.Dinner, "Dinner"), (MealTime.Late, "Late at night"))),
        new("graze", "Do you tend to graze? What drives it?", Opts((GrazeDriver.Boredom, "Boredom"), (GrazeDriver.Stress, "Stress"), (GrazeDriver.Fatigue, "Late-night fatigue"), (GrazeDriver.None, "I don't really graze"))),
        new("skip", "Which meal do you skip most often?", Opts((SkippedMeal.Breakfast, "Breakfast"), (SkippedMeal.Lunch, "Lunch"), (SkippedMeal.None, "I rarely skip"))),
        new("triggers", "When do cravings usually get you?", TriggerLabels.All.Select(t => new QuizOption(t.Key, t.Value)).ToList(), Multi: true),
        new("type", "What do you usually reach for?", Opts((CravingType.Sweet, "Sweet"), (CravingType.Salty, "Salty or crunchy"), (CravingType.Both, "Anything, honestly"))),
        new("style", "What helps you more in the moment?", Opts((NudgeStyle.Snack, "A snack ready to go"), (NudgeStyle.Distract, "Something else to do"), (NudgeStyle.Mix, "A mix of both")))
    ];

    private static IReadOnlyList<QuizOption> Opts(params (object Value, string Label)[] options) =>
        options.Select(o => new QuizOption(o.Value, o.Label)).ToList();

    public const string Another = "Another time";

    private static IReadOnlyList<QuizOption> Hours(int from, int to) =>
        [.. Enumerable.Range(from, to - from + 1).Select(h => new QuizOption(h % 24, TimeText.Hour(h).Replace('\u00A0', ' ')))];

    /// <summary>The answers to choose from. Nobody goes to bed at the hour they get up.</summary>
    public static IReadOnlyList<QuizOption> OthersFor(QuizQuestion q, IReadOnlyDictionary<string, object> answers) =>
        [.. (q.Others ?? []).Where(o => q.Key != "bed" || !answers.TryGetValue("wake", out var wake) || !wake.Equals(o.Value))];

    /// <summary>Saved answers, the way the quiz holds them, so they can be changed one at a time.</summary>
    public static (Dictionary<string, object> Answers, HashSet<Trigger> Triggers) Read(OnboardingRequest saved) => (new()
    {
        ["wake"] = saved.WakeHour, ["bed"] = saved.BedHour, ["sched"] = saved.Schedule, ["meal"] = saved.LargestMeal,
        ["graze"] = saved.Graze, ["skip"] = saved.Skip, ["type"] = saved.CravingType, ["style"] = saved.NudgeStyle
    }, [.. saved.Triggers ?? []]);

    /// <summary>What someone answered, in the quiz's own words.</summary>
    public static string Say(QuizQuestion q, IReadOnlyDictionary<string, object> answers, IReadOnlySet<Trigger> triggers) =>
        q.Multi ? string.Join(", ", q.Options.Where(o => triggers.Contains((Trigger)o.Value)).Select(o => o.Label))
        : q.Options.Concat(q.Others ?? []).FirstOrDefault(o => o.Value.Equals(answers[q.Key]))?.Label ?? "";

    /// <summary>Turns the answers (one value per single-choice question) and the picked triggers into the API request.</summary>
    public static OnboardingRequest BuildRequest(IReadOnlyDictionary<string, object> answers, IEnumerable<Trigger> triggers, string timeZoneId) => new(
        (int)answers["wake"], (int)answers["bed"], (WorkSchedule)answers["sched"], (MealTime)answers["meal"],
        (GrazeDriver)answers["graze"], (SkippedMeal)answers["skip"], [.. triggers],
        (CravingType)answers["type"], (NudgeStyle)answers["style"], timeZoneId);
}
