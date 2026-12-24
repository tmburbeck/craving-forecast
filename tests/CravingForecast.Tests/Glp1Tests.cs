using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

/// <summary>The optional GLP-1 mode: off until turned on, erased when turned off, and never mentioned on a lock screen.</summary>
public class Glp1Tests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 10, 30, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static CheckIn At(double daysFromStart, double weight = 1) => new(Start.AddDays(daysFromStart), 6, [], weight);

    // ---------- The rules ----------

    [Theory]
    [InlineData(GlpStage.Starting, "1")]
    [InlineData(GlpStage.Restarting, "1")]
    [InlineData(GlpStage.DoseChange, "0.25 1")]
    [InlineData(GlpStage.Stopped, "0.25 1")]
    [InlineData(GlpStage.Steady, "1 1")]
    [InlineData(GlpStage.Pausing, "1 1")]
    public void Each_stage_decides_how_much_older_check_ins_count(GlpStage stage, string weights) =>
        Assert.Equal(weights, string.Join(" ", GlpMode.Start(stage, Start).Weigh([At(-1), At(1)]).Select(c => c.Weight.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    [Fact]
    public void Later_changes_build_on_earlier_ones_and_keep_a_check_ins_own_weight()
    {
        var mode = GlpMode.Start(GlpStage.Starting, Start).MoveTo(GlpStage.Steady, Start.AddDays(30)).MoveTo(GlpStage.Stopped, Start.AddDays(60));
        Assert.Equal([0.5, 2], mode.Weigh([At(-1), At(10, 2), At(61, 2)]).Select(c => c.Weight));
    }

    [Fact]
    public void A_slip_corrected_within_the_hour_throws_nothing_away()
    {
        var mode = GlpMode.Start(GlpStage.Steady, Start).MoveTo(GlpStage.Starting, Start.AddDays(5)).MoveTo(GlpStage.Steady, Start.AddDays(5).AddMinutes(3));
        Assert.Equal(new GlpStageChange(Start, GlpStage.Steady), Assert.Single(mode.History));
        Assert.Single(mode.Weigh([At(-1)]));
        // The very first pick can be corrected too.
        Assert.Equal(GlpStage.Pausing, Assert.Single(GlpMode.Start(GlpStage.Starting, Start).MoveTo(GlpStage.Pausing, Start.AddMinutes(1)).History).Stage);
    }

    [Fact]
    public void Going_back_after_a_slip_is_not_another_dose_change()
    {
        var mode = GlpMode.Start(GlpStage.DoseChange, Start).MoveTo(GlpStage.Steady, Start.AddDays(5)).MoveTo(GlpStage.DoseChange, Start.AddDays(5).AddMinutes(2));
        Assert.Equal(Start, Assert.Single(mode.History).At);
        // Tapping a new dose twice keeps it.
        Assert.Equal(2, mode.MoveTo(GlpStage.DoseChange, Start.AddDays(28)).MoveTo(GlpStage.DoseChange, Start.AddDays(28).AddMinutes(1)).History.Count);
    }

    [Fact]
    public void A_new_start_sets_older_ratings_aside_and_counts_new_ones()
    {
        Dictionary<string, RuleStats> before = new() { ["slump"] = new(4, 1) }, now = new() { ["slump"] = new(5, 3), ["tv"] = new(1, 0) };
        var since = GlpMode.Start(GlpStage.Starting, Start, before).MoveTo(GlpStage.Steady, Start.AddDays(30), now).Since(now);
        Assert.Equal((new RuleStats(1, 2), new RuleStats(1, 0)), (since["slump"], since["tv"]));
        Assert.Same(now, GlpMode.Start(GlpStage.Steady, Start, before).Since(now));
    }

    [Theory]
    [InlineData(Comfort.HardToEat, true)]
    [InlineData(Comfort.Nauseous, true)]
    [InlineData(Comfort.TooFull, false)]
    public void A_hard_day_is_followed_up_the_next_day_at_any_stage(Comfort answer, bool ask) =>
        Assert.Equal(ask, GlpMode.Start(GlpStage.Steady, Start).Add(answer, Start).AskComfort(Start.AddDays(1), Utc));

    [Fact]
    public void Stopping_drops_the_comfort_answers() =>
        Assert.Empty(GlpMode.Start(GlpStage.Steady, Start).Add(Comfort.Nauseous, Start).MoveTo(GlpStage.Stopped, Start.AddDays(1)).Comfort);

    [Fact]
    public void Picking_the_same_stage_again_changes_nothing_except_for_another_dose()
    {
        Assert.Single(GlpMode.Start(GlpStage.Starting, Start).MoveTo(GlpStage.Starting, Start.AddDays(3)).History);
        Assert.Equal(2, GlpMode.Start(GlpStage.DoseChange, Start).MoveTo(GlpStage.DoseChange, Start.AddDays(28)).History.Count);
    }

    [Fact]
    public void Hunger_counts_as_quiet_until_four_weeks_after_stopping()
    {
        Assert.True(GlpMode.Start(GlpStage.Steady, Start).QuietHunger(Start.AddDays(300)));
        var stopped = GlpMode.Start(GlpStage.Stopped, Start);
        Assert.True(stopped.QuietHunger(Start.AddDays(27)));
        Assert.False(stopped.QuietHunger(Start.AddDays(28)));
    }

    [Theory]
    [InlineData(GlpStage.Starting, 1)]
    [InlineData(GlpStage.DoseChange, 1)]
    [InlineData(GlpStage.Steady, 7)]
    [InlineData(GlpStage.Pausing, 7)]
    public void How_eating_feels_is_asked_daily_while_things_change_and_weekly_after(GlpStage stage, int days)
    {
        var mode = GlpMode.Start(stage, Start);
        Assert.True(mode.AskComfort(Start, Utc));
        mode = mode.Add(Comfort.Passed, Start); // a skip counts as asked
        Assert.False(mode.AskComfort(Start.AddDays(days - 1), Utc));
        Assert.True(mode.AskComfort(Start.AddDays(days), Utc));
    }

    [Fact]
    public void Someone_who_stopped_is_asked_nothing_more()
    {
        var mode = GlpMode.Start(GlpStage.Stopped, Start);
        Assert.False(mode.AskComfort(Start.AddDays(90), Utc));
        Assert.False(mode.AskChange(Start.AddDays(90)));
    }

    [Fact]
    public void Has_anything_changed_comes_about_once_a_month()
    {
        var mode = GlpMode.Start(GlpStage.Steady, Start);
        Assert.False(mode.AskChange(Start.AddDays(29)));
        Assert.True(mode.AskChange(Start.AddDays(30)));
        Assert.False((mode with { AskedAt = Start.AddDays(30) }).AskChange(Start.AddDays(59)));
        Assert.True((mode with { AskedAt = Start.AddDays(30) }).AskChange(Start.AddDays(60)));
    }

    [Theory]
    [InlineData("HardToEat", false)]
    [InlineData("HardToEat HardToEat", true)]
    [InlineData("HardToEat Fine HardToEat", true)]
    [InlineData("Nauseous Nauseous", false)]
    [InlineData("Nauseous HardToEat Nauseous", true)]
    [InlineData("HardToEat HardToEat Fine Fine", false)]
    [InlineData("TooFull TooFull TooFull", false)]
    public void Trouble_eating_on_several_days_says_to_call(string days, bool call)
    {
        var mode = GlpMode.Start(GlpStage.Starting, Start);
        var answers = days.Split(' ').Select(Enum.Parse<Comfort>).ToList();
        for (var i = 0; i < answers.Count; i++) mode = mode.Add(answers[i], Start.AddDays(i));
        Assert.Equal(call, mode.WorthACall(Start.AddDays(answers.Count - 1), Utc));
    }

    [Fact]
    public void Two_answers_on_one_day_are_one_day_of_trouble_and_answers_are_dropped_after_two_weeks()
    {
        var mode = GlpMode.Start(GlpStage.Starting, Start).Add(Comfort.HardToEat, Start).Add(Comfort.HardToEat, Start.AddHours(2));
        Assert.False(mode.WorthACall(Start.AddHours(3), Utc));
        Assert.Single(mode.Add(Comfort.Fine, Start.AddDays(15)).Comfort);
    }

    // ---------- The server ----------

    private static async Task<HttpClient> SignedIn(PushApi api)
    {
        api.Clock.Now = Start;
        var c = api.CreateClient();
        (await c.PostAsJsonAsync("/api/auth/register", Account)).EnsureSuccessStatusCode();
        await SignIn(c);
        (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        return c;
    }

    private static readonly AuthRequest Account = new("glp@example.com", "correct horse battery");

    private static async Task SignIn(HttpClient c)
    {
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", Account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
    }

    private static async Task<AsksDto> Read(Task<HttpResponseMessage> call) =>
        (await (await call).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AsksDto>(Json))!;

    private static Task<AsksDto> Stage(HttpClient c, GlpStage s) => Read(c.PutAsJsonAsync("/api/me/glp", new GlpStageRequest(s), Json));

    private static async Task<UserState> Stored(PushApi api)
    {
        using var scope = api.Services.CreateScope();
        var id = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync()).Id;
        return (await scope.ServiceProvider.GetRequiredService<IUserStore>().GetAsync(id))!;
    }

    [Fact]
    public async Task It_is_off_until_turned_on_and_keeps_nothing_while_off()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        Assert.Null((await Read(c.GetAsync("/api/me/asks"))).Glp);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/me/glp/comfort", new ComfortRequest(Comfort.Nauseous), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync("/api/me/glp/meals", new MealHoursRequest([8]), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync("/api/me/glp/same", null)).StatusCode);
        Assert.Null((await Stored(api)).Glp);
    }

    [Fact]
    public async Task It_needs_no_other_permission_and_gives_none()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        var asks = await Stage(c, GlpStage.Starting);
        Assert.Null(asks.KeepAnswers);
        Assert.Equal(GlpStage.Starting, asks.Glp!.Stage);
        Assert.True(asks.Glp.AskComfort && asks.Glp.QuietHunger && asks.Glp.Relearning);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/me/hunger", new HungerRequest(PhysicalHunger.Yes), Json)).StatusCode);
        // Saying no to the other question leaves the mode on.
        Assert.NotNull((await Read(c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(false), Json))).Glp);
    }

    [Fact]
    public async Task Turning_it_off_erases_all_of_it_and_brings_the_old_forecast_back()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        for (var i = 0; i < 6; i++) (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(9, null, null), Json)).EnsureSuccessStatusCode();
        async Task<string> Hours() => JsonSerializer.Serialize((await c.GetFromJsonAsync<ForecastDto>("/api/me/forecast", Json))!.Hours);
        var before = await Hours();

        api.Clock.Now = Start.AddMinutes(5);
        await Stage(c, GlpStage.Starting);
        await Read(c.PostAsJsonAsync("/api/me/glp/comfort", new ComfortRequest(Comfort.TooFull), Json));
        Assert.Equal([8, 12], (await Read(c.PutAsJsonAsync("/api/me/glp/meals", new MealHoursRequest([12, 8, 12]), Json))).Glp!.MealHours);
        Assert.NotEqual(before, await Hours());

        Assert.Null((await Read(c.DeleteAsync("/api/me/glp"))).Glp);
        var after = await Stored(api);
        Assert.Null(after.Glp);
        Assert.Empty(after.MealsSent);
        Assert.Equal(6, after.CheckIns.Count);
        Assert.Equal(before, await Hours());
    }

    [Theory]
    [InlineData("/api/me/glp", "{\"stage\":99}")]
    [InlineData("/api/me/glp/meals", "{\"hours\":[24]}")]
    [InlineData("/api/me/glp/meals", "{\"hours\":null}")]
    [InlineData("/api/me/glp/meals", "{\"hours\":[1,2,3,4,5,6,7]}")]
    public async Task Nonsense_is_refused(string path, string body)
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Stage(c, GlpStage.Steady);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsync(path, new StringContent(body, System.Text.Encoding.UTF8, "application/json"))).StatusCode);
    }

    [Fact]
    public async Task Meal_reminders_go_out_once_at_the_hours_picked_and_stop_with_the_mode()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await c.PostAsJsonAsync("/api/me/push/subscriptions", new PushSubscriptionRequest("https://push.example/1", new PushKeys("p256dh-key", "auth-secret")), Json);
        await Stage(c, GlpStage.Steady);
        await Read(c.PutAsJsonAsync("/api/me/glp/meals", new MealHoursRequest([12]), Json));
        int Sent() => api.Push.Sent.Count(s => s.Message.Title == MealReminders.Title);

        api.Clock.Now = new(2026, 6, 1, 11, 58, 0, TimeSpan.Zero);
        await api.DispatchAsync();
        Assert.Equal(0, Sent());
        api.Clock.Now = new(2026, 6, 1, 12, 1, 0, TimeSpan.Zero);
        await api.DispatchAsync();
        await api.DispatchAsync();
        Assert.Equal(1, Sent());

        await SignIn(c);
        await Read(c.DeleteAsync("/api/me/glp"));
        api.Clock.Now = new(2026, 6, 2, 12, 1, 0, TimeSpan.Zero);
        await api.DispatchAsync();
        Assert.Equal(1, Sent());
    }

    [Fact]
    public async Task Craving_nudges_mention_the_last_meal_while_hunger_is_quiet_and_never_the_medicine()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        async Task<List<NudgeDto>> Nudges() => (await c.GetFromJsonAsync<List<NudgeDto>>("/api/me/nudges?days=2", Json))!;
        Assert.All(await Nudges(), n => Assert.DoesNotContain("since you ate", n.Body));
        await Stage(c, GlpStage.Steady);
        var quiet = await Nudges();
        Assert.NotEmpty(quiet);
        Assert.All(quiet, n =>
        {
            Assert.Contains("If you're hungry, eat. If it's been a while since you ate, eat then too.", n.Body);
            Assert.DoesNotMatch("(?i)glp|medicine", n.Title + n.Body);
        });
    }

    [Fact]
    public void Meal_reminders_are_offered_for_waking_hours_from_the_morning()
    {
        var day = CravingForecast.Core.Presentation.DayLandscape.Example with
        {
            Hours = [.. Enumerable.Range(0, 24).Select(h => new HourDto(h, .2, h is >= 1 and < 7 ? 0 : .2, 0, Trigger.Slump))]
        };
        Assert.Equal([.. Enumerable.Range(7, 17), 0], MealReminders.Choices(day));
    }
}
