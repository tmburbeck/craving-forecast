using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Microsoft.JSInterop;

namespace CravingForecast.Web.Services;

/// <summary>Who is signed in and today's forecast, shared by every screen so they redraw together.</summary>
public sealed class AppState(Api api, IJSRuntime js)
{
    public MeResponse? Me { get; private set; }
    public ForecastDto? Forecast { get; private set; }

    /// <summary>What Salus may keep and what it would like to ask. Null when the server couldn't say, and then it asks and keeps nothing.</summary>
    public AsksDto? Asks
    {
        get;
        private set
        {
            field = value;
            if (value is not null) Wear(value.Look ?? SalusLook.Garden);
        }
    }

    /// <summary>What Salus is drawn as. This device remembers it, so the right one is there from the first moment (index.html).</summary>
    public SalusLook Look { get; private set; } = Enum.TryParse<SalusLook>(((IJSInProcessRuntime)js).Invoke<string?>("salusGarden.look"), true, out var worn) ? worn : SalusLook.Garden;

    private void Wear(SalusLook look)
    {
        if (look == Look) return;
        Look = look;
        ((IJSInProcessRuntime)js).InvokeVoid("salusGarden.wear", look.ToString().ToLowerInvariant());
    }

    public async Task PickLookAsync(SalusLook look)
    {
        Asks = await api.PickLookAsync(look);
        Changed?.Invoke();
    }

    private long? _askedAt;
    private DateOnly? _loadedOn;

    /// <summary>The day has changed on this device since the forecast was fetched.</summary>
    public bool IsStale => _loadedOn is { } day && day != DateOnly.FromDateTime(DateTime.Now);

    public bool KeepsAnswers => Asks?.KeepAnswers == true;

    /// <summary>The pull someone gave on the way to the wave, so their choice can be kept with it.</summary>
    public int? WaveLevel { get; set; }

    /// <summary>True once the choice after the wave is kept, so the last screen can say what comes next.</summary>
    public bool ChoiceKept { get; private set; }

    /// <summary>The last confirmation to show on Today ("Thanks. Forecast updated."). A check-in ends on its own screen instead.</summary>
    public string? Notice { get; set; }

    public event Action? Changed;

    public bool IsToday => Forecast is { } f && f.Date == DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The web app has no health data, so it asks once a day unless sleep is already recorded.</summary>
    public bool NeedsSleepTap => IsToday && Forecast!.Sleep is null && DateTime.Now.Hour >= SleepText.AskFromOn(Forecast);

    /// <summary>False when someone turned heads-ups off or paused them past the next one.</summary>
    public bool SendsNextNudge => Forecast?.NextNudge is { } next && Asks?.Notifications?.SendsHeadsUp(next.SendAt) != false;

    /// <summary>Who is signed in; null when nobody is.</summary>
    public async Task<MeResponse?> RefreshMeAsync() => Me = await api.GetMeAsync();

    public async Task LoadAsync()
    {
        Forecast = await FollowDeviceAsync(await api.GetForecastAsync());
        _loadedOn = DateOnly.FromDateTime(DateTime.Now);
        await RefreshAsksAsync();
        Changed?.Invoke();
    }

    /// <summary>After a flight, the account moves to the time zone this device is in.</summary>
    private async Task<ForecastDto> FollowDeviceAsync(ForecastDto forecast)
    {
        if (TimeZones.MoveTo(forecast.TimeZoneId, TimeZoneInfo.Local) is not { } here) return forecast;
        try
        {
            var moved = await api.SetTimeZoneAsync(here);
            if (TimeZones.ClockDiffers(forecast.TimeZoneId!, TimeZoneInfo.Local, DateTimeOffset.Now)) Notice = AnswersText.NewZone(here);
            return moved;
        }
        catch (Exception e) when (e is not SignedOutException) { return forecast; } // the next load tries again
    }

    public async Task SaveAnswersAsync(OnboardingRequest answers)
    {
        Forecast = await api.ChangeProfileAsync(answers);
        Notice = AnswersText.Saved;
        _askedAt = null; // new hours can move the evening checkout
        Changed?.Invoke();
    }

    public async Task SaveGoTosAsync(IEnumerable<string> foods, IEnumerable<string> activities)
    {
        Forecast = await api.SaveGoTosAsync(new GoTosRequest([.. foods], [.. activities]));
        Changed?.Invoke();
    }

    public async Task ChooseNotificationsAsync(NotificationsRequest change)
    {
        Asks = await api.ChooseNotificationsAsync(change);
        Changed?.Invoke();
    }

    /// <summary>These questions are extras, so a failure here never holds up the forecast.</summary>
    public async Task RefreshAsksAsync()
    {
        if (_askedAt is { } at && Environment.TickCount64 - at < 30_000) return; // just asked, so nothing new is due
        var before = Asks;
        try
        {
            var asks = await api.GetAsksAsync();
            _askedAt = Environment.TickCount64;
            if (!ReferenceEquals(Asks, before)) return; // something was answered meanwhile, so this is already old
            Asks = asks;
        }
        catch (Exception e) when (e is not SignedOutException) { return; }
        Changed?.Invoke();
    }

    public async Task KeepAnswersAsync(bool keep)
    {
        Asks = await api.KeepAnswersAsync(keep);
        ChoiceKept = false;
        Changed?.Invoke();
    }

    /// <summary>Keeps the hunger answer if that's allowed. It runs on its own, since nobody hungry should wait for a server.</summary>
    public void NoteHunger(PhysicalHunger answer) => _ = QuietlyAsync(() => api.SaveHungerAsync(answer));

    /// <summary>What someone said helped before, for the end of the check-in that fits it.</summary>
    public string? HelpedBefore { get; set; }

