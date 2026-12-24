using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Mobile.Services;

/// <summary>
/// The day's forecast, shared by the Today and Insights tabs and the check-in sheet.
/// Every change goes through here so nudges are rescheduled and all screens redraw together.
/// </summary>
public sealed class ForecastStore(ApiClient api, MorningSync sync, NudgeScheduler nudges)
{
    public ForecastDto? Forecast { get; private set; }
    public IReadOnlyList<ZoneDto> Pending { get; private set; } = [];
    public bool NeedsSleepTap { get; private set; }

    /// <summary>What Salus may keep and what it would like to ask. Null when the server couldn't say, and then it asks and keeps nothing.</summary>
    public AsksDto? Asks
    {
        get;
        private set
        {
            field = value;
            if (value is not null) _ = RemindAsync(value.Glp?.MealHours ?? []); // also catches a change made on the web
        }
    }

    public bool KeepsAnswers => Asks?.KeepAnswers == true;

    /// <summary>True once the choice after the wave is kept, so the last screen can say what comes next.</summary>
    public bool ChoiceKept { get; private set; }

    /// <summary>The comfort answer just given, so its reply can stay on screen until the person moves on.</summary>
    public Comfort? ComfortGiven { get; private set; }

    private long? _askedAt;

    /// <summary>False until the morning sync has run in this app session (onboarding only seeds the forecast).</summary>
    public bool Synced { get; private set; }

    public event Action? Changed;

    private static string TodayKey => $"sleepTap:{DateTime.Now:yyyy-MM-dd}";

    /// <summary>The answer to this morning's "How did you sleep?" tap, if the user gave one.</summary>
    public static SleepQuality? SleepTapToday =>
        Enum.TryParse<SleepQuality>(Preferences.Get(TodayKey, ""), out var q) ? q : null;

    public async Task LoadAsync(bool force = false)
    {
        var result = await sync.RunAsync(force);
        Forecast = result.Forecast ?? await api.GetForecastAsync();
        NeedsSleepTap = !result.SleepFromHealth && SleepTapToday is null;
        Pending = await api.GetPendingFeedbackAsync();
        Synced = true;
        await RefreshAsksAsync();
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

    public async Task KeepAnswersAsync(bool keep)
    {
        Asks = await api.KeepAnswersAsync(keep);
        ChoiceKept = false;
        Changed?.Invoke();
    }

    /// <summary>Keeps the hunger answer if that's allowed. It runs on its own, since nobody hungry should wait for a server.</summary>
    public void NoteHunger(PhysicalHunger answer) => _ = QuietlyAsync(() => api.SaveHungerAsync(answer));

    /// <summary>Keeps the choice after the wave, if that's allowed, with the pull someone gave on the way there.</summary>
    public void NoteChoice(LoopChoice choice, int? level)
    {
        ChoiceKept = false;
        _ = QuietlyAsync(() => api.SaveLoopAsync(new LoopRequest(choice, level)), () => ChoiceKept = true);
    }

    public async Task FollowUpAsync(FollowUpDto ask, FollowUpAnswer answer)
    {
        Asks = await api.SaveFollowUpAsync(ask.LoopId, answer);
        Changed?.Invoke();
    }

    /// <summary>Someone who hasn't agreed to keep answers can still use the scale: the reply comes, and nothing is sent.</summary>
    /// <returns>What to say back.</returns>
    public async Task<string?> FullnessAsync(MealMoment moment, BodyFeeling feeling)
    {
        if (KeepsAnswers) Asks = await api.SaveFullnessAsync(new FullnessRequest(moment, feeling));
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
            Pending = await api.GetPendingFeedbackAsync(); // the windows it asks about can move too
            await nudges.RescheduleAsync(await api.GetNudgesAsync(2));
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

    private async Task RemindAsync(IReadOnlyList<int> meals)
    {
        if (!Synced) return;
        try { await nudges.SetMealsAsync(meals); }
        catch (Exception) { /* no reminders on this phone; the mode's screen says so */ }
    }

    public async Task NightAsync(DateOnly day, NightAnswer answer)
    {
        Asks = await api.SaveNightAsync(new NightRequest(day, answer));
        Changed?.Invoke();
    }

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
        Pending = [];
        NeedsSleepTap = false;
        Synced = false;
        Asks = null;
        ComfortGiven = null;
        _askedAt = null;
        ChoiceKept = false;
        Changed?.Invoke();
    }

#if DEBUG
    /// <summary>An example day, so the simulator can show Today without an account.</summary>
    public void ShowExample(AsksDto? asks = null)
    {
        Forecast = DayLandscape.Example with
        {
            Date = DateOnly.FromDateTime(DateTime.Now),
            Zones = [new(14, 16, "2–4 PM", Trigger.Slump, .85), new(19, 20, "7–8 PM", Trigger.Tv, .7)]
        };
        NeedsSleepTap = true;
        Pending = [Forecast.Zones[0]];
        Asks = asks ?? new AsksDto(true, null);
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

    public Task FeedbackAsync(ZoneDto zone, FeedbackVerdict verdict, int? actualHour) =>
        ApplyAsync(() => api.SendFeedbackAsync(new FeedbackRequest(DateOnly.FromDateTime(DateTime.Now), zone.StartHour, verdict, actualHour)));

    private async Task ApplyAsync(Func<Task<ForecastDto?>> call)
    {
        Forecast = await call() ?? Forecast;
        try
        {
            Pending = await api.GetPendingFeedbackAsync();
            await nudges.RescheduleAsync(await api.GetNudgesAsync(2));
        }
        catch (Exception) { /* the answer is saved; the rest catches up on the next load, and trying again would save it twice */ }
        Changed?.Invoke();
    }
}
