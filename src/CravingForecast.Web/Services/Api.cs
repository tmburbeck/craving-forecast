using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Web.Services;

/// <summary>The API said the session is gone; the app sends the person to sign in.</summary>
public sealed class SignedOutException() : Exception("Not signed in.");

/// <summary>Calls to the Salus API. The browser sends the sign-in cookie with each one.</summary>
public sealed class Api(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private const string TooMany = "Too many attempts. Wait a minute and try again.";
    private const string LockedOut = "Too many wrong passwords, so this account is locked for 15 minutes to keep it safe. Try again after that.";

    // ---------- Accounts ----------

    /// <returns>Null on success, otherwise a message to show.</returns>
    public async Task<string?> SignInAsync(string email, string password)
    {
        var res = await http.PostAsJsonAsync("api/auth/login?useCookies=true", new AuthRequest(email, password), Json);
        if (res.StatusCode == HttpStatusCode.Unauthorized)
            return await ProblemAsync(res) == "LockedOut" ? LockedOut : "That email and password don't match.";
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Couldn't sign in.";
    }

    /// <returns>Null on success (and signed in), otherwise a message to show.</returns>
    public async Task<string?> RegisterAsync(string email, string password)
    {
        var res = await http.PostAsJsonAsync("api/auth/register", new AuthRequest(email, password), Json);
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        if (!res.IsSuccessStatusCode) return await ProblemAsync(res) ?? "Couldn't create the account.";
        return await SignInAsync(email, password);
    }

    /// <summary>Always succeeds from the user's point of view: the server never says whether the account exists.</summary>
    /// <returns>Null on success, otherwise a message to show.</returns>
    public async Task<string?> RequestPasswordResetAsync(string email)
    {
        var res = await http.PostAsJsonAsync("api/auth/forgot", new ForgotPasswordRequest(email), Json);
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Something went wrong. Please try again later.";
    }

    /// <returns>Null on success, otherwise a message to show.</returns>
    public async Task<string?> ResetPasswordAsync(string email, string code, string newPassword)
    {
        var res = await http.PostAsJsonAsync("api/auth/reset", new ResetPasswordRequest(email, code, newPassword), Json);
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Couldn't change the password.";
    }

    public async Task SignOutAsync()
    {
        var res = await http.PostAsync("api/auth/logout", null);
        if (res.StatusCode != HttpStatusCode.Unauthorized) res.EnsureSuccessStatusCode(); // 401: already signed out
    }

    /// <summary>Sends a contact-form message. Returns null when it's sent, or what went wrong.</summary>
    public async Task<string?> SendContactAsync(string email, string message, string? website)
    {
        var res = await http.PostAsJsonAsync("api/contact", new ContactRequest(email, message, website), Json);
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return "You've sent a few messages already. Please try again in an hour.";
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Your message couldn't be sent. Please try again later.";
    }

    /// <summary>Deletes the account for good. Returns null when it's done, or what went wrong.</summary>
    public async Task<string?> DeleteAccountAsync(string password)
    {
        var res = await http.PostAsJsonAsync("api/me/delete", new DeleteAccountRequest(password), Json);
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException();
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Couldn't delete the account. Please try again.";
    }

    /// <returns>Null when it's changed (and still signed in), otherwise a message to show.</returns>
    public async Task<string?> ChangePasswordAsync(string current, string next)
    {
        var res = await http.PostAsJsonAsync("api/me/password", new ChangePasswordRequest(current, next), Json);
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException();
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return TooMany;
        return res.IsSuccessStatusCode ? null : await ProblemAsync(res) ?? "Couldn't change the password. Please try again.";
    }

    /// <returns>Null when nobody is signed in.</returns>
    public async Task<MeResponse?> GetMeAsync()
    {
        var res = await http.GetAsync("api/me");
        if (res.StatusCode == HttpStatusCode.Unauthorized) return null;
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<MeResponse>(Json);
    }

    // ---------- The signed-in person's forecast ----------

    public Task<OnboardingResponse> CreateProfileAsync(OnboardingRequest r) => SendAsync<OnboardingResponse>(HttpMethod.Post, "api/me/profile", r);
    public Task<AboutMeDto> GetAboutMeAsync() => GetAsync<AboutMeDto>("api/me/profile");
    public Task<ForecastDto> ChangeProfileAsync(OnboardingRequest r) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/profile", r);
    public Task<ForecastDto> SetTimeZoneAsync(string id) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/time-zone", new TimeZoneRequest(id));
    public Task<ForecastDto> SaveGoTosAsync(GoTosRequest r) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/go-tos", r);
    public Task<AsksDto> ChooseNotificationsAsync(NotificationsRequest r) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/notifications", r);
    public Task<ForecastDto> GetForecastAsync() => GetAsync<ForecastDto>("api/me/forecast");
    public Task<StoryDto> GetWeekAsync() => GetAsync<StoryDto>("api/me/week");
    public Task<StoryDto> TryAsync(bool yes) => SendAsync<StoryDto>(HttpMethod.Put, "api/me/week/experiment", new TryRequest(yes));
    public Task<ForecastDto> PutContextAsync(DateOnly date, ContextRequest r) => SendAsync<ForecastDto>(HttpMethod.Put, $"api/me/context/{date:yyyy-MM-dd}", r);
    public Task<ForecastDto> CheckInAsync(CheckInRequest r) => SendAsync<ForecastDto>(HttpMethod.Post, "api/me/checkins", r);
    public Task<ForecastDto> CheckoutAsync(CheckoutRequest r) => SendAsync<ForecastDto>(HttpMethod.Post, "api/me/checkout", r);

    // ---------- Answers kept only with permission ----------

    /// <returns>Null when the server doesn't answer this, such as in the minutes when a new web app meets the previous server.</returns>
    public async Task<AsksDto?> GetAsksAsync()
    {
        var res = await http.GetAsync("api/me/asks");
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException();
        return res.IsSuccessStatusCode ? await res.Content.ReadFromJsonAsync<AsksDto>(Json) : null;
    }

    public Task<AsksDto> KeepAnswersAsync(bool keep) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/keep-answers", new KeepAnswersRequest(keep));
    public Task<AsksDto> SaveHungerAsync(PhysicalHunger answer) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/hunger", new HungerRequest(answer));
    public Task<AsksDto> SaveLoopAsync(LoopRequest r) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/loops", r);
    public Task<AsksDto> SaveFollowUpAsync(Guid loop, FollowUpAnswer answer) => SendAsync<AsksDto>(HttpMethod.Post, $"api/me/loops/{loop}/follow-up", new FollowUpRequest(answer));
    public Task<AsksDto> SaveHelpedAsync(Guid loop, HelpedRequest r) => SendAsync<AsksDto>(HttpMethod.Post, $"api/me/loops/{loop}/helped", r);

    public Task<AsksDto> SaveFullnessAsync(FullnessRequest r) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/fullness", r);

    // ---------- Vesta ----------

    /// <returns>Null for someone who doesn't have her.</returns>
    public async Task<VestaChatDto?> GetVestaAsync()
    {
        var res = await http.GetAsync("api/me/vesta");
        return res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound ? null : await ReadAsync<VestaChatDto>(res);
    }

    public Task<VestaChatDto> TellVestaAsync(VestaTypedRequest r) => SendAsync<VestaChatDto>(HttpMethod.Post, "api/me/vesta/typed", r);

    public Task<AsksDto> PickLookAsync(SalusLook look) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/look", new LookRequest(look));

    // ---------- GLP-1 mode ----------

    public Task<AsksDto> SetGlpAsync(GlpStage stage) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/glp", new GlpStageRequest(stage));
    public async Task<AsksDto> TurnOffGlpAsync() => await ReadAsync<AsksDto>(await http.DeleteAsync("api/me/glp"));
    public Task<AsksDto> SetMealsAsync(IEnumerable<int> hours) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/glp/meals", new MealHoursRequest([.. hours]));
    public Task<AsksDto> SaveComfortAsync(Comfort answer) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/glp/comfort", new ComfortRequest(answer));
    public async Task<AsksDto> GlpSameAsync() => await ReadAsync<AsksDto>(await http.PostAsync("api/me/glp/same", null));

    // ---------- Notifications ----------

    public async Task<string> GetPushPublicKeyAsync() => (await GetAsync<PushPublicKeyResponse>("api/push/public-key")).PublicKey;

    public async Task SubscribePushAsync(PushSubscriptionRequest r) => Check(await http.PostAsJsonAsync("api/me/push/subscriptions", r, Json));

    public async Task UnsubscribePushAsync(string endpoint) => Check(await http.PostAsJsonAsync("api/me/push/unsubscribe", new PushUnsubscribeRequest(endpoint), Json));

    public async Task<int> SendTestPushAsync() => (await ReadAsync<PushTestResponse>(await http.PostAsync("api/me/push/test", null))).Sent;

    private static void Check(HttpResponseMessage res)
    {
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException();
        res.EnsureSuccessStatusCode();
    }

    private async Task<T> GetAsync<T>(string url) => await ReadAsync<T>(await http.GetAsync(url));

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object body) =>
        await ReadAsync<T>(await http.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) }));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage res)
    {
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException();
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>Identity returns validation problems as { errors: { code: [messages] } }.</summary>
    private static async Task<string?> ProblemAsync(HttpResponseMessage res)
    {
        try
        {
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                var messages = errors.EnumerateObject()
                    .SelectMany(e => e.Value.ValueKind == JsonValueKind.Array ? e.Value.EnumerateArray().Select(v => v.GetString()) : [])
                    .Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToList();
                if (messages.Count > 0) return string.Join(" ", messages);
            }
            return doc.RootElement.TryGetProperty("detail", out var d) ? d.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
