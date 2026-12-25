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

/// <summary>Accounts saved by earlier versions keep loading, with the same check-ins and the same forecast.</summary>
public class SavedAccountTests
{
    /// <summary>A row as the December 2026 version saved it. Don't update it when the state gains fields: that's the point.</summary>
    private const string Saved = """
        {"id":"__ID__","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"},
         "checkIns":[{"at":"2026-12-02T15:10:00+00:00","level":8,"context":["Slump"],"weight":1,"source":"User"},{"at":"2026-12-03T21:00:00+00:00","level":3,"context":[],"weight":2,"source":"Feedback"}],
         "contexts":{"2026-12-10":{"date":"2026-12-10","sleep":"Poor","backToBackMeetings":true,"activity":null}},
         "ruleStats":{"slump":{"accurate":2,"missed":1}},"feedbackGiven":["2026-12-02@14"],"nudgesSent":[],"remindersSent":[],"checkInPromptsSent":[]}
        """;

    /// <summary>The parts the first version that kept answers added, before feelings and the evening question.</summary>
    [Fact]
    public void Answers_saved_before_feelings_were_asked_about_load_and_need_a_new_yes()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"},
             "checkIns":[{"at":"2026-12-24T15:10:00+00:00","level":6,"context":["Tv"],"weight":1,"source":"User"}],
             "consent":{"keep":true,"at":"2026-12-24T15:00:00+00:00"},
             "hunger":[{"at":"2026-12-24T15:05:00+00:00","answer":"NotSure"}],
             "loops":[{"id":"11111111-1111-1111-1111-111111111111","at":"2026-12-24T15:12:00+00:00","choice":"Waited","level":6,"after":"Weaker"}]}
            """;
        var state = JsonSerializer.Deserialize<UserState>(saved, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!;
        Assert.Equal((true, 1), (state.Consent!.Keep, state.Consent.Covers));
        Assert.Null(state.Consent.Now);
        Assert.Single(state.Hunger);
        Assert.Equal(FollowUpAnswer.Weaker, Assert.Single(state.Loops).After);
        Assert.Null(Assert.Single(state.CheckIns).Mood);
    }

    /// <summary>A yes from the version before the hunger and fullness scale.</summary>
    [Fact]
    public void A_yes_saved_before_the_fullness_scale_loads_and_needs_a_new_one()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"},
             "consent":{"keep":true,"at":"2026-12-24T15:00:00+00:00","covers":2},
             "hunger":[{"at":"2026-12-24T15:05:00+00:00","answer":"Yes"}],"nights":{"2026-12-24":"Noticed"}}
            """;
        var state = JsonSerializer.Deserialize<UserState>(saved, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!;
        Assert.Null(state.Consent!.Now);
        Assert.Single(state.Hunger);
        Assert.Single(state.Nights);
        Assert.Empty(state.Fullness);
    }

    /// <summary>The GLP-1 mode as its first version saved it.</summary>
    [Fact]
    public void The_first_GLP_1_mode_loads()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"},
             "glp":{"history":[{"at":"2026-12-24T15:00:00+00:00","stage":"Starting"},{"at":"2027-01-24T15:00:00+00:00","stage":"Steady"}],"mealHours":[8,12],"comfort":[{"at":"2027-01-24T15:00:00+00:00","answer":"TooFull"}],"askedAt":null},
             "mealsSent":["2027-01-24T12:00:00.0000000+00:00"]}
            """;
        var state = JsonSerializer.Deserialize<UserState>(saved, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!;
        Assert.Equal((GlpStage.Steady, 2), (state.Glp!.Stage, state.Glp.History.Count));
        Assert.Equal([8, 12], state.Glp.MealHours);
        Assert.Equal(Comfort.TooFull, Assert.Single(state.Glp.Comfort).Answer);
        Assert.Single(state.MealsSent);
    }

    /// <summary>The first version with changed answers, a new time zone, go-tos and notification choices.</summary>
    [Fact]
    public void The_first_account_made_someones_own_loads()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":16,"bedHour":8,"schedule":"Night","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"Europe/Paris","goTos":{"foods":["Leftover curry"],"activities":[]}},
             "checkIns":[{"at":"2026-12-24T15:10:00+00:00","level":6,"context":["Tv"],"weight":1,"source":"User","cues":null,"mood":null,"localHour":9}],
             "notifications":{"headsUps":true,"checkout":false,"pausedUntil":"2026-12-25T15:00:00+00:00"},"hoursChangedAt":"2026-12-24T15:00:00+00:00"}
            """;
        var state = JsonSerializer.Deserialize<UserState>(saved, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!;
        Assert.Equal((WorkSchedule.Night, "Leftover curry"), (state.Profile.Schedule, state.Profile.GoTos!.Foods.Single()));
        Assert.Equal(9, state.CheckIns.Single().HourIn(state.Profile.TimeZone));
        Assert.False(state.Notifications.Checkout);
        Assert.NotNull(state.Notifications.PausedUntil);
        Assert.NotNull(state.HoursChangedAt);
    }

    /// <summary>An account with Premium, as its first version saved it. Every account saved before it is a free one.</summary>
    [Fact]
    public void The_first_Premium_accounts_load()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"}__PREMIUM__}
            """;
        PremiumAccess? Load(string premium) => JsonSerializer.Deserialize<UserState>(saved.Replace("__PREMIUM__", premium), new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!.Premium;
        Assert.Null(Load(""));
        Assert.Equal(new PremiumAccess("tester"), Load(""","premium":{"source":"tester","until":null}"""));
        Assert.Equal(new PremiumAccess("apple", new(2027, 1, 24, 15, 0, 0, TimeSpan.Zero)), Load(""","premium":{"source":"apple","until":"2027-01-24T15:00:00+00:00"}"""));
    }

    /// <summary>An account wearing the ocean look, as its first version saved it. Every account saved before it wears the garden.</summary>
    [Fact]
    public void The_first_ocean_account_loads()
    {
        const string saved = """
            {"id":"22222222-2222-2222-2222-222222222222","profile":{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"}__LOOK__}
            """;
        SalusLook Load(string look) => JsonSerializer.Deserialize<UserState>(saved.Replace("__LOOK__", look), new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })!.Look;
        Assert.Equal(SalusLook.Garden, Load(""));
        Assert.Equal(SalusLook.Ocean, Load(",\"look\":\"Ocean\""));
    }

    [Fact]
    public async Task An_account_saved_by_the_previous_version_loads_with_everything_intact()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        using var api = new SalusApi();
        var client = api.CreateClient();
        var account = new AuthRequest("saved@example.com", "correct horse battery");
        (await client.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await client.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = (await db.Users.SingleAsync()).Id;
        db.States.Add(new StoredState { UserId = id, Json = Saved.Replace("__ID__", id.ToString()), UpdatedUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var state = await scope.ServiceProvider.GetRequiredService<IUserStore>().GetAsync(id);
        Assert.Equal([8, 3], state!.CheckIns.Select(c => c.Level));
        Assert.Equal(["2026-12-02@14"], state.FeedbackGiven);
        Assert.Null(state.Consent); // so they're asked before anything new is kept
        Assert.Empty(state.Hunger);
        Assert.Empty(state.Loops);
        Assert.Empty(state.Fullness);
        Assert.Empty(state.Nights);
        Assert.Null(state.Glp);
        Assert.All(state.CheckIns, c => { Assert.Null(c.Cues); Assert.Null(c.Mood); });

        var forecast = await client.GetFromJsonAsync<ForecastDto>("/api/me/forecast?date=2026-12-10", json);
        Assert.Equal("0 0 0 0 0 0 0 22 22 22 22 22 22 22 81 100 53 66 42 55 51 46 46 0", string.Join(" ", forecast!.Hours.OrderBy(h => h.Hour).Select(h => Math.Round(h.Risk * 100))));
    }
}
