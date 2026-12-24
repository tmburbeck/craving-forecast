using CravingForecast.Core;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Api;

/// <summary>Glue between stored user state, the clock and the pure Core engine.</summary>
public sealed class ForecastService(TimeProvider clock)
{
    public DateTimeOffset Now => clock.GetUtcNow();

    public DateTimeOffset LocalNow(OnboardingProfile p) => TimeZoneInfo.ConvertTime(Now, p.TimeZone);

    public DateOnly Today(OnboardingProfile p) => DateOnly.FromDateTime(LocalNow(p).DateTime);

    public Forecast ForecastFor(UserState u, DateOnly date) =>
        ForecastEngine.Build(u.Profile, date, u.ContextFor(date), u.Glp?.Weigh(u.CheckIns) ?? u.CheckIns, u.Glp?.Since(u.RuleStats) ?? u.RuleStats);

    public bool QuietHunger(UserState u) => u.Glp?.QuietHunger(Now) == true;

    /// <summary>Nudges still in the future for today and the following days.</summary>
    public IReadOnlyList<Nudge> UpcomingNudges(UserState u, int days)
    {
        var today = Today(u.Profile);
        return Enumerable.Range(0, Math.Clamp(days, 1, 7))
            .SelectMany(i => NudgePlanner.Plan(u.Profile, ForecastFor(u, today.AddDays(i)), QuietHunger(u)))
            .Where(n => n.SendAt > Now)
            .OrderBy(n => n.SendAt)
            .ToList();
    }

    /// <summary>When the next week's evening checkouts should send their notification, leaving out any that's already done.</summary>
    private IReadOnlyList<DateTimeOffset> UpcomingCheckouts(UserState u) =>
        [.. Enumerable.Range(0, 7).Select(Today(u.Profile).AddDays)
            .Where(day => !u.Checkouts.Contains(UserState.Key(day)))
            .Select(day => Checkout.SendAt(u.Profile, day))
            .Where(at => at > Now)];

    /// <summary>Zones from today that have ended and haven't been rated yet.</summary>
    public IReadOnlyList<DangerZone> PendingFeedback(UserState u)
    {
        var today = Today(u.Profile);
        var localHour = LocalNow(u.Profile).Hour;
        return ForecastFor(u, today).Zones
            .Where(z => z.EndHour < 24 && z.EndHour + 1 <= localHour)
            .Where(z => !u.FeedbackGiven.Contains($"{UserState.Key(today)}@{z.StartHour}"))
            .ToList();
    }

    public AsksDto Asks(UserState u)
    {
        // The GLP-1 mode has its own permission: it exists only once someone turns it on.
        var glp = u.Glp is { } g
            ? new GlpDto(g.Stage, g.MealHours, g.AskComfort(Now, u.Profile.TimeZone), g.AskChange(Now), g.QuietHunger(Now), g.Relearning(Now), g.WorthACall(Now, u.Profile.TimeZone))
            : null;
        var now = LocalNow(u.Profile).DateTime;
        var checkout = Checkout.DayFor(u.Profile, now) is { } evening && !u.Checkouts.Contains(UserState.Key(evening))
            ? new CheckoutDto(evening, Checkout.Parts(u.Profile, evening, now))
            : null;
        var evenings = UpcomingCheckouts(u);
        if (u.Consent?.Now is not true) return new(u.Consent?.Now, null, Again: u.Consent is { Now: null }, Glp: glp, Checkout: checkout, Evenings: evenings);
        var night = NightQuestion.DayFor(u.Profile, now);
        var followUp = FollowUps.Due(u.Loops, Now) is { } loop ? new FollowUpDto(loop.Id, loop.Choice) : null;
        return new(true, followUp,
            night is { } day && !u.Nights.ContainsKey(UserState.Key(day)) ? day : null, Glp: glp,
            // One question about eating at a time: how a choice felt, or how eating feels with a medicine, comes first.
            Fullness: followUp is null && glp?.AskComfort != true ? FullnessQuestion.Due(u.Profile, u.Hunger, u.Fullness, Now) : null,
            Checkout: checkout, Evenings: evenings);
    }

    public ForecastDto Dto(UserState u, DateOnly date)
    {
        var f = ForecastFor(u, date);
        var next = NudgePlanner.Plan(u.Profile, f, QuietHunger(u)).Where(n => n.SendAt > Now).MinBy(n => n.SendAt);
        return Map.Forecast(f, next) with { Sleep = u.ContextFor(date)?.Sleep };
    }
}
