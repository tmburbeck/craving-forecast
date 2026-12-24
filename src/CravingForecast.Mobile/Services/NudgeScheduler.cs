using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Plugin.LocalNotification;
using Plugin.LocalNotification.Core.Models;

namespace CravingForecast.Mobile.Services;

/// <summary>
/// Schedules nudges as local notifications on the phone, so they fire even when the app is closed
/// and no push server is needed. One before each craving window, one for the evening checkout, and any meal reminders.
/// </summary>
public sealed class NudgeScheduler
{
    private const int FirstNudge = 1000, FirstMeal = 2000, FirstEvening = 3000; // a meal reminder's id is this plus its hour

    // What this app session last scheduled.
    private IReadOnlyList<int>? _meals;
    private IReadOnlyList<DateTimeOffset>? _evenings;

    /// <summary>What the phone said when it was last asked by <see cref="AllowedAsync"/>.</summary>
    public bool Allowed { get; private set; }

    /// <summary>Whether the phone lets Salus notify. This never makes the phone ask.</summary>
    public async Task<bool> AllowedAsync()
    {
#if WINDOWS
        // The Windows build is a screen preview; it doesn't schedule notifications.
        return await Task.FromResult(Allowed = false);
#else
        return Allowed = await LocalNotificationCenter.Current.AreNotificationsEnabled();
#endif
    }

    /// <summary>Makes the phone ask, if it hasn't yet. Only for right after someone taps to turn something on.</summary>
    public async Task<bool> AskAsync()
    {
#if WINDOWS
        return await Task.FromResult(false);
#else
        return await AllowedAsync() || await LocalNotificationCenter.Current.RequestNotificationPermission();
#endif
    }

    /// <summary>Stops the heads-ups and evening notes. Meal reminders are chosen on their own, so they stay.</summary>
    public void Stop()
    {
        _evenings = null;
#if !WINDOWS
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstNudge, 100), .. Enumerable.Range(FirstEvening, 7)]);
#endif
    }

    /// <summary>Removes every scheduled nudge, e.g. when the user signs out.</summary>
    public void CancelAll()
    {
        _meals = null;
        _evenings = null;
#if !WINDOWS
        LocalNotificationCenter.Current.CancelAll();
#endif
    }

    public async Task RescheduleAsync(IReadOnlyList<NudgeDto> nudges)
    {
        if (PhoneChoices.Notifications != true || !await AllowedAsync()) return;
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstNudge, 100)]); // the evening notes and meal reminders stay

        var id = FirstNudge;
        foreach (var n in nudges)
            await LocalNotificationCenter.Current.Show(new NotificationRequest
            {
                NotificationId = id++,
                Title = n.Title,
                Description = n.Body,
                ReturningData = "nudge",
                Schedule = new NotificationRequestSchedule { NotifyTime = n.SendAt.LocalDateTime }
            });
    }

    /// <summary>One quiet note for each coming evening's checkout. An evening that's left out, because it's done, is cleared.</summary>
    public async Task SetEveningsAsync(IReadOnlyList<DateTimeOffset> times)
    {
        if (PhoneChoices.Notifications != true || _evenings is not null && _evenings.SequenceEqual(times)) return;
#if !WINDOWS
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstEvening, 7)]);
#endif
        if (times.Count > 0 && !await AllowedAsync()) return;
        _evenings = [.. times];
        var id = FirstEvening;
        foreach (var at in times)
            await LocalNotificationCenter.Current.Show(new NotificationRequest
            {
                NotificationId = id++,
                Title = CheckoutText.PushTitle,
                Description = CheckoutText.PushBody,
                ReturningData = "checkout",
                Schedule = new NotificationRequestSchedule { NotifyTime = at.LocalDateTime }
            });
    }

    /// <summary>Repeats a reminder every day at each hour someone picked in the GLP-1 mode. No hours clears them.</summary>
    public async Task SetMealsAsync(IReadOnlyList<int> hours)
    {
        if (_meals is not null && _meals.SequenceEqual(hours)) return;
#if !WINDOWS
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstMeal, 24)]);
#endif
        if (hours.Count > 0 && !await AllowedAsync()) return;
        _meals = [.. hours];
        foreach (var hour in hours)
        {
            var next = DateTime.Today.AddHours(hour);
            await LocalNotificationCenter.Current.Show(new NotificationRequest
            {
                NotificationId = FirstMeal + hour,
                Title = MealReminders.Title,
                Description = MealReminders.Body,
                ReturningData = "meal",
                Schedule = new NotificationRequestSchedule { NotifyTime = next > DateTime.Now ? next : next.AddDays(1), RepeatType = NotificationRepeat.Daily }
            });
        }
    }
}
