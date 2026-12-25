using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Pages;

namespace CravingForecast.Mobile.Services;

/// <summary>
/// The day's forecast, shared by the Today and Insights tabs and the check-in sheet.
/// Every change goes through here so nudges are rescheduled and all screens redraw together.
/// </summary>
public sealed class ForecastStore(ApiClient api, MorningSync sync, NudgeScheduler nudges, ICalendarSignals calendar)
{
    public ForecastDto? Forecast { get; private set; }
    public bool NeedsSleepTap { get; private set; }

    /// <summary>What Salus may keep and what it would like to ask. Null when the server couldn't say, and then it asks and keeps nothing.</summary>
    public AsksDto? Asks
    {
        get;
        private set
        {
            field = value;
            if (value is null) return;
            _ = RemindAsync(); // also catches a change made on the web
            var look = value.Look ?? SalusLook.Garden;
            if (look == Session.Look) return;
            Session.Look = look;
            LookChanged?.Invoke();
        }
    }

    /// <summary>True between the two halves of the evening checkout: cravings are answered, and how the body feels comes next.</summary>
    public bool CheckoutBody { get; private set; }

    public bool KeepsAnswers => Asks?.KeepAnswers == true;

    /// <summary>True once the choice after the wave is kept, so the last screen can say what comes next.</summary>
    public bool ChoiceKept { get; private set; }

    /// <summary>The comfort answer just given, so its reply can stay on screen until the person moves on.</summary>
    public Comfort? ComfortGiven { get; private set; }

    private long? _askedAt;

    /// <summary>False until the morning sync has run in this app session (onboarding only seeds the forecast).</summary>
    public bool Synced { get; private set; }

    public event Action? Changed;
    public event Action? LookChanged;

    /// <summary>The main screen is about to be made again, so the old one stops listening.</summary>
    public void ForgetScreens() => Changed = null;

    public async Task PickLookAsync(SalusLook look)
    {
        Asks = await api.PickLookAsync(look);
        Changed?.Invoke();
    }

    private static string TodayKey => $"sleepTap:{DateTime.Now:yyyy-MM-dd}";

    /// <summary>The answer to this morning's "How did you sleep?" tap, if the user gave one.</summary>
    public static SleepQuality? SleepTapToday =>
        Enum.TryParse<SleepQuality>(Preferences.Get(TodayKey, ""), out var q) ? q : null;

    public async Task LoadAsync(bool force = false)
    {
        Forecast = await FollowPhoneAsync(await sync.RunAsync(force) ?? await api.GetForecastAsync());
        NeedsSleepTap = Forecast?.Sleep is null && SleepTapToday is null;
        Synced = true;
        await RefreshAsksAsync();
        Changed?.Invoke();
    }

    /// <summary>Something Salus did by itself, for Today to say once.</summary>
    public string? Notice { get; set; }

    /// <summary>Whether the next heads-up will show on this phone, so nobody is told to expect one that can't arrive.</summary>
    public bool SendsNextNudge => PhoneChoices.Notifications == true && nudges.Allowed
        && Forecast?.NextNudge is { } next && Asks?.Notifications?.SendsHeadsUp(next.SendAt) != false;

    /// <summary>After a flight, the account moves to the time zone this phone is in.</summary>
    private async Task<ForecastDto?> FollowPhoneAsync(ForecastDto? forecast)
    {
        if (forecast is null || TimeZones.MoveTo(forecast.TimeZoneId, TimeZoneInfo.Local) is not { } here) return forecast;
        try
        {
            var moved = await api.SetTimeZoneAsync(here);
            if (TimeZones.ClockDiffers(forecast.TimeZoneId!, TimeZoneInfo.Local, DateTimeOffset.Now)) Notice = AnswersText.NewZone(here);
            await nudges.RescheduleAsync(await api.GetNudgesAsync());
            return moved ?? forecast;
        }
        catch (Exception) { return forecast; } // the next load tries again
    }

    public async Task SaveAnswersAsync(OnboardingRequest answers)
    {
        await ApplyAsync(() => api.ChangeProfileAsync(answers));
        Notice = AnswersText.Saved;
        _askedAt = null; // new hours can move the evening checkout
        await RefreshAsksAsync();
        Changed?.Invoke();
    }

    public Task SaveGoTosAsync(IEnumerable<string> foods, IEnumerable<string> activities) =>
        ApplyAsync(() => api.SaveGoTosAsync(new GoTosRequest([.. foods], [.. activities])));

