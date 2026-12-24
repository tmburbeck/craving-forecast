using CravingForecast.Mobile.Pages;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile;

public class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        _services = services;
        UserAppTheme = AppTheme.Light; // the palette is designed for light mode
        Resources = UI.Styles();

        // Signed out, by choice or because the server stopped accepting the session: back to the sign-in screen.
        services.GetRequiredService<AuthService>().SignedOut += deleted => MainThread.BeginInvokeOnMainThread(() =>
        {
            services.GetRequiredService<ForecastStore>().Reset();
            if (Windows.Count == 0 || Windows[0].Page is SplashPage or AccountPage) return;
            if (deleted) Show<AccountPage>();
            else Show<AccountPage>(page => page.SigningIn = true);
        });
    }

    public static App Instance => (App)Current!;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(FirstPage());
#if WINDOWS
        // Phone-shaped window for previewing on a PC.
        window.Width = 420;
        window.Height = 880;
#endif
        return window;
    }

    /// <summary>Replaces the whole screen: splash → welcome → quiz → home are one-way steps, not a back stack.</summary>
    public void Show<T>() where T : Page => Windows[0].Page = _services.GetRequiredService<T>();

    /// <summary>The same, with something to set before the screen shows.</summary>
    public void Show<T>(Action<T> prepare) where T : Page
    {
        var page = _services.GetRequiredService<T>();
        prepare(page);
        Windows[0].Page = page;
    }

    private Page FirstPage()
    {
#if DEBUG
        // Lets ios-launch-check.sh photograph screens it can't reach by tapping.
        var screen = Environment.GetEnvironmentVariable("SALUS_SCREEN");
        switch (screen)
        {
            case "slide-2": return new WelcomePage(1);
            case "slide-3": return new WelcomePage(2);
            case "quiz": return _services.GetRequiredService<OnboardingPage>();
            case "today" or "today-night":
                _services.GetRequiredService<ForecastStore>().ShowExample();
                return _services.GetRequiredService<HomePage>().Also(page => page.Look(screen == "today" ? 13.5 : 21));
            case "sign-up": return _services.GetRequiredService<AccountPage>();
            case "sign-in": return _services.GetRequiredService<AccountPage>().Also(page => page.SigningIn = true);
        }
#endif
        return _services.GetRequiredService<SplashPage>();
    }

    public T Create<T>() where T : notnull => _services.GetRequiredService<T>();
}
