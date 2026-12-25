using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CravingForecast.Tests;

/// <summary>Downloading everything Salus keeps, and changing the password, while signed in.</summary>
public class AccountTests
{
    private const string Password = "correct horse battery", Next = "a different long phrase";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static async Task<TokenResponse> Tokens(HttpClient c, string email, string password) =>
        (await (await c.PostAsJsonAsync("/api/auth/login", new AuthRequest(email, password))).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TokenResponse>(Json))!;

    private static async Task<(HttpClient Client, TokenResponse Tokens)> OnPhone(SalusApi api, string email)
    {
        var c = api.CreateClient();
        (await c.PostAsJsonAsync("/api/auth/register", new AuthRequest(email, Password))).EnsureSuccessStatusCode();
        var tokens = await Tokens(c, email, Password);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return (c, tokens);
    }

    private static async Task<HttpClient> InBrowser(SalusApi api, string email, string password)
    {
        var c = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await c.PostAsJsonAsync("/api/auth/login?useCookies=true", new AuthRequest(email, password))).EnsureSuccessStatusCode();
        return c;
    }

    private static Task<HttpResponseMessage> Change(HttpClient c, string current, string next) =>
        c.PostAsJsonAsync("/api/me/password", new ChangePasswordRequest(current, next));

    [Fact]
    public async Task The_download_holds_everything_kept_and_nothing_of_anyone_else()
    {
        using var api = new SalusApi();
        var (ana, _) = await OnPhone(api, "ana@example.com");
        var (ben, _) = await OnPhone(api, "ben@example.com");
        foreach (var c in new[] { ana, ben }) (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        (await ana.PutAsJsonAsync("/api/me/go-tos", new GoTosRequest(["Crème brûlée"], []), Json)).EnsureSuccessStatusCode();
        (await ana.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(8, [], null), Json)).EnsureSuccessStatusCode();
        (await ana.PostAsJsonAsync("/api/me/push/subscriptions", new PushSubscriptionRequest("https://push.example/ana", new PushKeys("public-part", "secret-part")), Json)).EnsureSuccessStatusCode();
        (await ben.PostAsJsonAsync("/api/me/push/subscriptions", new PushSubscriptionRequest("https://push.example/ben", new PushKeys("p", "a")), Json)).EnsureSuccessStatusCode();

        var res = await ana.GetAsync("/api/me/export");
        var text = await res.Content.ReadAsStringAsync();

        Assert.Equal("attachment", res.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Matches(@"^salus-data-\d{4}-\d\d-\d\d\.json$", res.Content.Headers.ContentDisposition.FileName!.Trim('"'));
        Assert.True(res.Headers.CacheControl!.NoStore);
        using var file = JsonDocument.Parse(text);
        var root = file.RootElement;
        Assert.Equal("ana@example.com", root.GetProperty("email").GetString());
        Assert.Equal("https://push.example/ana", root.GetProperty("devicesWithNotifications")[0].GetProperty("address").GetString());
        Assert.Equal(8, root.GetProperty("salus").GetProperty("checkIns")[0].GetProperty("level").GetInt32());
        Assert.Equal(7, root.GetProperty("salus").GetProperty("profile").GetProperty("wakeHour").GetInt32());
        Assert.Contains("Crème brûlée", text); // readable, not \u00E8
        Assert.DoesNotContain("ben", text);
        Assert.DoesNotContain("secret-part", text);
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_download_works_before_the_quiz_and_needs_a_sign_in()
    {
        using var api = new SalusApi();
        var (ana, _) = await OnPhone(api, "ana@example.com");
        Assert.Contains("ana@example.com", await ana.GetStringAsync("/api/me/export"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/me/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Change(api.CreateClient(), Password, Next)).StatusCode);
    }

    [Fact]
    public async Task A_wrong_current_password_or_a_short_new_one_changes_nothing()
    {
        using var api = new SalusApi();
        var (ana, _) = await OnPhone(api, "ana@example.com");

        var wrong = await Change(ana, "not my password", Next);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("isn't right", await wrong.Content.ReadAsStringAsync());
        var brief = await Change(ana, Password, "short");
        Assert.Equal(HttpStatusCode.BadRequest, brief.StatusCode);
        Assert.Contains("10 characters", await brief.Content.ReadAsStringAsync());

        await Tokens(api.CreateClient(), "ana@example.com", Password); // still the old one
    }

    [Fact]
    public async Task A_new_password_keeps_this_browser_signed_in_and_ends_the_phones_session()
    {
        using var api = new SalusApi();
        var (phone, old) = await OnPhone(api, "ana@example.com");
        var browser = await InBrowser(api, "ana@example.com", Password);

        Assert.Equal(HttpStatusCode.NoContent, (await Change(browser, Password, Next)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(old.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsJsonAsync("/api/auth/login", new AuthRequest("ana@example.com", Password))).StatusCode);
        await Tokens(api.CreateClient(), "ana@example.com", Next);
    }

    [Fact]
    public async Task On_the_phone_the_old_password_stops_and_the_new_one_signs_in()
    {
        using var api = new SalusApi();
        var (phone, old) = await OnPhone(api, "ana@example.com");
        var res = await Change(phone, Password, Next);
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.False(res.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(old.RefreshToken))).StatusCode);
        var renewed = await Tokens(api.CreateClient(), "ana@example.com", Next);
        (await phone.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(renewed.RefreshToken))).EnsureSuccessStatusCode();
    }
}