    public async Task ChooseNotificationsAsync(NotificationsRequest change)
    {
        Asks = await api.ChooseNotificationsAsync(change);
        try { await nudges.RescheduleAsync(await api.GetNudgesAsync()); }
        catch (Exception) { /* the choice is saved; this phone catches up on the next load */ }
        Changed?.Invoke();
    }

    /// <summary>False where there's no Apple Health or Health Connect to offer.</summary>
    public bool HealthAvailable => sync.HealthAvailable;
    public void OpenHealthSettings() => sync.OpenHealthSettings();

    /// <summary>Turns the heads-ups and the evening note on or off for this phone.</summary>
    /// <returns>False when the phone itself said no.</returns>
    public async Task<bool> UseNotificationsAsync(bool on)
    {
        var allowed = !on || await nudges.AskAsync();
        PhoneChoices.Notifications = on;
        if (!on) nudges.Stop();
        else if (allowed)
        {
            try { await nudges.RescheduleAsync(await api.GetNudgesAsync()); }
            catch (Exception) { /* the choice is saved; they're scheduled on the next load */ }
            await RemindAsync();
        }
        Changed?.Invoke();
        return allowed;
    }

    /// <summary>Lets Salus use Apple Health or Health Connect, or stops it.</summary>
    /// <returns>False when the phone itself said no. Only Android tells.</returns>
    public async Task<bool> UseHealthAsync(bool on)
    {
        var allowed = !on || await sync.AskHealthAsync();
        PhoneChoices.Health = on && allowed;
        await ReadAgainAsync(on && allowed);
        return allowed;
    }

    /// <returns>False when the phone itself said no.</returns>
    public async Task<bool> UseCalendarAsync(bool on)
    {
        var allowed = !on || await calendar.AskAsync();
        PhoneChoices.Calendar = on && allowed;
        await ReadAgainAsync(on && allowed);
        return allowed;
    }

    private async Task ReadAgainAsync(bool on)
    {
        try { if (on) await LoadAsync(force: true); }
        catch (Exception) { /* the choice is saved, and the next morning's sync reads it */ }
        Changed?.Invoke();
    }

    /// <summary>These questions are extras, so a failure here never holds up the forecast.</summary>
    public async Task RefreshAsksAsync()
    {
        if (_askedAt is { } at && Environment.TickCount64 - at < 30_000) return; // just asked, so nothing new is due
        var (before, day) = (Asks, Forecast);
        try
        {
            var asks = await api.GetAsksAsync();
            // Something was answered meanwhile, or someone signed out, so this is already old.
            if (!ReferenceEquals(Asks, before) || day is not null && Forecast is null) return;
            _askedAt = Environment.TickCount64;
            Asks = asks;
        }
        catch (Exception) { return; }
        Changed?.Invoke();
    }

