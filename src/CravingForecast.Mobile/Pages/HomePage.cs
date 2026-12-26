using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>The main screen: Today and Insights, with a floating bar that holds the check-in button between them.</summary>
public sealed class HomePage : ContentPage
{
    /// <summary>The room the floating bar and the phone's bottom edge take, which each tab leaves free at its end.</summary>
    public const double BarSpace = 126;

    private readonly ForecastStore _store;
    private readonly TodayView _today;
    private readonly InsightsView _insights;
    private readonly BoxView _above = new();
    private readonly BoxView _below = new();
    private readonly Grid _pages = new() { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
    private readonly Sheet _todayPage;
    private readonly Sheet _insightsPage;
    private Action? _turning;
    private readonly Button _todayTab;
    private readonly Button _insightsTab;
    private bool _showingInsights;
    private bool? _darkText;

    public HomePage(ForecastStore store, AuthService auth, NudgeScheduler nudges)
    {
        _store = store;
        _today = new TodayView(store);
        _insights = new InsightsView(store, auth, nudges);
        _todayTab = Tab("Today", () => Select(false));
        _insightsTab = Tab("Insights", () => Select(true));
        var checkIn = Tab("Check in", async () => await Navigation.PushModalAsync(App.Instance.Create<CheckInPage>()));
        checkIn.BackgroundColor = Theme.Leaf;
        checkIn.TextColor = Theme.OnLeaf;
        checkIn.HeightRequest = 60;
        checkIn.CornerRadius = 30;
        checkIn.MinimumWidthRequest = 112;

        var tabs = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }
        };
        tabs.Add(_todayTab, 0);
        tabs.Add(checkIn, 1);
        tabs.Add(_insightsTab, 2);
        var bar = new Border
        {
            Content = tabs,
            HeightRequest = 76,
            Padding = new Thickness(8, 0),
            Margin = new Thickness(16, 0, 16, 8),
            VerticalOptions = LayoutOptions.End,
            BackgroundColor = Theme.Card,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 38 },
            Shadow = new Shadow { Brush = new SolidColorBrush(Theme.Shade), Opacity = 0.22f, Radius = 30, Offset = new Point(0, 10) }
        };

        // Two plain halves behind Today carry the sky up behind the clock and the soil down to the bottom edge.
        var halves = new Grid
        {
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None),
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Star) }
        };
        halves.Add(_above, 0, 0);
        halves.Add(_below, 0, 1);
        _todayPage = new Sheet(halves, Clear(_today));
        _insightsPage = new Sheet(new BoxView { Color = Theme.Page }, Clear(_insights));
        _pages.Add(_todayPage);
        var floating = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container), InputTransparent = true, CascadeInputTransparent = false, Children = { bar } };
        Content = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None), Children = { _pages, floating } };

        // Pages scroll on behind the bar to the very bottom of the phone; the bar itself stays clear of the edge.
        static Grid Clear(View page) => new() { SafeAreaEdges = new SafeAreaEdges(Sheets.Side, SafeAreaRegions.Container, Sheets.Side, SafeAreaRegions.None), Children = { page } };

        _today.LightChanged += Light;
        Loaded += async (_, _) => await App.Instance.ShowCheckInAsync(this);
        Select(false);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Light();
        Dispatcher.Dispatch(App.Instance.Dress); // a look picked on the web can arrive while something else is open on top
        // Coming straight from the quiz, only the forecast is known; run the morning sync for nudges and prompts.
        try { await (_store.Synced ? _store.ReturnAsync() : _store.LoadAsync()); }
        catch { /* keep showing the forecast from onboarding; pull to refresh retries */ }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _store.ForgetComfort();
        SystemBars.UseDarkText(true);
        _darkText = null;
    }

    protected override bool OnBackButtonPressed()
    {
        if (!_showingInsights) return base.OnBackButtonPressed();
        Select(false);
        return true;
    }

    /// <summary>Shows another hour on Today.</summary>
    public void Look(double hour) => _today.Look(hour);

#if DEBUG
    public void ShowOpen(string? title) => _today.ShowOpen(title);
    public void ShowLower(bool end = false) => _today.ShowLower(end);
    public void ShowInsights(bool end, bool helping = false) { Select(true); if (end) _insights.ShowEnd(); if (helping) _insights.ShowHelping(); }
    public void ShowInsights(int after) => Loaded += async (_, _) => { await Task.Delay(after); Select(true); };
    public void ShowSleep() => _today.ShowSleep();
#endif

    /// <summary>Opens the Insights tab.</summary>
    public void ShowInsights() => Select(true);

    public bool ShowingInsights => _showingInsights;

    public void ShowLooks()
    {
        Select(true);
        _insights.ShowLooks();
    }

    private void Select(bool insights)
    {
        if (insights) _store.ForgetComfort();
        if (insights != _showingInsights) Turn(insights);
        _showingInsights = insights;
        Mark(_todayTab, "Today", !insights);
        Mark(_insightsTab, "Insights", insights);
        Light();
    }

    /// <summary>Insights lies to the right of Today, and the garden's vine turns from one to the other. Both stay where they were scrolled to.</summary>
    private void Turn(bool insights)
    {
        _turning?.Invoke();
        if (_insightsPage.Parent is null) _pages.Add(_insightsPage);
        var (old, next) = insights ? (_todayPage, _insightsPage) : (_insightsPage, _todayPage);
        next.IsVisible = true;
        if (Vines.Grow && _pages.Width > 0) _turning = Vines.Turn(_pages, old, next, back: !insights, Hide);
        else Hide();

        void Hide()
        {
            _turning = null;
            old.IsVisible = false;
        }
    }

    private void Light()
    {
        _above.Color = _today.Top ?? Theme.Page;
        _below.Color = _today.Light?.Soil ?? Theme.Page;
        var dark = (_showingInsights ? Theme.Page : _above.Color).GetLuminosity() > .5f;
        if (dark != _darkText) SystemBars.UseDarkText(dark); // the sky changes color many times while the light moves
        _darkText = dark;
    }

    private static Button Tab(string text, Action onTap)
    {
        var tab = UI.Plain(text, onTap, Theme.Ink);
        tab.HeightRequest = 52;
        tab.CornerRadius = 26;
        tab.Padding = new Thickness(18, 0);
        tab.MinimumWidthRequest = 88;
        tab.HorizontalOptions = LayoutOptions.Center;
        tab.VerticalOptions = LayoutOptions.Center;
        return tab;
    }

    private static void Mark(Button tab, string name, bool active)
    {
        tab.BackgroundColor = active ? Theme.Soft : Colors.Transparent;
        SemanticProperties.SetDescription(tab, active ? $"{name}, selected" : name);
    }
}
