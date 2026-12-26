using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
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
        Theme.Wear(Session.Look);
        Resources = UI.Styles();
        services.GetRequiredService<ForecastStore>().LookChanged += () => MainThread.BeginInvokeOnMainThread(Dress);

        // Signed out, by choice or because the server stopped accepting the session: back to the sign-in screen.
        services.GetRequiredService<AuthService>().SignedOut += deleted => MainThread.BeginInvokeOnMainThread(async () =>
        {
            Wear(SalusLook.Garden);
            services.GetRequiredService<ForecastStore>().Reset();
            services.GetRequiredService<NudgeScheduler>().CancelAll(); // meal reminders would repeat for good
            if (Windows.Count == 0 || Windows[0].Page is SplashPage or AccountPage) return;
            var open = Windows[0].Page!.Navigation;
            if (deleted && open.ModalStack.Any(page => page is DeleteAccountPage)) return; // it says so itself
            while (open.ModalStack.Count > 0) await open.PopModalAsync(false);
            if (deleted) Show<AccountPage>();
            else Show<AccountPage>(page => page.SigningIn = true);
        });
    }

    public static App Instance => (App)Current!;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(FirstPage());
        // Back after a while, there may be a new day or a small question to ask.
        window.Resumed += async (_, _) =>
        {
            var store = _services.GetRequiredService<ForecastStore>();
            if (store.Synced) await store.ReturnAsync();
        };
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

    private void Wear(SalusLook look)
    {
        Theme.Wear(look);
        Resources = UI.Styles();
    }

    /// <summary>Puts on the look the account has, and draws the main screen again in it. A sheet that's open on top finishes first.</summary>
    public void Dress()
    {
        if (Session.Look == Theme.Look || Windows.Count == 0) return;
        var home = Windows[0].Page as HomePage;
        if (home?.Navigation.ModalStack.Count > 0) return;
        Wear(Session.Look);
        if (home is null) return; // whatever comes next is drawn in it
        _services.GetRequiredService<ForecastStore>().ForgetScreens();
        Show<HomePage>(page => { if (home.ShowingInsights) page.ShowLooks(); });
    }

    private readonly TaskCompletionSource _checkInAsked = new();
    private bool _checkInWaiting;

    /// <summary>Done once someone has opened the app to check in, so the greeting doesn't hold them up.</summary>
    public Task CheckInAsked => _checkInAsked.Task;

    /// <summary>
    /// "Check in" was tapped on the app icon. If the main screen is open, the check-in opens now. Otherwise it opens as soon as that
    /// screen shows: after loading, or after signing in.
    /// </summary>
    public async void OpenCheckIn()
    {
        _checkInWaiting = true;
        _checkInAsked.TrySetResult();
        if (Windows.Count == 0 || Windows[0].Page is not HomePage { IsLoaded: true } home) return;
        if (home.Navigation.ModalStack.LastOrDefault() is CheckInPage) { _checkInWaiting = false; return; } // it's already open
        while (home.Navigation.ModalStack.Count > 0) await home.Navigation.PopModalAsync(false);
        await ShowCheckInAsync(home);
    }

    /// <summary>Opens the check-in over the main screen, if someone asked for it from the app icon.</summary>
    public async Task ShowCheckInAsync(HomePage home)
    {
        if (!_checkInWaiting) return;
        _checkInWaiting = false;
        await home.Navigation.PushModalAsync(_services.GetRequiredService<CheckInPage>());
    }

    private Page FirstPage()
    {
#if DEBUG
        // Lets ios-launch-check.sh photograph screens it can't reach by tapping.
        var screen = Environment.GetEnvironmentVariable("SALUS_SCREEN");
        if (screen is not null)
        {
            Session.Look = screen.StartsWith("ocean-") ? SalusLook.Ocean : SalusLook.Garden;
            Wear(Session.Look);
            screen = screen.Replace("ocean-", "");
        }
        switch (screen)
        {
#if ANDROID
            case "health": return new Health.HealthExample();
#endif
            case "slide-2": return new WelcomePage(1);
            case "slide-3": return new WelcomePage(2);
            case "quiz": return _services.GetRequiredService<OnboardingPage>();
            case "today" or "today-night":
                _services.GetRequiredService<ForecastStore>().ShowExample();
                return _services.GetRequiredService<HomePage>().Also(page => page.Look(screen == "today" ? 13.5 : 21));
            case "today-question": return Home(new AsksDto(true, new FollowUpDto(Guid.Empty, LoopChoice.Ate)));
            case "today-helped":
                _services.GetRequiredService<ForecastStore>().ShowExample(wentWell: new FollowUpDto(Guid.Empty, LoopChoice.Waited, ["A walk around the block"]));
                return _services.GetRequiredService<HomePage>();
            case "insights-helping":
                return Home(new AsksDto(true, null, Helping: new(["A walk around the block", "A little time"], ["Taking my time"]))).Also(page => page.ShowInsights(end: false, helping: true));
            case "today-checkout": return Home(new AsksDto(true, null, Checkout: new CheckoutDto(DateOnly.FromDateTime(DateTime.Now), [DayPart.Morning, DayPart.Afternoon, DayPart.Evening, DayPart.LateEvening])));
            case "today-fullness": return Home(checkoutBody: true);
            case "today-comfort": return Home(new AsksDto(true, null, Glp: ExampleGlp));
            case "today-lower": return Home(new AsksDto(true, null, Glp: ExampleGlp with { AskComfort = false })).Also(page => page.ShowLower());
            case "today-sleep": return Home().Also(page => page.ShowSleep());
            case "insights-look": return Home().Also(page => page.ShowLooks());
            case "insights": return Home().Also(page => page.ShowInsights());
            case "today-vesta": return Home(new AsksDto(true, null, Vesta: new(VestaTime.Dinner, ForecastStore.ExampleChat.Hello))).Also(page => page.ShowLower());
            case "vesta" or "vesta-type" or "vesta-end":
                _services.GetRequiredService<ForecastStore>().ShowExample();
                var chat = new VestaPage(_services.GetRequiredService<ForecastStore>(), VestaTime.Dinner);
                return screen switch { "vesta-type" => chat.Tapping(1), "vesta-end" => chat.Tapping(0), _ => chat };
            case "week-1" or "week-2" or "week-3" or "week-4" or "week-5" or "week-6" or "week-7": return new StoryPage(_services.GetRequiredService<ForecastStore>(), ForecastStore.ExampleWeek(), screen[^1] - '1');
            case "today-offers": return Home().Also(page => page.ShowLower());
            case "today-tip": return Home().Also(page => { page.ShowOpen(TodayText.Tip); page.ShowLower(); });
            case "today-ideas": return Home().Also(page => { page.ShowOpen(null); page.ShowLower(); });
            case "today-feel": return Home().Also(page => { page.ShowOpen(TodayText.Fullness); page.ShowLower(end: true); });
            case "insights-lower": return Home().Also(page => page.ShowInsights(end: true));
            case "glp-off" or "glp-on" or "glp-care":
                _services.GetRequiredService<ForecastStore>().ShowExample(new AsksDto(true, null, Glp: screen == "glp-off" ? null : ExampleGlp));
                return _services.GetRequiredService<GlpPage>().Also(page => page.ToCare = screen == "glp-care");
            case "icon-check-in": OpenCheckIn(); return Home();
            case "check-in-ask": return CheckIn(CheckInStep.Hunger, keep: null);
            case "check-in-hunger": return CheckIn(CheckInStep.Hunger);
            case "check-in-eat": return CheckIn(CheckInStep.Eat);
            case "check-in-pull": return CheckIn(CheckInStep.Pull);
            case "check-in-wave": return CheckIn(CheckInStep.Wave);
            case "check-in-choices": return CheckIn(CheckInStep.Choices);
            case "check-in-done": return CheckIn(CheckInStep.Done);
            // Held partway: a page turn, petals leaving the flower, and a vine around a card
            case "turn-check-in": return CheckIn(CheckInStep.Hunger).Also(page => page.ShowNext(CheckInStep.Eat, .5));
            case "turn-petals": return CheckIn(CheckInStep.Pull).Also(page => page.ShowNext(CheckInStep.Wave, .3));
            case "turn-tab": Hold(.5); return Home().Also(page => page.ShowInsights(after: 3000));
            case "vine-card": Hold(.55); return Home(new AsksDto(true, new FollowUpDto(Guid.Empty, LoopChoice.Ate))).Also(page => page.ShowLower());
            case "quiz-answers": return _services.GetRequiredService<QuizAnswersPage>().Also(page => page.ShowExample());
            case "go-tos": return _services.GetRequiredService<GoTosPage>().Also(page => page.ShowExample());
            case "your-account": return _services.GetRequiredService<YourAccountPage>();
            case "delete-account": return _services.GetRequiredService<DeleteAccountPage>();
            case "sign-up": return _services.GetRequiredService<AccountPage>();
            case "sign-in": return _services.GetRequiredService<AccountPage>().Also(page => page.SigningIn = true);
        }
#endif
        return _services.GetRequiredService<SplashPage>();
    }

#if DEBUG
    private static readonly GlpDto ExampleGlp = new(GlpStage.Starting, [8, 13], AskComfort: true, AskChange: false, QuietHunger: true, Relearning: true, WorthACall: false);

    private HomePage Home(AsksDto? asks = null, bool checkoutBody = false)
    {
        _services.GetRequiredService<ForecastStore>().ShowExample(asks, checkoutBody);
        return _services.GetRequiredService<HomePage>();
    }

    private static void Hold(double at) => Motion.Held = at;

    private CheckInPage CheckIn(CheckInStep step, bool? keep = true)
    {
        _services.GetRequiredService<ForecastStore>().ShowExample(new AsksDto(keep, null));
        return _services.GetRequiredService<CheckInPage>().Also(page => page.ShowExample(step));
    }
#endif

    public T Create<T>() where T : notnull => _services.GetRequiredService<T>();
}
