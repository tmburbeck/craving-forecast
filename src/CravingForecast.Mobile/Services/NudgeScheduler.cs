using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using Plugin.LocalNotification;
using Plugin.LocalNotification.Core.Models;

namespace CravingForecast.Mobile.Services;

/// <summary>
/// Schedules nudges as local notifications on the phone, so they fire even when the app is closed
/// and no push server is needed. Also schedules a "Was this accurate?" prompt after each window.
/// </summary>
public sealed class NudgeScheduler
{
    public static readonly TimeSpan FeedbackDelay = TimeSpan.FromMinutes(15);

    private const int FirstNudge = 1000, FirstMeal = 2000; // a meal reminder's id is this plus its hour

    private IReadOnlyList<int>? _meals; // what this app session last scheduled

    public async Task<bool> EnsurePermissionAsync()
    {
#if WINDOWS
        // The Windows build is a screen preview; it doesn't schedule notifications.
        return await Task.FromResult(false);
#else
        if (await LocalNotificationCenter.Current.AreNotificationsEnabled()) return true;
        return await LocalNotificationCenter.Current.RequestNotificationPermission();
#endif
    }

    /// <summary>Removes every scheduled nudge, e.g. when the user signs out.</summary>
    public void CancelAll()
    {
        _meals = null;
#if !WINDOWS
        LocalNotificationCenter.Current.CancelAll();
#endif
    }

    public async Task RescheduleAsync(IReadOnlyList<NudgeDto> nudges)
    {
        if (!await EnsurePermissionAsync()) return;
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstNudge, 100)]); // meal reminders stay

        var id = FirstNudge;
        foreach (var n in nudges)
        {
            await LocalNotificationCenter.Current.Show(new NotificationRequest
            {
                NotificationId = id++,
                Title = n.Title,
                Description = n.Body,
                ReturningData = "nudge",
                Schedule = new NotificationRequestSchedule { NotifyTime = n.SendAt.LocalDateTime }
            });

            var zoneEnd = n.SendAt + TimeSpan.FromMinutes(30) + TimeSpan.FromHours(n.Zone.EndHour - n.Zone.StartHour + 1);
            if (n.Zone.EndHour < 24)
                await LocalNotificationCenter.Current.Show(new NotificationRequest
                {
                    NotificationId = id++,
                    Title = "Was this accurate?",
                    Description = $"How did your {n.Zone.Label} window go? One tap helps the forecast learn.",
                    ReturningData = "feedback",
                    Schedule = new NotificationRequestSchedule { NotifyTime = (zoneEnd + FeedbackDelay).LocalDateTime }
                });
        }
    }

    /// <summary>Repeats a reminder every day at each hour someone picked in the GLP-1 mode. No hours clears them.</summary>
    public async Task SetMealsAsync(IReadOnlyList<int> hours)
    {
        if (_meals is not null && _meals.SequenceEqual(hours)) return;
#if !WINDOWS
        LocalNotificationCenter.Current.Cancel([.. Enumerable.Range(FirstMeal, 24)]);
#endif
        if (hours.Count > 0 && !await EnsurePermissionAsync()) return;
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
