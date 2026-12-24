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

/// <summary>Hunger answers, feelings, choices after the wave, follow-ups and the evening question: kept only with permission, and never part of the forecast.</summary>
public class KeptAnswerTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly DateTimeOffset Start = new(2026, 6, 1, 15, 0, 0, TimeSpan.Zero);

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static async Task<HttpClient> SignedIn(PushApi api)
    {
        api.Clock.Now = Start;
        var c = api.CreateClient();
        var account = new AuthRequest("ana@example.com", "correct horse battery");
        (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        await SignIn(c);
        (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        return c;
    }

    /// <summary>Moving the clock forward hours also expires the one-hour token.</summary>
    private static async Task SignIn(HttpClient c)
    {
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", new AuthRequest("ana@example.com", "correct horse battery"))).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
    }

    private static async Task<AsksDto> Asks(HttpClient c) => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!;
    private static Task<HttpResponseMessage> Keep(HttpClient c, bool keep) => c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(keep), Json);
    private static Task<HttpResponseMessage> Hunger(HttpClient c, PhysicalHunger a) => c.PostAsJsonAsync("/api/me/hunger", new HungerRequest(a), Json);
    private static Task<HttpResponseMessage> Loop(HttpClient c, LoopChoice choice, int? level = null) => c.PostAsJsonAsync("/api/me/loops", new LoopRequest(choice, level), Json);
    private static Task<HttpResponseMessage> FollowUp(HttpClient c, Guid loop, FollowUpAnswer a) => c.PostAsJsonAsync($"/api/me/loops/{loop}/follow-up", new FollowUpRequest(a), Json);

    private static async Task<UserState> Stored(PushApi api)
    {
        using var scope = api.Services.CreateScope();
        var id = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync()).Id;
        return (await scope.ServiceProvider.GetRequiredService<IUserStore>().GetAsync(id))!;
    }

    [Fact]
    public async Task Nothing_is_kept_before_someone_agrees_or_after_they_say_no()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        Assert.Null((await Asks(c)).KeepAnswers);
        Assert.Equal(HttpStatusCode.Conflict, (await Hunger(c, PhysicalHunger.Yes)).StatusCode);

        (await Keep(c, false)).EnsureSuccessStatusCode();
        Assert.False((await Asks(c)).KeepAnswers);
        Assert.Equal(HttpStatusCode.Conflict, (await Hunger(c, PhysicalHunger.Yes)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Loop(c, LoopChoice.Ate)).StatusCode);

        var state = await Stored(api);
        Assert.Empty(state.Hunger);
        Assert.Empty(state.Loops);
        // The craving check-in itself never needed it.
        (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(5, null, null), Json)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Changing_your_mind_erases_the_answers_and_leaves_check_ins_alone()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Keep(c, true);
        (await Hunger(c, PhysicalHunger.NotSure)).EnsureSuccessStatusCode();
        (await Loop(c, LoopChoice.Waited, 6)).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(6, null, null), Json)).EnsureSuccessStatusCode();
        var kept = await Stored(api);
        Assert.Equal(PhysicalHunger.NotSure, Assert.Single(kept.Hunger).Answer);
        Assert.Equal((LoopChoice.Waited, 6), (Assert.Single(kept.Loops).Choice, kept.Loops[0].Level));

        (await Keep(c, false)).EnsureSuccessStatusCode();
        var after = await Stored(api);
        Assert.Empty(after.Hunger);
        Assert.Empty(after.Loops);
        Assert.Single(after.CheckIns);
        api.Clock.Now += FollowUps.Delay;
        Assert.Null((await Asks(c)).FollowUp);
    }

    [Theory]
    [InlineData(LoopChoice.Ate, FollowUpAnswer.Better, FollowUpAnswer.Weaker)]
    [InlineData(LoopChoice.Waited, FollowUpAnswer.Weaker, FollowUpAnswer.Better)]
    [InlineData(LoopChoice.Skipped, FollowUpAnswer.Passed, FollowUpAnswer.NotAsGood)]
    public async Task Every_choice_gets_one_follow_up_that_fits_it(LoopChoice choice, FollowUpAnswer fits, FollowUpAnswer doesNot)
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Keep(c, true);
        (await Loop(c, choice)).EnsureSuccessStatusCode();
        Assert.Null((await Asks(c)).FollowUp); // not straight away

        api.Clock.Now += FollowUps.Delay;
        var ask = (await Asks(c)).FollowUp;
        Assert.Equal(choice, ask!.Choice);
        Assert.Equal(HttpStatusCode.BadRequest, (await FollowUp(c, ask.LoopId, doesNot)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await FollowUp(c, Guid.NewGuid(), fits)).StatusCode);

        (await FollowUp(c, ask.LoopId, fits)).EnsureSuccessStatusCode();
        (await FollowUp(c, ask.LoopId, FollowUpAnswer.Same)).EnsureSuccessStatusCode(); // a second tap changes nothing
        Assert.Null((await Asks(c)).FollowUp);
        var loop = Assert.Single((await Stored(api)).Loops);
        Assert.Equal((fits, Start + FollowUps.Delay), (loop.After, loop.AfterAt));
    }

    [Fact]
    public async Task Values_that_are_not_answers_are_refused()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Keep(c, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await Hunger(c, (PhysicalHunger)9)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Loop(c, (LoopChoice)9)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Loop(c, LoopChoice.Ate, 11)).StatusCode);
        Assert.Empty((await Stored(api)).Loops);
    }

    [Fact]
    public async Task The_forecast_is_the_same_whatever_these_answers_say()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        var before = await c.GetStringAsync("/api/me/forecast");
        await Keep(c, true);
        (await Hunger(c, PhysicalHunger.Yes)).EnsureSuccessStatusCode();
        (await Loop(c, LoopChoice.Ate, 9)).EnsureSuccessStatusCode();
        (await Night(c, Day, NightAnswer.Noticed)).EnsureSuccessStatusCode();
        Assert.Equal(before, await c.GetStringAsync("/api/me/forecast"));
    }

    [Fact]
    public async Task These_endpoints_require_sign_in()
    {
        using var api = new PushApi();
        var c = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/me/asks")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Keep(c, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Hunger(c, PhysicalHunger.Yes)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Loop(c, LoopChoice.Ate)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Night(c, Day, NightAnswer.Noticed)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await FollowUp(c, Guid.NewGuid(), FollowUpAnswer.Same)).StatusCode);
    }

    private static Task<HttpResponseMessage> Night(HttpClient c, DateOnly day, NightAnswer a) => c.PostAsJsonAsync("/api/me/night", new NightRequest(day, a), Json);

    private static readonly DateOnly Day = new(2026, 6, 1);

    [Fact]
    public async Task Feelings_and_a_growling_stomach_are_kept_only_with_permission_and_erased_with_it()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        var checkIn = new CheckInRequest(6, [Trigger.Tv], null, [Cue.Tv, Cue.Growling], Mood.Lonely);
        (await c.PostAsJsonAsync("/api/me/checkins", checkIn, Json)).EnsureSuccessStatusCode();
        var without = Assert.Single((await Stored(api)).CheckIns);
        Assert.Null(without.Mood);
        Assert.Equal([Cue.Tv], without.Cues!);
        Assert.Equal((6, Trigger.Tv), (without.Level, Assert.Single(without.Context)));

        await Keep(c, true);
        (await c.PostAsJsonAsync("/api/me/checkins", checkIn, Json)).EnsureSuccessStatusCode();
        var with = (await Stored(api)).CheckIns[1];
        Assert.Equal(Mood.Lonely, with.Mood);
        Assert.Equal([Cue.Tv, Cue.Growling], with.Cues!);

        await Keep(c, false);
        var after = await Stored(api);
        Assert.Equal(2, after.CheckIns.Count);
        Assert.All(after.CheckIns, k => { Assert.Null(k.Mood); Assert.Equal([Cue.Tv], k.Cues!); });
    }

    [Fact]
    public async Task A_yes_to_the_shorter_list_is_asked_again_and_keeps_nothing_new_until_then()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Keep(c, true);
        (await Hunger(c, PhysicalHunger.No)).EnsureSuccessStatusCode();
        using (var scope = api.Services.CreateScope())
        {
            // as the version before saved it
            await scope.ServiceProvider.GetRequiredService<IUserStore>().UpdateAsync((await Stored(api)).Id, u => u.Consent = new AnswerConsent(true, Start));
        }

        var asks = await Asks(c);
        Assert.Null(asks.KeepAnswers);
        Assert.True(asks.Again);
        Assert.Equal(HttpStatusCode.Conflict, (await Hunger(c, PhysicalHunger.Yes)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Night(c, Day, NightAnswer.Noticed)).StatusCode);

        await Keep(c, true);
        Assert.Equal(PhysicalHunger.No, Assert.Single((await Stored(api)).Hunger).Answer);
        Assert.False((await Asks(c)).Again);
    }

    [Fact]
    public void A_no_to_the_shorter_list_stays_a_no() => Assert.False(new AnswerConsent(false, Start).Now);

    [Fact]
    public async Task The_evening_question_comes_once_and_is_erased_with_the_rest()
    {
        using var api = new PushApi();
        var c = await SignedIn(api);
        await Keep(c, true);
        Assert.Null((await Asks(c)).Night); // it's the afternoon

        api.Clock.Now = Start.AddHours(6);
        await SignIn(c);
        Assert.Equal(Day, (await Asks(c)).Night);
        Assert.Equal(HttpStatusCode.BadRequest, (await Night(c, Day.AddDays(1), NightAnswer.Noticed)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Night(c, Day.AddDays(-2), NightAnswer.Noticed)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Night(c, Day, (NightAnswer)9)).StatusCode);

        (await Night(c, Day, NightAnswer.DidntNotice)).EnsureSuccessStatusCode();
        (await Night(c, Day, NightAnswer.Noticed)).EnsureSuccessStatusCode(); // a second tap changes nothing
        Assert.Null((await Asks(c)).Night);
        Assert.Equal(NightAnswer.DidntNotice, Assert.Single((await Stored(api)).Nights).Value);

        await Keep(c, false);
        Assert.Empty((await Stored(api)).Nights);
        Assert.Null((await Asks(c)).Night);
    }

    [Theory]
    [InlineData(23, 1, 19, null)]
    [InlineData(23, 1, 20, 1)]
    [InlineData(23, 2, 2, 1)]    // still up after midnight: it's about the day that just ended
    [InlineData(23, 2, 7, null)] // awake again
    [InlineData(22, 2, 6, null)] // up early: yesterday is over
    [InlineData(1, 1, 21, null)]
    [InlineData(1, 1, 22, 1)]
    public void The_evening_question_belongs_to_the_day_that_is_ending(int bed, int date, int hour, int? asksAbout)
    {
        var profile = new OnboardingProfile(7, bed, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom, SkippedMeal.None,
            [], CravingType.Sweet, NudgeStyle.Mix, Day, "UTC");
        Assert.Equal(asksAbout, NightQuestion.DayFor(profile, new DateTime(2026, 6, date, hour, 0, 0))?.Day);
    }

    [Fact]
    public void Cues_feed_the_forecast_only_through_the_tags_it_already_had()
    {
        Assert.Equal([Trigger.Tv, Trigger.Gap, Trigger.Bored], Cues.Context([Cue.Tv, Cue.LongGap, Cue.SeeingFood, Cue.Growling], Mood.Bored, 15));
        Assert.Equal([Trigger.Slump], Cues.Context([Cue.LowEnergy], Mood.Lonely, 15));
        Assert.Empty(Cues.Context([Cue.LowEnergy], null, 21));
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(240, true)]
    [InlineData(241, false)]
    public void The_follow_up_waits_a_little_and_then_lets_go(int minutes, bool due) =>
        Assert.Equal(due, FollowUps.Due([new CravingLoop(Guid.NewGuid(), Start, LoopChoice.Ate)], Start.AddMinutes(minutes)) is not null);

    [Fact]
    public void Questions_never_pile_up()
    {
        CravingLoop older = new(Guid.NewGuid(), Start, LoopChoice.Ate), newer = new(Guid.NewGuid(), Start.AddHours(1), LoopChoice.Waited);
        Assert.Equal(newer, FollowUps.Due([older, newer], Start.AddHours(2)));
        Assert.Null(FollowUps.Due([older, newer with { After = FollowUpAnswer.Passed }], Start.AddHours(2)));
        Assert.Null(FollowUps.Due([older, newer], Start.AddMinutes(65))); // the older one isn't asked while the newer settles
        Assert.Null(FollowUps.Due([], Start));
    }
}
