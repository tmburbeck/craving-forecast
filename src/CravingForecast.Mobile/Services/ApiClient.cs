using System.Net.Http.Json;
using System.Text.Json;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Mobile.Services;

public sealed class ApiClient(HttpClient http, JsonSerializerOptions json)
{
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd");

    // Every call is about the signed-in user; AuthHandler adds their token.
    public async Task<MeResponse> GetMeAsync() =>
        (await http.GetFromJsonAsync<MeResponse>("api/me", json))!;

    public async Task<OnboardingResponse> CreateProfileAsync(OnboardingRequest request)
    {
        var res = await http.PostAsJsonAsync("api/me/profile", request, json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<OnboardingResponse>(json))!;
    }

    /// <summary>Everything Salus keeps about the person, as a file.</summary>
    public Task<byte[]> ExportAsync() => http.GetByteArrayAsync("api/me/export");

    // What someone can change about themselves
    public Task<AboutMeDto?> GetAboutMeAsync() => http.GetFromJsonAsync<AboutMeDto>("api/me/profile", json);
    public Task<ForecastDto?> ChangeProfileAsync(OnboardingRequest answers) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/profile", answers);
    public Task<ForecastDto?> SetTimeZoneAsync(string id) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/time-zone", new TimeZoneRequest(id));
    public Task<ForecastDto?> SaveGoTosAsync(GoTosRequest ideas) => SendAsync<ForecastDto>(HttpMethod.Put, "api/me/go-tos", ideas);
    public Task<AsksDto?> ChooseNotificationsAsync(NotificationsRequest change) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/notifications", change);

    public Task<ForecastDto?> GetForecastAsync() =>
        http.GetFromJsonAsync<ForecastDto>("api/me/forecast", json);

    public Task<StoryDto?> GetWeekAsync() => http.GetFromJsonAsync<StoryDto>("api/me/week", json);
    public Task<StoryDto?> TryAsync(bool yes) => SendAsync<StoryDto>(HttpMethod.Put, "api/me/week/experiment", new TryRequest(yes));

    public Task<ForecastDto?> PutContextAsync(DateOnly date, ContextRequest request) =>
        SendAsync<ForecastDto>(HttpMethod.Put, $"api/me/context/{D(date)}", request);

    public Task<ForecastDto?> CheckInAsync(CheckInRequest request) =>
        SendAsync<ForecastDto>(HttpMethod.Post, "api/me/checkins", request);

    public Task<ForecastDto?> CheckoutAsync(CheckoutRequest request) =>
        SendAsync<ForecastDto>(HttpMethod.Post, "api/me/checkout", request);

    // Answers kept only with permission. Each call returns what Salus may keep and would like to ask next.
    public Task<AsksDto?> GetAsksAsync() => http.GetFromJsonAsync<AsksDto>("api/me/asks", json);
    public Task<AsksDto?> KeepAnswersAsync(bool keep) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/keep-answers", new KeepAnswersRequest(keep));
    public Task<AsksDto?> SaveHungerAsync(PhysicalHunger answer) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/hunger", new HungerRequest(answer));
    public Task<AsksDto?> SaveLoopAsync(LoopRequest loop) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/loops", loop);
    public Task<AsksDto?> SaveFollowUpAsync(Guid loop, FollowUpAnswer answer) => SendAsync<AsksDto>(HttpMethod.Post, $"api/me/loops/{loop}/follow-up", new FollowUpRequest(answer));
    public Task<AsksDto?> SaveHelpedAsync(Guid loop, HelpedRequest what) => SendAsync<AsksDto>(HttpMethod.Post, $"api/me/loops/{loop}/helped", what);
    public Task<AsksDto?> SaveFullnessAsync(FullnessRequest answer) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/fullness", answer);

    /// <summary>For people with Premium. The server refuses anyone else.</summary>
    public Task<AsksDto?> PickLookAsync(SalusLook look) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/look", new LookRequest(look));

    // Vesta, for people with Premium. The server refuses anyone else.
    public Task<VestaChatDto?> GetVestaAsync() => http.GetFromJsonAsync<VestaChatDto>("api/me/vesta", json);
    public Task<VestaChatDto?> TellVestaAsync(VestaTypedRequest typed) => SendAsync<VestaChatDto>(HttpMethod.Post, "api/me/vesta/typed", typed);

    // GLP-1 mode
    public Task<AsksDto?> SetGlpAsync(GlpStage stage) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/glp", new GlpStageRequest(stage));
    public Task<AsksDto?> TurnOffGlpAsync() => SendAsync<AsksDto>(HttpMethod.Delete, "api/me/glp");
    public Task<AsksDto?> SetMealsAsync(IEnumerable<int> hours) => SendAsync<AsksDto>(HttpMethod.Put, "api/me/glp/meals", new MealHoursRequest([.. hours]));
    public Task<AsksDto?> SaveComfortAsync(Comfort answer) => SendAsync<AsksDto>(HttpMethod.Post, "api/me/glp/comfort", new ComfortRequest(answer));
    public Task<AsksDto?> GlpSameAsync() => SendAsync<AsksDto>(HttpMethod.Post, "api/me/glp/same");

    /// <summary>A week ahead, like the evening notes, so the heads-ups keep coming when nobody opens the app for a few days.</summary>
    public async Task<IReadOnlyList<NudgeDto>> GetNudgesAsync(int days = 7) =>
        await http.GetFromJsonAsync<List<NudgeDto>>($"api/me/nudges?days={days}", json) ?? [];

    private async Task<T?> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body, options: json) };
        var res = await http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<T>(json);
    }
}
