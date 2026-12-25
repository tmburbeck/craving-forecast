using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

/// <summary>The looks: the garden for everyone, the ocean with Premium, and the same day drawn in both.</summary>
public class LookTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump, Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static async Task<HttpClient> SignIn(PushApi api)
    {
        var c = api.CreateClient();
        var account = new AuthRequest("ana@example.com", "correct horse battery");
        (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        return c;
    }

    private static async Task Give(PushApi api, PremiumAccess? premium)
    {
        using var scope = api.Services.CreateScope();
        var id = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Single().Id;
        await scope.ServiceProvider.GetRequiredService<IUserStore>().UpdateAsync(id, u => { u.Premium = premium; return true; });
    }

    private static async Task<SalusLook?> Worn(HttpClient c) => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!.Look;

    private static Task<HttpResponseMessage> Pick(HttpClient c, SalusLook look) => c.PutAsJsonAsync("/api/me/look", new LookRequest(look), Json);

    [Fact]
    public async Task A_free_account_has_the_garden_and_is_refused_the_ocean()
    {
        using var api = new PushApi();
        var c = await SignIn(api);
        Assert.Null(await Worn(c));
        Assert.Equal(HttpStatusCode.Forbidden, (await Pick(c, SalusLook.Ocean)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Pick(api.CreateClient(), SalusLook.Ocean)).StatusCode);
    }

    [Fact]
    public async Task Premium_picks_a_look_that_waits_if_Premium_ends()
    {
        using var api = new PushApi();
        var c = await SignIn(api);
        await Give(api, new("tester"));
        Assert.Equal(SalusLook.Garden, await Worn(c));
        Assert.Equal(SalusLook.Ocean, (await (await Pick(c, SalusLook.Ocean)).Content.ReadFromJsonAsync<AsksDto>(Json))!.Look);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pick(c, (SalusLook)7)).StatusCode);

        await Give(api, null);
        Assert.Null(await Worn(c));
        await Give(api, new("tester"));
        Assert.Equal(SalusLook.Ocean, await Worn(c));
    }

    [Fact]
    public void The_boat_stands_highest_where_the_pull_is_strongest_and_the_swells_stay_on_the_sheet()
    {
        var day = new DayLandscape(DayLandscape.Example);
        var hours = Enumerable.Range(0, (day.Curve.LastHour - DayCurve.FirstHour) * 2).Select(i => DayCurve.FirstHour + i / 2.0).ToList();
        Assert.Equal(hours.MinBy(day.Y), hours.MinBy(h => Shore.Y(day, h)));
        for (var row = 0; row < 8; row++)
            Assert.All(Heights(Shore.Water(day, row)), y => Assert.InRange(y, 60, DayLandscape.Height));
    }

    [Fact]
    public void Every_slide_has_a_picture_in_every_look()
    {
        foreach (var scene in Enum.GetValues<StoryScene>())
        {
            var (garden, ocean) = (StoryArt.For(new(scene, "", [])), StoryArt.For(new(scene, "", []), SalusLook.Ocean));
            Assert.Contains(ocean.Shapes, s => s.Paint == StoryPaint.Hill);
            Assert.Equal(garden.Labels, ocean.Labels);
            Assert.Equal(garden.Plants.Count, ocean.Plants.Count);
        }
    }

    private static IEnumerable<double> Heights(string line) => Regex.Matches(line, @" (-?[\d.]+)").Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
}