    public void NoteChoice(LoopChoice choice)
    {
        var level = WaveLevel;
        WaveLevel = null;
        ChoiceKept = false;
        HelpedBefore = HelpText.Before(choice, Asks?.Helping);
        _ = QuietlyAsync(() => api.SaveLoopAsync(new LoopRequest(choice, level)), () => ChoiceKept = true);
    }

    public async Task FollowUpAsync(FollowUpDto ask, FollowUpAnswer answer)
    {
        Asks = await api.SaveFollowUpAsync(ask.LoopId, answer);
        Notice = LoopText.Thanks(answer);
        WentWell = Helping.Asks(answer) ? ask : null;
        Changed?.Invoke();
    }

    /// <summary>The craving whose follow-up just went well, so Today can ask what helped. Asked once: leaving Today lets it go.</summary>
    public FollowUpDto? WentWell { get; set; }

    /// <param name="what">Null skips the question.</param>
    public async Task HelpedAsync(FollowUpDto ask, HelpedRequest? what)
    {
        if (what is not null) Asks = await api.SaveHelpedAsync(ask.LoopId, what);
        WentWell = null;
        if (what is null) Notice = null;
        Changed?.Invoke();
    }

    /// <summary>Someone who hasn't agreed to keep answers can still use the scale: the reply comes, and nothing is sent.</summary>
    /// <returns>What to say back.</returns>
    public async Task<string?> FullnessAsync(MealMoment moment, BodyFeeling feeling)
    {
        if (KeepsAnswers) Asks = await api.SaveFullnessAsync(new FullnessRequest(moment, feeling));
        var quiet = Asks?.Glp is { QuietHunger: true } glp ? glp.Stage == GlpStage.Stopped ? GlpText.ReturningHint : GlpText.QuietHint : null;
        var reply = FullnessText.Reply(feeling, quiet);
        if (moment != MealMoment.Anytime) Notice = reply; // the question leaves the screen, so the reply goes to the top of Today
        if (moment == MealMoment.EndOfDay) CheckoutBody = false;
        Changed?.Invoke();
        return reply;
    }

    /// <summary>True between the two halves of the evening checkout: cravings are answered, and how the body feels comes next.</summary>
    public bool CheckoutBody { get; private set; }

    /// <param name="parts">When cravings showed up; none for hardly any; null to skip tonight's checkout.</param>
    public async Task CheckoutAsync(CheckoutDto ask, IReadOnlyCollection<DayPart>? parts)
    {
        Forecast = await api.CheckoutAsync(new CheckoutRequest(ask.Date, parts is null ? null : [.. parts], parts is null));
        Asks = Asks is { } asks ? asks with { Checkout = null } : null;
        CheckoutBody = parts is not null;
        Notice = null;
        Changed?.Invoke();
    }

    /// <summary>The comfort answer just given, so its reply can stay on screen until the person leaves the page.</summary>
    public Comfort? ComfortGiven { get; set; }

    /// <summary>Turns the GLP-1 mode on or changes its stage; null turns it off and erases it. Either can change the forecast.</summary>
    public async Task SetGlpAsync(GlpStage? stage)
    {
        Asks = stage is { } s ? await api.SetGlpAsync(s) : await api.TurnOffGlpAsync();
        ComfortGiven = null;
        try
        {
            Forecast = await api.GetForecastAsync();
        }
        catch (Exception e) when (e is not SignedOutException) { /* the change is saved; the forecast catches up on the next load */ }
        Changed?.Invoke();
    }

    public async Task SetMealsAsync(IEnumerable<int> hours) { Asks = await api.SetMealsAsync(hours); Changed?.Invoke(); }

    public async Task GlpSameAsync() { Asks = await api.GlpSameAsync(); Notice = "Noticed. Thanks."; Changed?.Invoke(); }

    public async Task ComfortAsync(Comfort answer)
    {
        Asks = await api.SaveComfortAsync(answer);
        ComfortGiven = answer == Comfort.Passed ? null : answer;
        Changed?.Invoke();
    }

    private async Task QuietlyAsync(Func<Task<AsksDto>> save, Action? then = null)
    {
        if (!KeepsAnswers) return;
        try { Asks = await save(); then?.Invoke(); Changed?.Invoke(); }
        catch (Exception) { /* an extra answer that didn't arrive; the person's day goes on */ }
    }

    public void Seed(MeResponse me, ForecastDto forecast)
    {
        Me = me;
        Forecast = forecast;
        Asks = new AsksDto(null, null); // a new account hasn't been asked yet
        Changed?.Invoke();
    }

    public void Reset()
    {
        Me = null;
        Forecast = null;
        CheckoutBody = false;
        Asks = null;
        Wear(SalusLook.Garden);
        _askedAt = null;
        WaveLevel = null;
        HelpedBefore = null;
        WentWell = null;
        ChoiceKept = false;
        ComfortGiven = null;
        Notice = null;
        Changed?.Invoke();
    }

    public Task SetSleepAsync(SleepQuality q) =>
        ApplyAsync(() => api.PutContextAsync(DateOnly.FromDateTime(DateTime.Now), new ContextRequest(q, null, null)),
            Replies.Sleep(q));

    public Task CheckInAsync(int level, IReadOnlyCollection<Cue> cues, Mood? mood)
    {
        ChoiceKept = false; // an earlier wave's question isn't about this one
        return ApplyAsync(() => api.CheckInAsync(new CheckInRequest(level, [.. Cues.Context(cues, mood, DateTime.Now.Hour)], null, [.. cues], KeepsAnswers ? mood : null)), null);
    }

    private async Task ApplyAsync(Func<Task<ForecastDto>> call, string? notice)
    {
        Forecast = await call();
        Notice = notice;
        Changed?.Invoke();
    }
}