    /// <summary>Someone came back to the app. It may have been left open overnight, and a new day needs its own forecast.</summary>
    public async Task ReturnAsync()
    {
        WentWell = null; // the moment to ask has passed
        TimeZoneInfo.ClearCachedData(); // the phone may have landed somewhere else
        try
        {
            var stale = Forecast is { } f && (f.Date != DateOnly.FromDateTime(DateTime.Now) || TimeZones.MoveTo(f.TimeZoneId, TimeZoneInfo.Local) is not null);
            await (stale ? LoadAsync() : RefreshAsksAsync());
        }
        catch (Exception) { /* what's on screen still works, and pulling down tries again */ }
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
    public string? HelpedBefore { get; private set; }

    /// <summary>Keeps the choice after the wave, if that's allowed, with the pull someone gave on the way there.</summary>
    public void NoteChoice(LoopChoice choice, int? level)
    {
        ChoiceKept = false;
        HelpedBefore = HelpText.Before(choice, Asks?.Helping);
        _ = QuietlyAsync(() => api.SaveLoopAsync(new LoopRequest(choice, level)), () => ChoiceKept = true);
    }

    public async Task FollowUpAsync(FollowUpDto ask, FollowUpAnswer answer)
    {
        Asks = await api.SaveFollowUpAsync(ask.LoopId, answer);
        WentWell = Helping.Asks(answer) ? ask : null;
        Changed?.Invoke();
    }

    /// <summary>The craving whose follow-up just went well, so Today can ask what helped. Asked once, and not kept.</summary>
    public FollowUpDto? WentWell { get; private set; }

    /// <param name="what">Null skips the question.</param>
    public async Task HelpedAsync(FollowUpDto ask, HelpedRequest? what)
    {
        if (what is not null) Asks = await api.SaveHelpedAsync(ask.LoopId, what);
        WentWell = null;
        Changed?.Invoke();
    }

    /// <summary>Someone who hasn't agreed to keep answers can still use the scale: the reply comes, and nothing is sent.</summary>
    /// <returns>What to say back.</returns>
    public async Task<string?> FullnessAsync(MealMoment moment, BodyFeeling feeling)
    {
        if (KeepsAnswers) Asks = await api.SaveFullnessAsync(new FullnessRequest(moment, feeling));
        if (moment == MealMoment.EndOfDay) CheckoutBody = false;
        var quiet = Asks?.Glp is { QuietHunger: true } glp ? glp.Stage == GlpStage.Stopped ? GlpText.ReturningHint : GlpText.QuietHint : null;
        Changed?.Invoke();
        return FullnessText.Reply(feeling, quiet);
    }

    /// <summary>Turns the GLP-1 mode on or changes its stage; null turns it off and erases it. Either can change the forecast.</summary>
    public async Task SetGlpAsync(GlpStage? stage)
    {
        Asks = stage is { } s ? await api.SetGlpAsync(s) : await api.TurnOffGlpAsync();
        ComfortGiven = null;
        try
        {
            Forecast = await api.GetForecastAsync() ?? Forecast;
            await nudges.RescheduleAsync(await api.GetNudgesAsync());
        }
        catch (Exception) { /* the change is saved; the forecast catches up on the next load */ }
        Changed?.Invoke();
    }

    public async Task SetMealsAsync(IEnumerable<int> hours)
    {
        Asks = await api.SetMealsAsync(hours);
        Changed?.Invoke();
    }

    public async Task GlpSameAsync()
    {
        Asks = await api.GlpSameAsync();
        Changed?.Invoke();
    }

    public async Task ComfortAsync(Comfort answer)
    {
        Asks = await api.SaveComfortAsync(answer);
        ComfortGiven = answer == Comfort.Passed ? null : answer;
        Changed?.Invoke();
    }

    public void ForgetComfort()
    {
        if (ComfortGiven is null) return;
        ComfortGiven = null;
        Changed?.Invoke();
    }

    /// <summary>The weekly look back, asked for only by the screen that shows it.</summary>
    public Task<StoryDto?> GetWeekAsync() =>
#if DEBUG
        _example ? Task.FromResult<StoryDto?>(ExampleWeek()) :
#endif
        api.GetWeekAsync();

    public Task<StoryDto?> TryAsync(bool yes) => api.TryAsync(yes);

    public Task<VestaChatDto?> GetVestaAsync() =>
#if DEBUG
        _example ? Task.FromResult<VestaChatDto?>(ExampleChat) :
#endif
        api.GetVestaAsync();

    public async Task<VestaChatDto> TellVestaAsync(VestaTypedRequest typed) => (await api.TellVestaAsync(typed))!;

    private readonly SemaphoreSlim _reminding = new(1, 1);

    /// <summary>Schedules meal reminders and the evening checkout's note. One run at a time, each with the latest answers.</summary>
    private async Task RemindAsync()
    {
        await _reminding.WaitAsync();
        try
        {
            if (!Synced || Asks is not { } asks) return;
            await nudges.SetMealsAsync(asks.Glp?.MealHours ?? []);
            await nudges.SetEveningsAsync(asks.Evenings ?? []);
        }
        catch (Exception) { /* no reminders on this phone; the GLP-1 mode's screen says so */ }
        finally { _reminding.Release(); }
    }

    /// <param name="ask">The evening being looked back on.</param>
    /// <param name="parts">When cravings showed up; none for hardly any; null to skip tonight's checkout.</param>
    public Task CheckoutAsync(CheckoutDto ask, IReadOnlyCollection<DayPart>? parts) => ApplyAsync(async () =>
    {
        var forecast = await api.CheckoutAsync(new CheckoutRequest(ask.Date, parts is null ? null : [.. parts], parts is null));
        CheckoutBody = parts is not null;
        // Tonight's note isn't needed any more.
        if (Asks is { } asks) Asks = asks with { Checkout = null, Evenings = [.. (asks.Evenings ?? []).Where(at => DateOnly.FromDateTime(at.DateTime) != ask.Date)] };
        return forecast;
    });

    private async Task QuietlyAsync(Func<Task<AsksDto?>> save, Action? then = null)
    {
        if (!KeepsAnswers) return;
        try { Asks = await save(); then?.Invoke(); Changed?.Invoke(); }
        catch (Exception) { /* an extra answer that didn't arrive; the person's day goes on */ }
    }

    /// <summary>Forget everything about the last account (on sign-out).</summary>
    public void Reset()
    {
        Forecast = null;
        CheckoutBody = false;
        NeedsSleepTap = false;
        Synced = false;
        Asks = null;
        ComfortGiven = null;
        WentWell = null;
        HelpedBefore = null;
        Notice = null;
        _askedAt = null;
        ChoiceKept = false;
        Changed?.Invoke();
    }

#if DEBUG
    private bool _example;

    /// <summary>A made-up week with every kind of slide.</summary>
    public static StoryDto ExampleWeek()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var monday = WeeklyStory.Week(today).From;
        DateTimeOffset At(int day, int hour) => new(monday.AddDays(day).ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero);
        CheckIn[] checkIns =
        [
            new(At(0, 15), 9, [], Cues: [Cue.LongGap, Cue.Tv]), new(At(1, 15), 9, [], Cues: [Cue.LongGap, Cue.Tv], Mood: Mood.Stressed), new(At(2, 15), 6, [], Cues: [Cue.LongGap], Mood: Mood.Stressed),
            new(At(3, 14), 6, [], Cues: [Cue.LongGap, Cue.ClockTime]), new(At(3, 19), 5, []), new(At(5, 19), 5, []),
            .. Enumerable.Range(-7, 4).Select(day => new CheckIn(At(day, 19), 8, []))
        ];
        return WeeklyStory.For(new(checkIns, [new(monday, SleepQuality.Poor), new(monday.AddDays(1), SleepQuality.Poor)],
            [new(At(0, 12), PhysicalHunger.Yes), new(At(1, 12), PhysicalHunger.Yes)],
            [new(Guid.Empty, At(0, 15), LoopChoice.Ate, 9, FollowUpAnswer.Better), new(Guid.Empty, At(1, 15), LoopChoice.Ate, 9, FollowUpAnswer.Better)],
            [], [new(monday, new(FocusKind.AskFirst, DayPart.Evening))]), TimeZoneInfo.Utc, today);
    }

