using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

/// <summary>"What's been helping": only what someone said themselves, never counted, and with eating among the answers.</summary>
public class HelpingTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 15, 0, 0, TimeSpan.Zero);

    private static CravingLoop Said(int daysAgo, LoopChoice choice, Help? help = null, string? own = null, int minutes = 0) =>
        new(Guid.NewGuid(), Now.AddDays(-daysAgo).AddMinutes(-minutes), choice, Helped: help, HelpedOwn: own);

    private static HelpingDto? For(GoTos? goTos, params CravingLoop[] loops) => Helping.For(loops, goTos, TimeZoneInfo.Utc, Now);

    [Fact]
    public void Nothing_shows_until_someone_says_what_helped() => Assert.Null(For(null, Said(1, LoopChoice.Ate), Said(2, LoopChoice.Waited)));

    [Fact]
    public void What_helped_on_more_days_comes_first_then_the_latest()
    {
        var list = For(null, Said(1, LoopChoice.Waited, Help.Rest), Said(1, LoopChoice.Waited, Help.Rest, minutes: 5), Said(3, LoopChoice.Skipped, Help.Time), Said(5, LoopChoice.Waited, Help.Time),
            Said(6, LoopChoice.Waited, Help.Eating), Said(2, LoopChoice.Ate, Help.NoRush))!;
        Assert.Equal(["A little time", "A rest", "Eating something"], list.Cravings);
        Assert.Equal(["Taking my time"], list.Eating);
    }

    [Fact]
    public void The_list_stays_short_and_lets_old_answers_go()
    {
        var list = For(null, [.. Helping.AnswersFor(LoopChoice.Waited).Select((h, i) => Said(i, LoopChoice.Waited, h))])!;
        Assert.Equal(Helping.Most, list.Cravings.Count);
        Assert.Null(For(null, Said(91, LoopChoice.Waited, Help.Time)));
    }

    [Fact]
    public void A_go_to_that_was_removed_leaves_the_list()
    {
        var loop = Said(1, LoopChoice.Waited, own: "a walk");
        Assert.Equal(["A walk"], For(new([], ["A walk"]), loop)!.Cravings);
        Assert.Null(For(new(["A walk"], []), loop));
        Assert.Null(For(null, loop));
    }

    [Fact]
    public void Eating_is_an_answer_and_nobody_is_asked_which_food()
    {
        Assert.Contains(Help.Eating, Helping.AnswersFor(LoopChoice.Waited));
        Assert.Contains(Help.Eating, Helping.AnswersFor(LoopChoice.Skipped));
        Assert.Empty(Helping.OwnFor(LoopChoice.Ate, new(["Toast"], ["A walk"])));
        Assert.DoesNotContain("Toast", Helping.OwnFor(LoopChoice.Waited, new(["Toast"], ["A walk"])));
    }

    [Fact]
    public void The_reminder_fits_the_choice_and_says_to_eat()
    {
        HelpingDto both = new(["TV with my sister", "A rest"], ["Taking my time"]);
        Assert.Equal("This has helped before: TV with my sister. If you're hungry, eat.", HelpText.Before(LoopChoice.Waited, both));
        Assert.Equal("This has felt good before: taking my time.", HelpText.Before(LoopChoice.Ate, both));
        Assert.Null(HelpText.Before(LoopChoice.Ate, both with { Eating = [] }));
        Assert.Null(HelpText.Before(LoopChoice.Skipped, null));
    }

    [Fact]
    public async Task The_answer_is_kept_once_shown_and_erased_with_the_rest()
    {
        using var api = new PushApi();
        api.Clock.Now = Now;
        var c = api.CreateClient();
        var account = new AuthRequest("ana@example.com", "correct horse battery");
        (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        (await c.PostAsJsonAsync("/api/me/profile", new OnboardingRequest(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
            SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, "UTC"), Json)).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync("/api/me/go-tos", new GoTosRequest(["Toast"], ["A walk"]), Json)).EnsureSuccessStatusCode();
        await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), Json);
        (await c.PostAsJsonAsync("/api/me/loops", new LoopRequest(LoopChoice.Waited, 6), Json)).EnsureSuccessStatusCode();
        api.Clock.Now += FollowUps.Delay;

        async Task<AsksDto> Asks() => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!;
        var ask = (await Asks()).FollowUp!;
        Assert.Equal(["A walk"], ask.Own);
        Task<HttpResponseMessage> Helped(HelpedRequest r, Guid? id = null) => c.PostAsJsonAsync($"/api/me/loops/{id ?? ask.LoopId}/helped", r, Json);

        Assert.Equal(HttpStatusCode.BadRequest, (await Helped(new(Help.Time))).StatusCode); // not before it went well
        (await c.PostAsJsonAsync($"/api/me/loops/{ask.LoopId}/follow-up", new FollowUpRequest(FollowUpAnswer.Weaker), Json)).EnsureSuccessStatusCode();
        foreach (var wrong in new HelpedRequest[] { new(), new(Help.NoRush), new((Help)99), new(Own: "Toast"), new(Own: "Something never added"), new(Help.Time, "A walk") })
            Assert.Equal(HttpStatusCode.BadRequest, (await Helped(wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Helped(new(Help.Time), Guid.NewGuid())).StatusCode);

        (await Helped(new(Own: "a walk"))).EnsureSuccessStatusCode();
        (await Helped(new(Help.Time))).EnsureSuccessStatusCode(); // a second tap changes nothing
        Assert.Equal(["A walk"], (await Asks()).Helping!.Cravings);

        await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(false), Json);
        Assert.Null((await Asks()).Helping);
        await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), Json);
        Assert.Null((await Asks()).Helping);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsJsonAsync($"/api/me/loops/{ask.LoopId}/helped", new HelpedRequest(Help.Time), Json)).StatusCode);
    }
}
