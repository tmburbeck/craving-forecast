using CravingForecast.Core;
using Plugin.Maui.CalendarStore;

namespace CravingForecast.Mobile.Services;

/// <summary>Sleep and activity from Apple Health or Health Connect. Null means "no data": fall back to the morning tap.</summary>
public interface IHealthSignals
{
    bool IsAvailable { get; }

    /// <summary>Makes the phone ask, if it hasn't yet. Only for right after someone taps to use it. False when the phone said no.</summary>
    Task<bool> AskAsync();

    /// <summary>Where someone changes what Salus can read.</summary>
    void OpenSettings();

    /// <summary>These two read without ever asking.</summary>
    Task<SleepQuality?> GetLastNightSleepAsync();
    Task<ActivityLevel?> GetYesterdayActivityAsync();
}

/// <summary>For platforms without a health store (the Windows preview): the app asks the morning sleep question instead.</summary>
public sealed class NoHealthSignals : IHealthSignals
{
    public bool IsAvailable => false;
    public Task<bool> AskAsync() => Task.FromResult(false);
    public void OpenSettings() { }
    public Task<SleepQuality?> GetLastNightSleepAsync() => Task.FromResult<SleepQuality?>(null);
    public Task<ActivityLevel?> GetYesterdayActivityAsync() => Task.FromResult<ActivityLevel?>(null);
}

public interface ICalendarSignals
{
    /// <summary>Makes the phone ask, if it hasn't yet. Only for right after someone taps to use their calendar.</summary>
    Task<bool> AskAsync();

    /// <summary>Null when the phone doesn't allow it.</summary>
    Task<bool?> HasBackToBackMeetingsAsync(DateOnly day);
}

public sealed class CalendarSignals(ICalendarStore store) : ICalendarSignals
{
    private static async Task<bool> AllowedAsync() => await Permissions.CheckStatusAsync<Permissions.CalendarRead>() == PermissionStatus.Granted;

    public async Task<bool> AskAsync() => await AllowedAsync() || await Permissions.RequestAsync<Permissions.CalendarRead>() == PermissionStatus.Granted;

    public async Task<bool?> HasBackToBackMeetingsAsync(DateOnly day)
    {
        if (!await AllowedAsync()) return null;

        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue));
        var events = await store.GetEvents(startDate: start, endDate: start.AddDays(1));
        return SignalClassifier.IsBackToBack(events.Where(e => !e.IsAllDay).Select(e => (e.StartDate, e.EndDate)));
    }
}
