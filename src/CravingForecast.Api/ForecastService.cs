using System.Security.Claims;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Api;

/// <summary>Glue between stored user state, the clock and the pure Core engine.</summary>
public sealed class ForecastService(TimeProvider clock, Premium premium)
{
    public DateTimeOffset Now => clock.GetUtcNow();

    public DateTimeOffset LocalNow(OnboardingProfile p) => TimeZoneInfo.ConvertTime(Now, p.TimeZone);

    public DateOnly Today(OnboardingProfile p) => DateOnly.FromDateTime(LocalNow(p).DateTime);

    public Forecast ForecastFor(UserState u, DateOnly date)
    {
        var checkIns = Moved.Fitting(u.CheckIns, u.Profile, u.HoursChangedAt);
        return ForecastEngine.Build(u.Profile, date, u.ContextFor(date), u.Glp?.Weigh(checkIns) ?? checkIns, u.Glp?.Since(u.RuleStats) ?? u.RuleStats);
    }

    public bool QuietHunger(UserState u) => u.Glp?.QuietHunger(Now) == true;

    /// <summary>Nudges still in the future for today and the following days, leaving out any that someone doesn't want.</summary>
    public IReadOnlyList<Nudge> UpcomingNudges(UserState u, int days)
    {
        var today = Today(u.Profile);
        return Enumerable.Range(0, Math.Clamp(days, 1, 7))
            .SelectMany(i => NudgePlanner.Plan(u.Profile, ForecastFor(u, today.AddDays(i)), QuietHunger(u)))
            .Where(n => n.SendAt > Now && u.Notifications.SendsHeadsUp(n.SendAt))
            .OrderBy(n => n.SendAt)
            .ToList();
    }

    /// <summary>When the next week's evening checkouts should send their notification, leaving out any that's already done.</summary>
    private IReadOnlyList<DateTimeOffset> UpcomingCheckouts(UserState u) =>
        [.. Enumerable.Range(-1, 8).Select(Today(u.Profile).AddDays) // a night shift's checkout for yesterday can still be ahead
            .Where(day => !u.Checkouts.Contains(UserState.Key(day)))
            .Select(day => Checkout.SendAt(u.Profile, day))
            .Where(at => at > Now && u.Notifications.SendsCheckout(at)).Take(7)];

    public AsksDto Asks(UserState u, ClaimsPrincipal user) =>
        premium.Has(u, user) && VestaNow(u) is var at ? Asks(u) with { Vesta = new(at.Time, VestaChats.For(at).Hello), Look = u.Look } : Asks(u);

    public bool HasPremium(UserState u, ClaimsPrincipal user) => premium.Has(u, user);

    /// <summary>What Vesta can draw on. Feelings and hunger signs are only here if someone let Salus keep them.</summary>
    /// <param name="during">The chat someone is already in, when the hour may have moved past it.</param>
    public VestaMoment VestaNow(UserState u, VestaTime? during = null)
    {
        var (now, today) = (LocalNow(u.Profile).DateTime, Today(u.Profile));
        var monday = WeeklyStory.Week(today).From.AddDays(7);
        return new(during ?? VestaChats.TimeAt(now.Hour), today, now.Hour, VestaChats.IsCold(now, u.Profile.TimeZone), QuietHunger(u),
            ForecastFor(u, today).Zones,
            u.ContextFor(today)?.Sleep,
            u.CheckIns.Where(c => c.Source == CheckInSource.User && c.Level >= 5 && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.At, u.Profile.TimeZone).DateTime) == today).MaxBy(c => c.At),
            [.. (u.Profile.GoTos?.Foods ?? []).Where(VestaFoods.CanOffer)],
            QuietHunger(u) ? null : u.Experiments.FirstOrDefault(e => e.Week == monday) is { } trying ? WeeklyText.Of(trying.Focus).Title : null);
    }

    private AsksDto Asks(UserState u)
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
        if (u.Consent?.Now is not true) return new(u.Consent?.Now, null, Again: u.Consent is { Now: null }, Glp: glp, Checkout: checkout, Evenings: evenings, Notifications: u.Notifications);
        var followUp = FollowUps.Due(u.Loops, Now) is { } loop ? new FollowUpDto(loop.Id, loop.Choice, Helping.OwnFor(loop.Choice, u.Profile.GoTos)) : null;
        return new(true, followUp, Glp: glp, Checkout: checkout, Evenings: evenings, Notifications: u.Notifications,
            Helping: Helping.For(u.Loops, u.Profile.GoTos, u.Profile.TimeZone, Now));
    }

    private WeekAnswers Answers(UserState u) => new(u.CheckIns, u.Contexts.Values, u.Hunger, u.Loops, u.Fullness, u.Experiments, QuietHunger(u));

    public StoryDto Week(UserState u) => WeeklyStory.For(Answers(u), u.Profile.TimeZone, Today(u.Profile));

    public void Try(UserState u, bool yes) => u.Experiments = WeeklyStory.Choose(Answers(u), u.Profile.TimeZone, Today(u.Profile), yes);

    public ForecastDto Dto(UserState u, DateOnly date)
    {
        var f = ForecastFor(u, date);
        var plan = NudgePlanner.Plan(u.Profile, f, QuietHunger(u));
        // Someone who's up past midnight has the rest of tonight on tomorrow's page.
        if (date == Today(u.Profile) && u.Profile.BedHourExtended > 24)
            plan = [.. plan, .. NudgePlanner.Plan(u.Profile, ForecastFor(u, date.AddDays(1)), QuietHunger(u)).Where(n => n.Zone.StartHour + 24 < u.Profile.BedHourExtended)];
        var next = plan.Where(n => n.SendAt > Now).MinBy(n => n.SendAt);
        return Map.Forecast(f, next) with { Sleep = u.ContextFor(date)?.Sleep, TimeZoneId = u.Profile.TimeZoneId };
    }

    public static AboutMeDto AboutMe(UserState u)
    {
        var p = u.Profile;
        return new(new(p.WakeHour, p.BedHour, p.Schedule, p.LargestMeal, p.Graze, p.Skip, [.. p.Triggers], p.CravingType, p.NudgeStyle, p.TimeZoneId),
            p.GoTos?.Foods ?? [], p.GoTos?.Activities ?? []);
    }
}
