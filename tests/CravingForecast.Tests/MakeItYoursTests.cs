using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

/// <summary>What someone can change after the quiz: their answers and hours, their time zone, their own ideas, and which notifications come.</summary>
public class MakeItYoursTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateOnly Day = new(2026, 6, 1); // PushApi's clock starts at midnight UTC on this day, a Monday
    private static readonly Dictionary<string, RuleStats> NoStats = [];

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump, Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static readonly OnboardingRequest NightShift = Quiz with { WakeHour = 16, BedHour = 8, Schedule = WorkSchedule.Night };

    private static OnboardingProfile Profile(int wake = 7, int bed = 23, string zone = "UTC") => new(wake, bed, WorkSchedule.Office, MealTime.Dinner,
        GrazeDriver.Boredom, SkippedMeal.None, [Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, Day, zone);

    private static async Task<HttpClient> SignIn(PushApi api, bool register = false, OnboardingRequest? quiz = null)
    {
        var c = api.CreateClient();
        var account = new AuthRequest("ana@example.com", "correct horse battery");
        if (register) (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        if (!register) return c;
        (await c.PostAsJsonAsync("/api/me/profile", quiz ?? Quiz, Json)).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/api/me/push/subscriptions",
            new PushSubscriptionRequest("https://push.example.com/ana", new PushKeys("p256dh-key", "auth-secret")), Json)).EnsureSuccessStatusCode();
        return c;
    }

    private static async Task<T> Put<T>(HttpClient c, string path, object body)
    {
        var res = await c.PutAsJsonAsync($"/api/me/{path}", body, Json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static Task<ForecastDto?> Forecast(HttpClient c) => c.GetFromJsonAsync<ForecastDto>("/api/me/forecast", Json);
    private static Task<List<NudgeDto>?> Nudges(HttpClient c) => c.GetFromJsonAsync<List<NudgeDto>>("/api/me/nudges?days=3", Json);

    private static async Task<UserState> State(PushApi api, Action<UserState>? change = null)
    {
        using var scope = api.Services.CreateScope();
        var id = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Single().Id;
        return (await scope.ServiceProvider.GetRequiredService<IUserStore>().UpdateAsync(id, u => { change?.Invoke(u); return u; }))!;
    }

    // ---------- Quiz answers ----------

    [Fact]
    public async Task Answers_can_be_read_and_changed_and_the_forecast_follows()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(8, [Trigger.Tv], null), Json)).EnsureSuccessStatusCode();
        var before = await State(api);

        var me = await c.GetFromJsonAsync<AboutMeDto>("/api/me/profile", Json);
        Assert.Equivalent(Quiz, me!.Answers, strict: true);

        var f = await Put<ForecastDto>(c, "profile", NightShift);
        Assert.Equal(0, f.Hours.Single(h => h.Hour == 12).Baseline); // asleep now
        Assert.True(f.Hours.Single(h => h.Hour == 3).Baseline > 0);
        Assert.Equivalent(NightShift, (await c.GetFromJsonAsync<AboutMeDto>("/api/me/profile", Json))!.Answers, strict: true);

        var after = await State(api);
        Assert.Equal(before.Profile.StartDate, after.Profile.StartDate); // it doesn't start learning over
        Assert.Single(after.CheckIns);
    }

    [Fact]
    public async Task An_answer_that_cannot_work_is_refused_and_nothing_changes()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        foreach (var bad in new[] { Quiz with { BedHour = 7 }, Quiz with { WakeHour = 24 }, Quiz with { TimeZoneId = "Mars/Base" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/profile", bad, Json)).StatusCode);
        Assert.Equivalent(Quiz, (await c.GetFromJsonAsync<AboutMeDto>("/api/me/profile", Json))!.Answers, strict: true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/me/profile")).StatusCode);
    }

    [Fact]
    public async Task New_hours_set_aside_only_what_was_learned_about_the_old_ones()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        await State(api, u =>
        {
            u.RuleStats = new() { ["slump"] = new(0, 5), ["weekend"] = new(3, 0) };
            u.Glp = GlpMode.Start(GlpStage.Starting, api.Clock.Now, u.RuleStats);
        });

        await Put<ForecastDto>(c, "profile", Quiz with { CravingType = CravingType.Salty }); // the same hours
        Assert.Equal(["slump", "weekend"], (await State(api)).RuleStats.Keys.Order());

        await Put<ForecastDto>(c, "profile", Quiz with { WakeHour = 9 });
        var state = await State(api);
        Assert.Equal(["weekend"], state.RuleStats.Keys); // the afternoon dip is two hours later now; weekends aren't
        Assert.Equal(["weekend"], state.Glp!.History[0].Ratings!.Keys);
    }

    [Fact]
    public void Old_check_ins_do_not_make_a_window_in_someones_new_sleep()
    {
        var changed = new DateTimeOffset(2026, 6, 10, 0, 0, 0, TimeSpan.Zero);
        var night = Profile(16, 8);
        CheckIn At(int day, int hour) => new(new DateTimeOffset(2026, 6, day, hour, 10, 0, TimeSpan.Zero), 9, []);
        CheckIn[] all = [At(5, 14), At(5, 20), At(12, 14)];
        Assert.Equal([all[1], all[2]], Moved.Fitting(all, night, changed)); // a new one at 2 PM still counts: they were up
        Assert.Equal(all, Moved.Fitting(all, night, null));
    }

    [Fact]
    public void The_quiz_reads_its_own_answers_back()
    {
        var (answers, triggers) = OnboardingQuiz.Read(NightShift);
        Assert.Equivalent(NightShift, OnboardingQuiz.BuildRequest(answers, triggers, "UTC"), strict: true);
        string Say(string key) => OnboardingQuiz.Say(OnboardingQuiz.Questions.Single(q => q.Key == key), answers, triggers);
        Assert.Equal(("4 PM", "8 AM", "Afternoon energy slump, Watching TV / scrolling"), (Say("wake"), Say("bed"), Say("triggers")));
        // Every hour can be picked exactly once, except going to bed at the hour of waking.
        foreach (var q in OnboardingQuiz.Questions.Where(q => q.Others is not null))
            Assert.Equal(Enumerable.Range(0, 24), q.Options.Concat(q.Others!).Select(o => (int)o.Value).Order());
        Assert.DoesNotContain(OnboardingQuiz.OthersFor(OnboardingQuiz.Questions[1], answers), o => o.Value.Equals(16));
    }

    // ---------- Up at night ----------

    [Fact]
    public void A_night_shift_day_runs_past_midnight()
    {
        var p = Profile(16, 8);
        Assert.Equal(32, p.BedHourExtended);
        Assert.Equal(37, Profile(20, 13).BedHourExtended);
        Assert.Equal([23, 24, 25, 26, 20], new[] { (7, 23), (7, 0), (9, 1), (10, 2), (5, 20) }.Select(h => Profile(h.Item1, h.Item2).BedHourExtended));

        DateTime At(int hour) => Day.ToDateTime(TimeOnly.MinValue).AddHours(hour);
        Assert.Null(Checkout.DayFor(p, At(22))); // the day has only begun
        Assert.Equal(Day, Checkout.DayFor(p, At(30))); // 6 AM the next morning
        Assert.Equal(new DateTimeOffset(At(31), TimeSpan.Zero), Checkout.SendAt(p, Day));
        Assert.Equal([DayPart.Afternoon, DayPart.Evening, DayPart.LateEvening, DayPart.Night, DayPart.Morning], Checkout.Parts(p, Day, At(31)));
    }

    [Fact]
    public void A_night_shift_checkout_settles_the_windows_after_midnight()
    {
        var f = new Forecast(Day, 1, "", 1, 0, [], [], [], [], [new DangerZone(2, 3, Trigger.Slump, .7, [2, 3]), new DangerZone(18, 18, Trigger.Tv, .7, [18])]);
        var r = Checkout.Apply(Profile(16, 8), f, [DayPart.Night], new HashSet<int>(), Day.ToDateTime(TimeOnly.MinValue).AddHours(31), NoStats);
        Assert.Equal([18, 2], r.Answered);
        Assert.Equal([2, 7, 7], r.NewCheckIns.Select(c => c.Level));
        Assert.Equal([18, 2, 3], r.NewCheckIns.Select(c => c.At.Hour));
    }

    [Fact]
    public async Task Someone_up_at_night_gets_nudges_and_the_checkout_in_their_own_day()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true, NightShift);
        var asleep = Enumerable.Range(8, 8).ToHashSet();
        for (var half = 0; half < 48 * 2; half++)
        {
            api.Clock.Now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(30 * half);
            var before = api.Push.Sent.Count;
            await api.DispatchAsync();
            if (asleep.Contains(api.Clock.Now.Hour)) Assert.Equal(before, api.Push.Sent.Count);
            if (api.Push.Sent.Skip(before).Any(s => s.Message.Title == CheckoutText.PushTitle)) Assert.Equal(7, api.Clock.Now.Hour);
        }
        Assert.Equal(2, api.Push.Sent.Count(s => s.Message.Title == CheckoutText.PushTitle));
        Assert.Contains(api.Push.Sent, s => s.Message.Title != CheckoutText.PushTitle);
        Assert.Equal(api.Push.Sent.Count, api.Push.Sent.Select(s => s.Message.Tag).Distinct().Count());
    }

    [Fact]
    public void Words_fit_the_hour_for_someone_up_at_night()
    {
        var night = Profile(16, 8) with { Triggers = [Trigger.Slump, Trigger.Late] };
        var f = ForecastEngine.Build(night, Day, null, [], NoStats);
        var words = f.Archetypes.Select(a => a.Archetype.Name).Concat(f.Rules.Select(r => r.Window.Name)).ToList();
        Assert.Contains("Mid-shift dip", words);
        Assert.DoesNotContain(words, w => w.Contains("Afternoon") || w.Contains("Late-evening"));

        var zone = new DangerZone(2, 3, Trigger.Slump, .7, [2, 3]);
        var nudge = NudgePlanner.Plan(night, f with { Zones = [zone] })[0];
        Assert.Equal("Energy dip ahead", nudge.Title);
        Assert.DoesNotContain(nudge.Tips, t => t.Contains("daylight") || t.Contains("lunch"));

        // At 10 PM the window at 2 AM is still to come.
        HourDto Hour(int h) => new(h, .2, night.IsAwake(h) ? .2 : 0, 0, Trigger.Slump);
        var dto = new ForecastDto(Day, 5, "", 0, 0, [], [], [], [new ZoneDto(2, 3, "", Trigger.Slump, .7)], [.. Enumerable.Range(0, 24).Select(Hour)], null);
        Assert.Equal("Your late-night window is next", OutlookBuilder.CardFor(dto, Day.ToDateTime(new TimeOnly(22, 0))).Title);
        Assert.Equal("Around 2 to 4\u00A0AM. An energy slump.", OutlookBuilder.CardFor(dto, Day.ToDateTime(new TimeOnly(22, 0))).When);
        Assert.Equal(16, SleepText.AskFromOn(dto)); // "How did you sleep?" waits until they've slept
        // Someone asleep at 2 AM isn't told about it.
        var early = dto with { Hours = [.. Enumerable.Range(0, 24).Select(h => Hour(h) with { Baseline = h is >= 7 and < 23 ? .2 : 0 })] };
        Assert.Equal("No more craving windows today", OutlookBuilder.CardFor(early, Day.ToDateTime(new TimeOnly(22, 0))).Title);
        Assert.Equal(4, SleepText.AskFromOn(early));
    }

    // ---------- Travel ----------

    [Fact]
    public async Task Habits_travel_with_someone_and_new_check_ins_use_the_new_clock()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        api.Clock.Now = new DateTimeOffset(2026, 6, 20, 15, 10, 0, TimeSpan.Zero);
        c = await SignIn(api);
        for (var i = 0; i < 6; i++) (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(9, [], null), Json)).EnsureSuccessStatusCode();
        double Own(ForecastDto f, int hour) => f.Hours.Single(h => h.Hour == hour).OwnCount;
        var home = await Forecast(c);
        Assert.Equal(("UTC", 6), (home!.TimeZoneId, Own(home, 15)));

        var tokyo = await Put<ForecastDto>(c, "time-zone", new TimeZoneRequest("Asia/Tokyo")); // 9 hours ahead: it's just past midnight there
        Assert.Equal(("Asia/Tokyo", new DateOnly(2026, 6, 21)), (tokyo.TimeZoneId, tokyo.Date));
        Assert.Equal((6, 0), (Own(tokyo, 15), Own(tokyo, 0)));

        await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(5, [], null), Json);
        var back = await Put<ForecastDto>(c, "time-zone", new TimeZoneRequest("UTC"));
        Assert.Equal((6, 1), (Own(back, 15), Own(back, 0))); // each stays at the hour it was where it happened
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/time-zone", new TimeZoneRequest("Nowhere"), Json)).StatusCode);
    }

    [Fact]
    public void An_account_follows_a_device_only_when_it_is_really_somewhere_else()
    {
        static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);
        Assert.Equal("Europe/Paris", TimeZones.MoveTo("America/Chicago", Zone("Europe/Paris")));
        Assert.Null(TimeZones.MoveTo("America/Chicago", Zone("America/Chicago")));
        Assert.Null(TimeZones.MoveTo(null, Zone("Europe/Paris"))); // a server from before this
        Assert.Null(TimeZones.MoveTo("America/Chicago", TimeZoneInfo.Utc)); // a browser that hides where it is
        Assert.False(TimeZones.ClockDiffers("Europe/Berlin", Zone("Europe/Paris"), DateTimeOffset.UtcNow));
        Assert.Contains("New York", AnswersText.NewZone("America/New_York"));
    }

    // ---------- Go-tos ----------

    [Fact]
    public async Task Go_tos_are_tidied_and_suggested_first()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        await Put<ForecastDto>(c, "go-tos", new GoTosRequest(["  Leftover   curry. ", "leftover curry", " "], ["Call my sister"]));
        var me = await c.GetFromJsonAsync<AboutMeDto>("/api/me/profile", Json);
        Assert.Equal(["Leftover curry"], me!.Foods);
        Assert.Equal(["Call my sister"], me.Activities);

        var nudges = await Nudges(c);
        Assert.NotEmpty(nudges!);
        Assert.All(nudges!, n => { Assert.Equal("Leftover curry", n.Tips[0]); Assert.EndsWith("One idea: Leftover curry.", n.Body); });

        await Put<ForecastDto>(c, "profile", Quiz with { WakeHour = 8 }); // changing the quiz keeps them
        Assert.Equal(["Leftover curry"], (await c.GetFromJsonAsync<AboutMeDto>("/api/me/profile", Json))!.Foods);

        await Put<ForecastDto>(c, "go-tos", new GoTosRequest([], null));
        Assert.Null((await State(api)).Profile.GoTos);

        foreach (var bad in new[] { new GoTosRequest([new string('x', GoTos.Longest + 1)], null), new GoTosRequest(null, [.. Enumerable.Range(0, GoTos.Most + 1).Select(i => $"Idea {i}")]) })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/me/go-tos", bad, Json)).StatusCode);
    }

    [Fact]
    public void Go_tos_take_turns_and_never_replace_food_after_a_long_gap()
    {
        var p = Profile() with { NudgeStyle = NudgeStyle.Distract, GoTos = new(["Soup", "Toast"], ["Run", "Knit"]) };
        Assert.Equal(["Run", "Knit", "Soup"], NudgePlanner.TipsFor(p, Trigger.Bored, 0));
        Assert.Equal(["Knit", "Run", "Toast"], NudgePlanner.TipsFor(p, Trigger.Bored, 1));
        for (var turn = 0; turn < 4; turn++)
            Assert.DoesNotContain(NudgePlanner.TipsFor(p, Trigger.Gap, turn), t => t is "Run" or "Knit");
    }

    // ---------- Which notifications ----------

    [Fact]
    public async Task Each_kind_of_notification_can_be_turned_off_on_its_own()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        Assert.Equal(new NotificationChoices(), (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!.Notifications);

        var asks = await Put<AsksDto>(c, "notifications", new NotificationsRequest(HeadsUps: false));
        Assert.Equal((false, true), (asks.Notifications!.HeadsUps, asks.Notifications.Checkout));
        Assert.NotEmpty(asks.Evenings!);
        Assert.Empty((await Nudges(c))!);
        await EveryHalfHour(api, 48);
        Assert.Equal([CheckoutText.PushTitle], api.Push.Sent.Select(s => s.Message.Title));

        c = await SignIn(api);
        asks = await Put<AsksDto>(c, "notifications", new NotificationsRequest(HeadsUps: true, Checkout: false));
        Assert.Empty(asks.Evenings!);
        Assert.NotEmpty((await Nudges(c))!);
        api.Push.Sent.Clear();
        await EveryHalfHour(api, 48);
        Assert.NotEmpty(api.Push.Sent);
        Assert.DoesNotContain(api.Push.Sent, s => s.Message.Title == CheckoutText.PushTitle);
    }

    [Fact]
    public async Task A_pause_lasts_a_day_and_ends_by_itself()
    {
        using var api = new PushApi();
        var c = await SignIn(api, register: true);
        var until = api.Clock.Now.AddDays(1);
        var asks = await Put<AsksDto>(c, "notifications", new NotificationsRequest(Paused: true));
        Assert.Equal(until, asks.Notifications!.PausedUntil);
        Assert.All(asks.Evenings!, at => Assert.True(at >= until));
        var nudges = await Nudges(c);
        Assert.NotEmpty(nudges!); // tomorrow's are ready, so a phone needn't be opened again
        Assert.All(nudges!, n => Assert.True(n.SendAt >= until));

        await EveryHalfHour(api, 48);
        Assert.Empty(api.Push.Sent);
        await EveryHalfHour(api, 48);
        Assert.NotEmpty(api.Push.Sent);

        c = await SignIn(api);
        await Put<AsksDto>(c, "notifications", new NotificationsRequest(Paused: true));
        Assert.Null((await Put<AsksDto>(c, "notifications", new NotificationsRequest(Paused: false))).Notifications!.PausedUntil);
    }

    private static async Task EveryHalfHour(PushApi api, int times)
    {
        for (var i = 0; i < times; i++, api.Clock.Now = api.Clock.Now.AddMinutes(30)) await api.DispatchAsync();
    }
}
