namespace CravingForecast.Mobile.Services;

/// <summary>
/// What someone let Salus use on this phone: notifications, Apple Health or Health Connect, and the calendar. Null until they've said, and
/// nothing is read, sent or asked of the phone without a yes. Kept on the phone only, and forgotten on sign-out.
/// </summary>
public static class PhoneChoices
{
    public static bool? Notifications { get => Get("useNotifications"); set => Set("useNotifications", value); }
    public static bool? Health { get => Get("useHealth"); set => Set("useHealth", value); }
    public static bool? Calendar { get => Get("useCalendar"); set => Set("useCalendar", value); }

    public static void Forget() => Notifications = Health = Calendar = null;

    private static bool? Get(string key) => Preferences.ContainsKey(key) ? Preferences.Get(key, false) : null;

    private static void Set(string key, bool? value)
    {
        if (value is { } known) Preferences.Set(key, known);
        else Preferences.Remove(key);
    }
}
