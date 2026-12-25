using System.Text.Json;
using System.Text.Json.Serialization;
using CravingForecast.Core;
using CravingForecast.Mobile.Pages;
using CravingForecast.Mobile.Services;
using Plugin.LocalNotification;
using Plugin.Maui.CalendarStore;

namespace CravingForecast.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>()
#if !WINDOWS
            .UseLocalNotification()
#endif
            .ConfigureFonts(fonts =>
        {
            fonts.AddFont("Newsreader-Medium.ttf", "Newsreader");
            fonts.AddFont("InstrumentSans-Regular.ttf", "InstrumentSans");
            fonts.AddFont("InstrumentSans-SemiBold.ttf", "InstrumentSansSemiBold");
            fonts.AddFont("InstrumentSans-Bold.ttf", "InstrumentSansBold");
        });

        // Holding the app icon offers "Check in". Unpackaged Windows builds have no such menu.
#if !WINDOWS
        builder.ConfigureEssentials(essentials => essentials
            .AddAppAction("check-in", "Check in", icon: "check_in")
            .OnAppAction(_ => MainThread.BeginInvokeOnMainThread(() => App.Instance.OpenCheckIn())));
#endif

        // Text fields sit in a rounded box of their own, so drop the outline or underline each platform adds.
#if IOS
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoOutline", (handler, _) => handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None);
#elif ANDROID
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoUnderline", (handler, _) =>
            handler.PlatformView.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent));
#endif

        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter());
        builder.Services.AddSingleton(json);
        builder.Services.AddSingleton<AuthService>();
        builder.Services.AddSingleton(sp => new HttpClient(new AuthHandler(sp.GetRequiredService<AuthService>()))
        {
            BaseAddress = new Uri(ApiConfig.BaseUrl),
            Timeout = TimeSpan.FromSeconds(15)
        });
        builder.Services.AddSingleton<ApiClient>();

        builder.Services.AddSingleton(CalendarStore.Default);
        builder.Services.AddSingleton<ICalendarSignals, CalendarSignals>();
#if IOS
        builder.Services.AddSingleton<IHealthSignals, CravingForecast.Mobile.Health.HealthKitSignals>();
#elif ANDROID
        builder.Services.AddSingleton<IHealthSignals, CravingForecast.Mobile.Health.HealthConnectSignals>();
#else
        builder.Services.AddSingleton<IHealthSignals, NoHealthSignals>();
#endif
        builder.Services.AddSingleton<NudgeScheduler>();
        builder.Services.AddSingleton<MorningSync>();
        builder.Services.AddSingleton<ForecastStore>();

        builder.Services.AddTransient<SplashPage>();
        builder.Services.AddTransient<WelcomePage>();
        builder.Services.AddTransient<AccountPage>();
        builder.Services.AddTransient<OnboardingPage>();
        builder.Services.AddTransient<HomePage>();
        builder.Services.AddTransient<CheckInPage>();
        builder.Services.AddTransient<DeleteAccountPage>();
        builder.Services.AddTransient<YourAccountPage>();
        builder.Services.AddTransient<GlpPage>();
        builder.Services.AddTransient<QuizAnswersPage>();
        builder.Services.AddTransient<GoTosPage>();
        return builder.Build();
    }
}

public static class ApiConfig
{
    /// <summary>The hosted API, reached through the web app's address so it can move hosts without an app update.</summary>
    public const string Hosted = "https://salus-tmburbeck.pages.dev/";

    /// <summary>
    /// The hosted API, unless SALUS_API_URL is set (for example http://localhost:5077/ to work against an API
    /// running on this PC). Android emulators reach the PC at http://10.0.2.2:5077/; a USB phone uses
    /// http://localhost:5077/ after: adb reverse tcp:5077 tcp:5077
    /// </summary>
    public static string BaseUrl { get; } = WithSlash(Environment.GetEnvironmentVariable("SALUS_API_URL") ?? Hosted);

    private static string WithSlash(string url) => url.EndsWith('/') ? url : url + "/";
}

public static class Session
{
    public static DateOnly? LastSync
    {
        get => DateOnly.TryParse(Preferences.Get("lastSync", ""), out var d) ? d : null;
        set => Preferences.Set("lastSync", value?.ToString("yyyy-MM-dd") ?? "");
    }

    /// <summary>The look last worn, so the right one is there before the account has answered. Back to the garden on sign-out.</summary>
    public static SalusLook Look
    {
        get => Enum.TryParse<SalusLook>(Preferences.Get("look", ""), out var look) ? look : SalusLook.Garden;
        set => Preferences.Set("look", value.ToString());
    }
}
