using CravingForecast.Core.Contracts;

namespace CravingForecast.Mobile.Services;

/// <summary>
/// Layer 2, once per day: read sleep and activity from Health and the day's calendar, where someone said yes to them
/// (see <see cref="PhoneChoices"/>), send them to the API, then reschedule tomorrow's and today's nudges.
/// </summary>
public sealed class MorningSync(ApiClient api, IHealthSignals health, ICalendarSignals calendar, NudgeScheduler nudges)
{
    public bool HealthAvailable => health.IsAvailable;
    public Task<bool> AskHealthAsync() => health.AskAsync();
    public void OpenHealthSettings() => health.OpenSettings();

    public async Task<ForecastDto?> RunAsync(bool force = false)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (!force && Session.LastSync == today)
            return await api.GetForecastAsync();

        var useHealth = HealthAvailable && PhoneChoices.Health == true;
        var sleep = useHealth && ForecastStore.SleepTapToday is null ? // someone's own answer comes first
            await Safe(health.GetLastNightSleepAsync) : null;
        var activity = useHealth ? await Safe(health.GetYesterdayActivityAsync) : null;
        var busy = PhoneChoices.Calendar == true ? await Safe(() => calendar.HasBackToBackMeetingsAsync(today)) : null;

        var forecast = await api.PutContextAsync(today, new ContextRequest(sleep, busy, activity));
        await nudges.RescheduleAsync(await api.GetNudgesAsync());
        Session.LastSync = today;
        return forecast;
    }

    /// <summary>A denied permission or missing sensor should never block the forecast.</summary>
    private static async Task<T?> Safe<T>(Func<Task<T?>> read) where T : struct
    {
        try { return await read(); }
        catch { return null; }
    }
}
