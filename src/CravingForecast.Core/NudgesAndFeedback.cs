namespace CravingForecast.Core;

public sealed record Nudge(DateTimeOffset SendAt, DangerZone Zone, string Title, string Body, IReadOnlyList<string> Tips);

public static class NudgePlanner
{
    public static readonly TimeSpan LeadTime = TimeSpan.FromMinutes(30);

    // Ideas, never rules: no amounts, no limits, no food ranked above another, and nothing that puts off real hunger.
    // WordingTests checks every one of them.
    private static readonly Dictionary<CravingType, string[]> Snacks = new()
    {
        [CravingType.Sweet] = ["Yogurt with frozen berries", "Apple slices with peanut butter", "Dates or dried mango with nuts"],
        [CravingType.Salty] = ["Popcorn with any seasoning you like", "Crackers and cheese", "Edamame with sea salt"],
        [CravingType.Both] = ["Trail mix with a bit of everything", "Yogurt with granola", "Toast with your favorite topping"]
    };

    private static readonly Dictionary<Trigger, string[]> Actions = new()
    {
        [Trigger.Slump] = ["A few minutes of daylight or fresh air", "Something to eat, if lunch feels like a while ago"],
        [Trigger.Stress] = ["A few slow breaths before the next thing", "A quiet moment that's just for you"],
        [Trigger.Tv] = ["Something you really enjoy eating, if you want it", "Something for your hands: tea, a puzzle, some knitting"],
        [Trigger.Sleep] = ["An easy meal you don't have to think about", "A little daylight, or a rest if you can get one"],
        [Trigger.Bored] = ["A change of room or a step outside", "Music, a call, or something you've been meaning to start"],
        [Trigger.Gap] = ["Something to eat now, with no need to wait", "Something easy to eat within reach"],
        [Trigger.Social] = ["Whatever looks good to you, at your own pace", "A bite before you go, if you're already hungry"],
        [Trigger.Late] = ["A bedtime snack, if you're hungry", "Something restful: a shower, a book, the lights down low"]
    };

    private static readonly Dictionary<Trigger, string> Titles = new()
    {
        [Trigger.Slump] = "Afternoon slump ahead",
        [Trigger.Stress] = "Stress window coming up",
        [Trigger.Tv] = "Screen-time window ahead",
        [Trigger.Sleep] = "Short-sleep day: heads up",
        [Trigger.Bored] = "Boredom window ahead",
        [Trigger.Gap] = "Long gap coming: eat first",
        [Trigger.Social] = "Social eating window",
        [Trigger.Late] = "Late-evening window ahead"
    };

    public static IReadOnlyList<string> TipsFor(OnboardingProfile p, Trigger ctx)
    {
        var s = Snacks[p.CravingType];
        var a = Actions[ctx];
        return p.NudgeStyle switch
        {
            NudgeStyle.Snack => [s[0], s[1], a[0]],
            NudgeStyle.Distract => [a[0], a[1], s[0]],
            _ => [s[0], a[0], a[1]]
        };
    }

    /// <summary>One nudge per zone, 30 minutes before it starts, in the user's time zone.</summary>
    /// <param name="quietHunger">For someone whose hunger may not speak up (see <see cref="GlpMode"/>). The words don't say why.</param>
    public static IReadOnlyList<Nudge> Plan(OnboardingProfile p, Forecast f, bool quietHunger = false)
    {
        var tz = p.TimeZone;
        return f.Zones.Select(z =>
        {
            var local = f.Date.ToDateTime(new TimeOnly(z.StartHour % 24, 0));
            if (z.StartHour >= 24) local = local.AddDays(1);
            var start = new DateTimeOffset(local, tz.GetUtcOffset(local));
            var tips = TipsFor(p, z.Context);
            return new Nudge(start - LeadTime, z, Titles[z.Context],
                $"Your {z.Label} window starts in 30 minutes. If you're hungry, eat.{(quietHunger ? " If it's been a while since you ate, eat then too." : "")} One idea: {tips[0]}.", tips);
        }).ToList();
    }
}

/// <summary>A notification tied to one craving window, sent at a set time in the person's own time zone.</summary>
public sealed record ZonePrompt(DateTimeOffset SendAt, DangerZone Zone, string Title, string Body);

/// <summary>
/// A gentle "Was this accurate?" after each zone ends. The answers are what make the forecast personal,
/// and people answer far more often when asked while the afternoon is still fresh.
/// </summary>
public static class FeedbackReminders
{
    /// <summary>How long after a zone ends the reminder goes out.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(15);

    /// <summary>No reminders at or after this local hour; a late-night ping isn't worth it.</summary>
    public const int QuietFromHour = 23;

