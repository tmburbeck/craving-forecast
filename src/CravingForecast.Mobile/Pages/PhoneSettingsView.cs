using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>What the phone can do for someone: said on Today as an offer, and in Insights as a setting.</summary>
internal static class PhoneText
{
    public const string NotifyOn = "Turn on notifications";
    public const string NotifyDone = "Notifications are on.";
    public const string NotifyBlocked = "Notifications are off for Salus in this phone's settings. You can turn them on there.";

    public const string SignalsTitle = "Let your phone answer for you";
    /// <summary>What the phone calls the place where its health data is kept.</summary>
    public static readonly string Health = OperatingSystem.IsAndroid() ? "Health Connect" : "Apple Health";
    public static readonly string HealthOffer = $"Salus can take last night's sleep and yesterday's steps from {Health}, and busy days from your calendar. Only a word for each is saved, never the hours, steps or events.";
    public const string CalendarOffer = "Salus can notice busy days from your calendar. Only a yes or no is saved, never the events.";

    public static readonly string HealthOn = $"Use {Health}";
    public static readonly string HealthDone = $"Thanks. If {Health} has your sleep, Salus will use it.";
    public static readonly string HealthUsed = $"Salus takes last night's sleep and yesterday's steps from {Health}, and saves only a word for each."
        + (OperatingSystem.IsAndroid() ? "" : " To change what it can see, open the Health app.");
    public static readonly string HealthBlocked = $"{Health} isn't sharing with Salus. You can change that in this phone's settings.";
    public static readonly string HealthUnused = $"Salus isn't using {Health}. It can take last night's sleep and yesterday's steps from there, and save only a word for each.";

    public const string CalendarOn = "Use my calendar";
    public const string CalendarDone = "Thanks. Busy days now shape your forecast.";
    public const string CalendarBlocked = "Your calendar is off for Salus in this phone's settings. You can turn it on there.";
    public const string CalendarUsed = "Salus checks your calendar for back-to-back meetings, and saves only a yes or no.";
    public const string CalendarUnused = "Salus isn't using your calendar. It can check for back-to-back meetings, and save only a yes or no.";
}

/// <summary>Notifications, Apple Health or Health Connect, and the calendar, each with its own switch.</summary>
internal sealed class PhoneSettingsView : ContentView
{
    private readonly ForecastStore _store;
    private readonly NudgeScheduler _nudges;
    private bool _allowed, _healthBlocked, _calendarBlocked, _busy, _error;

    public PhoneSettingsView(ForecastStore store, NudgeScheduler nudges)
    {
        _store = store;
        _nudges = nudges;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        // Someone may have been to the phone's settings and back.
        Window? window = null;
        Loaded += (_, _) => { window = Window; if (window is not null) window.Resumed += Check; Check(null, EventArgs.Empty); };
        Unloaded += (_, _) => { if (window is not null) window.Resumed -= Check; };
        Render();
    }

    private async void Check(object? sender, EventArgs e)
    {
        try { _allowed = await _nudges.AllowedAsync(); }
        catch (Exception) { _allowed = false; }
        Render();
    }

    private void Render()
    {
        var notify = PhoneChoices.Notifications == true;
        var all = UI.Stack(10, UI.Caps("On this phone"), Setting("Notifications",
            !notify ? "Off on this phone." : _allowed ? ChoicesText.Expect(_store.Asks?.Notifications, DateTimeOffset.Now) : PhoneText.NotifyBlocked,
            notify && !_allowed ? OpenSettings() : null,
            UI.Pill(notify ? "Turn off" : PhoneText.NotifyOn, false, () => Run(async () => _allowed = await _store.UseNotificationsAsync(!notify) && await _nudges.AllowedAsync()))));

        if (_store.HealthAvailable)
        {
            var health = PhoneChoices.Health == true;
            all.Add(Setting(PhoneText.Health, health ? PhoneText.HealthUsed : _healthBlocked ? PhoneText.HealthBlocked : PhoneText.HealthUnused,
                // The iPhone doesn't let an app open the Health app at the right place.
                OperatingSystem.IsAndroid() && (health || _healthBlocked) ? UI.Pill("Open settings", false, _store.OpenHealthSettings) : null,
                UI.Pill(health ? "Stop using it" : PhoneText.HealthOn, false, () => Run(async () => _healthBlocked = !await _store.UseHealthAsync(!health)))));
        }

        var calendar = PhoneChoices.Calendar == true;
        all.Add(Setting("Calendar", calendar ? PhoneText.CalendarUsed : _calendarBlocked ? PhoneText.CalendarBlocked : PhoneText.CalendarUnused,
            _calendarBlocked && !calendar ? OpenSettings() : null,
            UI.Pill(calendar ? "Stop using it" : PhoneText.CalendarOn, false, () => Run(async () => _calendarBlocked = !await _store.UseCalendarAsync(!calendar)))));
        if (_error) all.Add(UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText));
        Content = all;
    }

    private static Button OpenSettings() => UI.Pill("Open settings", false, AppInfo.ShowSettingsUI);

    private static View Setting(string title, string text, params View?[] answers) =>
        UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(title), UI.Body(text)), UI.Wrap(answers.OfType<View>())), outline: false, padding: 20);

    private async void Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        _error = false;
        try { await action(); }
        catch (Exception) { _error = true; }
        finally
        {
            _busy = false;
            Render();
        }
    }
}

/// <summary>Which notifications come, and a day off from them. The same on every device, unlike the switch above it.</summary>
internal sealed class NotificationChoicesView : ContentView
{
    private readonly ForecastStore _store;
    private bool _busy, _error;

    public NotificationChoicesView(ForecastStore store)
    {
        _store = store;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    private void Render()
    {
        IsVisible = _store.Asks?.Notifications is not null;
        if (_store.Asks is not { Notifications: { } choices } asks) return;

        var now = DateTimeOffset.Now;
        var paused = choices.PausedAt(now);
        var card = UI.Stack(12, UI.Body(ChoicesText.Describe(choices, now, asks.Glp?.MealHours.Count > 0)).Also(l => l.TextColor = Theme.Ink),
            Switch(ChoicesText.HeadsUps, choices.HeadsUps, new(HeadsUps: !choices.HeadsUps)),
            Switch(ChoicesText.Checkout, choices.Checkout, new(Checkout: !choices.Checkout)));
        if (paused || choices.HeadsUps || choices.Checkout)
            card.Add(UI.Pill(paused ? ChoicesText.Resume : ChoicesText.Pause, false, () => Choose(new(Paused: !paused))).Also(b => b.HorizontalOptions = LayoutOptions.Start));
        if (_error) card.Add(UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText));
        Content = UI.Stack(10, UI.Caps(ChoicesText.Title), UI.Card(card, outline: false, padding: 20));
    }

    private View Switch(string name, bool on, NotificationsRequest change)
    {
        var row = new Grid { MinimumHeightRequest = 44, ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var toggle = new Switch { IsToggled = on, OnColor = Theme.Leaf, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(toggle, name);
        toggle.Toggled += (_, _) => Choose(change);
        row.Add(UI.Text(name, 16, Weight.SemiBold).Also(l => l.VerticalOptions = LayoutOptions.Center), 0);
        row.Add(toggle, 1);
        return row;
    }

    private async void Choose(NotificationsRequest change)
    {
        if (_busy) return;
        _busy = true;
        _error = false;
        try { await _store.ChooseNotificationsAsync(change); }
        catch (Exception) { _error = true; }
        _busy = false;
        Render(); // also puts a switch back that wasn't saved
    }
}
