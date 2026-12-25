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

    /// <summary>The same for a window in the dark, such as on a night shift, where daylight and lunch don't fit.</summary>
    private static readonly Dictionary<Trigger, string[]> AfterDark = new()
    {
        [Trigger.Slump] = ["A stretch or a little fresh air", "Something to eat, if your last meal feels like a while ago"],
        [Trigger.Sleep] = ["An easy meal you don't have to think about", "A quiet few minutes, or a rest if you can get one"]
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

    /// <summary>Two names say a time of day, which has to fit the hour: someone on a night shift may have their slump at 2 AM.</summary>
    private static string TitleFor(DangerZone z) => (z.Context, z.StartHour % 24) switch
    {
        (Trigger.Slump, < 12 or >= 18) => "Energy dip ahead",
        (Trigger.Late, >= 5 and < 17) => "Wind-down window ahead",
        _ => Titles[z.Context]
    };

    /// <param name="turn">Someone's own ideas take turns, so any number picks which of them comes first.</param>
    public static IReadOnlyList<string> TipsFor(OnboardingProfile p, Trigger ctx, int turn = 0, bool dark = false)
    {
        static string[] OwnFirst(IReadOnlyList<string>? own, string[] ideas, int turn) =>
            own is not { Count: > 0 } ? ideas : [.. own.Skip(turn % own.Count).Concat(own.Take(turn % own.Count)), .. ideas];

        var s = OwnFirst(p.GoTos?.Foods, Snacks[p.CravingType], turn);
        // After a long gap the answer is food, so nothing else goes in its place.
        var actions = dark && AfterDark.TryGetValue(ctx, out var late) ? late : Actions[ctx];
        var a = ctx == Trigger.Gap ? actions : OwnFirst(p.GoTos?.Activities, actions, turn);
        return p.NudgeStyle switch
        {
            NudgeStyle.Snack => [s[0], s[1], a[0]],
            NudgeStyle.Distract => [a[0], a[1], s[0]],
            _ => [s[0], a[0], a[1]]
        };
    }

    /// <summary>One nudge per zone, 30 minutes before it starts, in the user's time zone. None while they're usually asleep.</summary>
    /// <param name="quietHunger">For someone whose hunger may not speak up (see <see cref="GlpMode"/>). The words don't say why.</param>
    public static IReadOnlyList<Nudge> Plan(OnboardingProfile p, Forecast f, bool quietHunger = false)
    {
        var tz = p.TimeZone;
        return f.Zones.Where(z => p.IsAwake((z.StartHour + 23) % 24)).Select(z =>
        {
            var local = f.Date.ToDateTime(new TimeOnly(z.StartHour % 24, 0));
            if (z.StartHour >= 24) local = local.AddDays(1);
            var start = new DateTimeOffset(local, tz.GetUtcOffset(local));
            var tips = TipsFor(p, z.Context, f.Date.DayNumber + z.StartHour, dark: z.StartHour % 24 is < 7 or >= 18);
            return new Nudge(start - LeadTime, z, TitleFor(z),
                $"Your {z.Label} window starts in 30 minutes. If you're hungry, eat.{(quietHunger ? " If it's been a while since you ate, eat then too." : "")} One idea: {tips[0]}.", tips);
        }).ToList();
    }
}

public sealed record FeedbackResult(IReadOnlyDictionary<string, RuleStats> RuleStats, IReadOnlyList<CheckIn> NewCheckIns);

/// <summary>Which notifications someone wants, on every device, and until when they've asked for quiet. Meal reminders are chosen on their own.</summary>
public sealed record NotificationChoices(bool HeadsUps = true, bool Checkout = true, DateTimeOffset? PausedUntil = null)
{
    public static readonly TimeSpan Pause = TimeSpan.FromDays(1);

    public bool PausedAt(DateTimeOffset at) => at < PausedUntil;
    public bool SendsHeadsUp(DateTimeOffset at) => HeadsUps && !PausedAt(at);
    public bool SendsCheckout(DateTimeOffset at) => Checkout && !PausedAt(at);
}

/// <summary>
/// Turns an answer about one craving window into training data (see <see cref="Checkout"/>). Confirmations and misses update the trust of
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
        IReadOnlyDictionary<string, RuleStats> current)
    {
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
            checkIns.AddRange(zone.Hours.Select(h => new CheckIn(At(h), 7, [zone.Context], ConfirmWeight, CheckInSource.Feedback)));
        else
            checkIns.AddRange(zone.Hours.Select(h => new CheckIn(At(h), 2, [], MissWeight, CheckInSource.Feedback)));

        return new FeedbackResult(stats, checkIns);
    }
}
