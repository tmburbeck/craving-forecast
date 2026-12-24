using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Tests;

/// <summary>The evening checkout: one broad look back that takes the place of a question after every craving window.</summary>
public class CheckoutTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump, Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static readonly DateOnly Day = new(2026, 6, 1); // PushApi's clock starts at midnight UTC on this day
    private static readonly Dictionary<string, RuleStats> NoStats = [];

    private static OnboardingProfile Profile(int bed = 23, string zone = "UTC") => new(7, bed, WorkSchedule.Office, MealTime.Dinner,
        GrazeDriver.Boredom, SkippedMeal.None, [Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, Day, zone);

    private static Forecast With(params (int Start, int End)[] zones) => new(Day, 1, "", 1, 0, [], [], [], [],
        [.. zones.Select(z => new DangerZone(z.Start, z.End, Trigger.Tv, 0.7, [.. Enumerable.Range(z.Start, z.End - z.Start + 1)]))]);

    private static DateTime At(int hour, int minute = 0) => Day.ToDateTime(TimeOnly.MinValue).AddHours(hour).AddMinutes(minute);

    private static async Task<HttpClient> SignIn(PushApi api, bool register = false)
    {
        var c = api.CreateClient();
        var account = new AuthRequest("ana@example.com", "correct horse battery");
        if (register) (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        return c;
    }

    private static async Task<ForecastDto> Setup(PushApi api)
    {
        var c = await SignIn(api, register: true);
        (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/api/me/push/subscriptions",
            new PushSubscriptionRequest("https://push.example.com/ana", new PushKeys("p256dh-key", "auth-secret")), Json)).EnsureSuccessStatusCode();
        return (await c.GetFromJsonAsync<ForecastDto>("/api/me/forecast", Json))!;
    }

    private static async Task<HttpClient> SignInAt(PushApi api, int hour, int minute = 0)
    {
        api.Clock.Now = new DateTimeOffset(At(hour, minute), TimeSpan.Zero);
        return await SignIn(api);
    }

    private static async Task<CheckoutDto?> Asked(HttpClient c) => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!.Checkout;

    private static Task<HttpResponseMessage> Send(HttpClient c, DateOnly day, List<DayPart>? parts, bool passed = false) =>
        c.PostAsJsonAsync("/api/me/checkout", new CheckoutRequest(day, parts, passed), Json);

    [Theory]
    [InlineData(23, 20, false)]
    [InlineData(23, 21, true)]
    [InlineData(23, 26, true)]  // still up at 2 AM: it's about the day that just ended
    [InlineData(23, 27, false)]
    [InlineData(1, 22, true)]   // a late bedtime doesn't push it into the night
    public void It_belongs_to_the_evening_and_the_day_that_is_ending(int bed, int hour, bool asked) =>
        Assert.Equal(asked ? Day : null, Checkout.DayFor(Profile(bed), At(hour)));

    [Theory]
    [InlineData(22, 21, 0)]
    [InlineData(23, 22, 0)]
    [InlineData(0, 22, 30)]
    [InlineData(1, 22, 30)]
    public void Its_notification_comes_while_it_is_asked_and_never_late(int bed, int hour, int minute)
    {
        var p = Profile(bed, "America/Los_Angeles");
        Assert.Equal(new DateTimeOffset(At(hour, minute), TimeSpan.FromHours(-7)), Checkout.SendAt(p, Day));
        Assert.Equal(Day, Checkout.DayFor(p, At(hour, minute)));
    }

    [Fact]
    public void It_offers_only_times_that_have_begun()
    {
        Assert.Equal([DayPart.Morning, DayPart.Afternoon, DayPart.Evening], Checkout.Parts(Profile(22), Day, At(20)));
        Assert.Equal([DayPart.Morning, DayPart.Afternoon, DayPart.Evening, DayPart.LateEvening, DayPart.Night], Checkout.Parts(Profile(1), Day, At(24, 10)));
    }

    [Fact]
    public void A_picked_time_confirms_its_window_and_an_unpicked_one_was_a_miss()
    {
        var r = Checkout.Apply(Profile(), With((9, 10), (14, 15)), [DayPart.Afternoon], new HashSet<int>(), At(21), NoStats);
        Assert.Equal([9, 14], r.Answered);
        Assert.All(r.NewCheckIns.Where(c => c.At.Hour < 12), c => Assert.Equal(2, c.Level));
        Assert.All(r.NewCheckIns.Where(c => c.At.Hour >= 12), c => Assert.Equal(7, c.Level));
        Assert.Equal(4, r.NewCheckIns.Count);
    }

    [Fact]
    public void A_window_that_can_still_come_is_never_called_a_miss()
    {
        Assert.Empty(Checkout.Apply(Profile(), With((21, 22)), [], new HashSet<int>(), At(21), NoStats).Answered);
        Assert.Equal([21], Checkout.Apply(Profile(), With((21, 22)), [DayPart.LateEvening], new HashSet<int>(), At(21), NoStats).Answered);
    }

    [Fact]
    public void Windows_already_rated_or_from_the_night_before_are_left_alone()
    {
        var r = Checkout.Apply(Profile(1), With((0, 0), (14, 15)), [], new HashSet<int> { 14 }, At(22), NoStats);
        Assert.Empty(r.Answered);
        Assert.Empty(r.NewCheckIns);
    }

    [Fact]
    public void A_time_with_no_window_is_a_broad_hint_for_each_of_its_waking_hours()
    {
        var r = Checkout.Apply(Profile(), With((14, 15)), [DayPart.Morning, DayPart.Afternoon], new HashSet<int>(), At(21), NoStats);
        var morning = r.NewCheckIns.Where(c => c.At.Hour < 12).ToList();
        Assert.Equal([7, 8, 9, 10, 11], morning.Select(c => c.At.Hour));
        Assert.All(morning, c => Assert.Equal((7, 1.0, CheckInSource.Feedback), (c.Level, c.Weight, c.Source)));
    }

    [Fact]
    public async Task It_is_asked_once_an_evening_without_any_permission_and_teaches_the_forecast()
    {
        using var api = new PushApi();
        var before = await Setup(api);
        Assert.Null(await Asked(await SignInAt(api, 15)));

        var c = await SignInAt(api, 21, 30);
        Assert.Equal(Day, (await Asked(c))!.Date);
        var after = await (await Send(c, Day, [])).Content.ReadFromJsonAsync<ForecastDto>(Json);
        Assert.Null(await Asked(c));
        Assert.True(after!.Rules.Sum(r => r.Trust) < before.Rules.Sum(r => r.Trust)); // hardly any cravings: the guesses lose trust

        // A second tap changes nothing.
        var again = await (await Send(c, Day, [DayPart.Afternoon])).Content.ReadFromJsonAsync<ForecastDto>(Json);
        Assert.Equal(after.Rules.Select(r => r.Trust), again!.Rules.Select(r => r.Trust));
    }

    [Fact]
    public async Task Skipping_teaches_nothing_and_ends_it_for_the_evening()
    {
        using var api = new PushApi();
        var before = await Setup(api);
        var c = await SignInAt(api, 21, 30);
        var after = await (await Send(c, Day, null, passed: true)).Content.ReadFromJsonAsync<ForecastDto>(Json);
        Assert.Null(await Asked(c));
        Assert.Equal(before.Rules.Select(r => r.Trust), after!.Rules.Select(r => r.Trust));
        Assert.All(after.Hours, h => Assert.Equal(0, h.OwnCount));
    }

    [Fact]
    public async Task A_phone_gets_a_week_of_evenings_to_schedule_without_the_ones_already_done()
    {
        using var api = new PushApi();
        await Setup(api);
        var c = await SignInAt(api, 21, 30);
        async Task<IReadOnlyList<DateTimeOffset>> Evenings() => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!.Evenings!;

        var before = await Evenings();
        Assert.Equal(Enumerable.Range(0, 7).Select(i => Checkout.SendAt(Profile(), Day.AddDays(i))), before);
        await Send(c, Day, null, passed: true);
        Assert.Equal(before.Skip(1), await Evenings());
    }

    [Fact]
    public async Task Other_days_and_unknown_times_are_refused()
    {
        using var api = new PushApi();
        await Setup(api);
        var c = await SignInAt(api, 21, 30);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, Day.AddDays(1), [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, Day.AddDays(-2), [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, Day, [(DayPart)9])).StatusCode);
        Assert.NotNull(await Asked(c));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_whole_day_sends_heads_ups_and_one_checkout_unless_it_is_done(bool done)
    {
        using var api = new PushApi();
        var forecast = await Setup(api);
        if (done) (await Send(await SignInAt(api, 21, 30), Day, [])).EnsureSuccessStatusCode();
        for (var at = At(done ? 21 : 5, 31); at < At(24); at = at.AddMinutes(10))
        {
            api.Clock.Now = new DateTimeOffset(at, TimeSpan.Zero);
            await api.DispatchAsync();
        }
        var sent = api.Push.Sent.Select(s => s.Message).ToList();
        Assert.All(sent, m => Assert.True(m.Tag.StartsWith("nudge-") || m.Tag.StartsWith("checkout-"), m.Tag));
        Assert.Equal(done ? 0 : 1, sent.Count(m => m.Tag.StartsWith("checkout-")));
        if (!done) Assert.Equal(forecast.Zones.Count, sent.Count(m => m.Tag.StartsWith("nudge-")));
    }
}
