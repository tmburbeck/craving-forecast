using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Api;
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

        var forecast = await client.GetFromJsonAsync<ForecastDto>("/api/me/forecast?date=2026-12-10", json);
        Assert.Equal("0 0 0 0 0 0 0 22 22 22 22 22 22 22 81 100 53 66 42 55 51 46 46 0", string.Join(" ", forecast!.Hours.OrderBy(h => h.Hour).Select(h => Math.Round(h.Risk * 100))));
    }
}