    /// <summary>One reminder per zone that can be rated today (it ends before midnight), skipping late-night ones.</summary>
    public static IReadOnlyList<ZonePrompt> Plan(OnboardingProfile p, Forecast f)
    {
        var tz = p.TimeZone;
        return f.Zones
            // Matches when Today starts offering "Was this accurate?": the hour after the zone's last hour.
            .Where(z => z.EndHour + 1 < 24)
            .Select(z =>
            {
                var local = f.Date.ToDateTime(new TimeOnly(z.EndHour + 1, 0)) + Delay;
                return (z, local);
            })
            .Where(x => x.local.Hour < QuietFromHour)
            .Select(x => new ZonePrompt(
                new DateTimeOffset(x.local, tz.GetUtcOffset(x.local)), x.z,
                $"How did {x.z.Label} go?",
                "Was Salus right about this one? One tap helps it learn your days."))
            .ToList();
    }
}

/// <summary>
/// A gentle "How are you doing?" halfway through a longer craving window, when the pull is strongest
/// and a check-in tells Salus the most. One-hour zones are skipped: the heads-up before and the
/// "Was this accurate?" after are already close together.
/// </summary>
public static class MidZoneCheckIns
{
    /// <summary>Zones shorter than this many hours get no mid-zone prompt.</summary>
    public const int MinHours = 2;

    public static IReadOnlyList<ZonePrompt> Plan(OnboardingProfile p, Forecast f, bool quietHunger = false)
    {
        var tz = p.TimeZone;
        return f.Zones
            .Where(z => z.StartHour < 24 && z.EndHour - z.StartHour + 1 >= MinHours)
            .Select(z =>
            {
                var hours = z.EndHour - z.StartHour + 1;
                var local = f.Date.ToDateTime(new TimeOnly(z.StartHour, 0)).AddMinutes(hours * 30);
                return (z, local);
            })
            .Where(x => x.local.Date == f.Date.ToDateTime(TimeOnly.MinValue) && x.local.Hour < FeedbackReminders.QuietFromHour)
            .Select(x => new ZonePrompt(
                new DateTimeOffset(x.local, tz.GetUtcOffset(x.local)), x.z,
                $"Halfway through {x.z.Label}",
                $"How are you doing? If you're hungry, eat.{(quietHunger ? " If it's been a while since you ate, eat then too." : "")} A quick check-in helps Salus learn this window."))
            .ToList();
    }
}

public sealed record FeedbackResult(IReadOnlyDictionary<string, RuleStats> RuleStats, IReadOnlyList<CheckIn> NewCheckIns);

/// <summary>
/// Turns "Was this accurate?" into training data. Confirmations and misses update the trust of
/// every rule that covered the zone, and also become weighted check-ins so the personal layer learns.
/// </summary>
public static class FeedbackProcessor
{
    public const double ConfirmWeight = 3, MissWeight = 2;

    public static FeedbackResult Apply(
        OnboardingProfile profile,
        Forecast forecast,
        DangerZone zone,
        FeedbackVerdict verdict,
        int? actualHour,
        IReadOnlyDictionary<string, RuleStats> current)
    {
        if (verdict == FeedbackVerdict.DifferentTime && actualHour is null)
            throw new ArgumentException("A different-time answer needs the hour the craving hit.", nameof(actualHour));

        var tz = profile.TimeZone;
        DateTimeOffset At(int hour)
        {
            var local = forecast.Date.ToDateTime(new TimeOnly(hour % 24, 30));
            return new DateTimeOffset(local, tz.GetUtcOffset(local));
        }

        var stats = new Dictionary<string, RuleStats>(current);
        var covering = forecast.Rules.Where(r => r.Window.Hours.Intersect(zone.Hours).Any()).Select(r => r.Window.Id);
        foreach (var id in covering)
        {
            var s = stats.GetValueOrDefault(id) ?? new RuleStats();
            stats[id] = verdict == FeedbackVerdict.Accurate ? s with { Accurate = s.Accurate + 1 } : s with { Missed = s.Missed + 1 };
        }

        var checkIns = new List<CheckIn>();
        if (verdict == FeedbackVerdict.Accurate)
        {
            checkIns.AddRange(zone.Hours.Select(h => new CheckIn(At(h), 7, [zone.Context], ConfirmWeight, CheckInSource.Feedback)));
        }
        else
        {
            checkIns.AddRange(zone.Hours.Select(h => new CheckIn(At(h), 2, [], MissWeight, CheckInSource.Feedback)));
            if (verdict == FeedbackVerdict.DifferentTime)
                checkIns.Add(new CheckIn(At(actualHour!.Value), 8, [zone.Context], ConfirmWeight, CheckInSource.Feedback));
        }

        return new FeedbackResult(stats, checkIns);
    }
}