    public static readonly VestaChatDto ExampleChat = new(VestaTime.Dinner, "start", new Dictionary<string, VestaSaid>
    {
        ["start"] = new("Hey, just checking in. Any plans for dinner?", [new("Pasta, I think", "end"), new("Something else", ""), new("No idea yet", "end"), new("Probably skipping it", "end"), new("Not now", "end")]),
        ["end"] = new("Oh, lovely. Enjoy your evening.", [])
    });

    /// <summary>An example day, so the simulator can show Today without an account.</summary>
    public void ShowExample(AsksDto? asks = null, bool checkoutBody = false, FollowUpDto? wentWell = null)
    {
        WentWell = wentWell;
        _example = true;
        Forecast = DayLandscape.Example with
        {
            Date = DateOnly.FromDateTime(DateTime.Now),
            Zones = [new(14, 16, "2–4 PM", Trigger.Slump, .85), new(19, 20, "7–8 PM", Trigger.Tv, .7)]
        };
        NeedsSleepTap = true;
        CheckoutBody = checkoutBody;
        Asks = (asks ?? new AsksDto(true, null)) with { Notifications = new(), Look = Theme.Look == SalusLook.Ocean ? SalusLook.Ocean : null };
        Synced = true;
    }
#endif

    public void Seed(ForecastDto forecast)
    {
        Forecast = forecast;
        Asks = new AsksDto(null, null); // a new account hasn't been asked yet
        Changed?.Invoke();
    }

    public Task SetSleepAsync(SleepQuality quality)
    {
        Preferences.Set(TodayKey, quality.ToString());
        NeedsSleepTap = false;
        return ApplyAsync(() => api.PutContextAsync(DateOnly.FromDateTime(DateTime.Now), new ContextRequest(quality, null, null)));
    }

    public Task CheckInAsync(int level, IReadOnlyCollection<Cue> cues, Mood? mood)
    {
        ChoiceKept = false; // an earlier wave's question isn't about this one
        return ApplyAsync(() => api.CheckInAsync(new CheckInRequest(level, [.. Cues.Context(cues, mood, DateTime.Now.Hour)], null, [.. cues], KeepsAnswers ? mood : null)));
    }

    private async Task ApplyAsync(Func<Task<ForecastDto?>> call)
    {
        Forecast = await call() ?? Forecast;
        try
        {
            await nudges.RescheduleAsync(await api.GetNudgesAsync());
        }
        catch (Exception) { /* the answer is saved; the rest catches up on the next load, and trying again would save it twice */ }
        Changed?.Invoke();
    }
}
