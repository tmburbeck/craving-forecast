using System.Numerics;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace CravingForecast.Mobile.Pages;

/// <summary>The Insights tab: what Salus is noticing, in sentences, then what it remembers and the account.</summary>
public sealed class InsightsView : ContentView
{
    private readonly ForecastStore _store;
    private readonly AuthService _auth;
    private readonly NudgeScheduler _nudges;
    private readonly ContentView _noticing = new(); // drawn again when the forecast changes, so the rest holds still
    private readonly ScrollView _scroll;
    private readonly HelpingView _helping;
    private readonly YoursView _yours;
    private ForecastDto? _drawn;

    public InsightsView(ForecastStore store, AuthService auth, NudgeScheduler nudges)
    {
        _store = store;
        _auth = auth;
        _nudges = nudges;
        _helping = new HelpingView(store);
        _yours = new YoursView(store);
        var page = UI.Stack(20, _noticing, new WeeklyView(store), _helping, _yours, new PhoneSettingsView(store, nudges), new NotificationChoicesView(store), new KeptAnswersView(store), new GlpSettingView(store), UI.Stack(0,
            UI.WebLink("Help & FAQ", "help", color: Theme.Link),
            UI.WebLink("Find support", "support", color: Theme.Link),
            UI.Plain(AccountText.Link, async () => await Navigation.PushModalAsync(App.Instance.Create<YourAccountPage>()), Theme.Link).Also(b => b.HorizontalOptions = LayoutOptions.Center),
            Quiet("Sign out", SignOut, 16),
            Quiet("Delete my account", async () => await Navigation.PushModalAsync(App.Instance.Create<DeleteAccountPage>()), 14),
            UI.WebLink("Privacy policy", "privacy", 14)));
        page.Padding = new Thickness(20, 16, 20, HomePage.BarSpace + 28);
        Content = _scroll = new ScrollView { Content = page };
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    /// <summary>
    /// Back to choosing a look, on a screen that was just drawn again in the new one. The weekly card above can arrive a moment later and
    /// push it down, so this looks again a few times, unless someone has started scrolling.
    /// </summary>
    public void ShowLooks() => Loaded += async (_, _) =>
    {
        var left = 0.0;
        foreach (var wait in new[] { 50, 250, 700, 1000 })
        {
            await Task.Delay(wait);
            if (Math.Abs(_scroll.ScrollY - left) > 1) return;
            await _scroll.ScrollToAsync(_yours.Looks, ScrollToPosition.Center, false);
            left = _scroll.ScrollY;
        }
    };

#if DEBUG
    /// <summary>For the simulator's pictures.</summary>
    public void ShowEnd() => Loaded += async (_, _) => { await Task.Delay(1500); await _scroll.ScrollToAsync(0, _scroll.ContentSize.Height, false); };
    public void ShowHelping() => Loaded += async (_, _) => { await Task.Delay(1500); await _scroll.ScrollToAsync(_helping, ScrollToPosition.Center, false); };
#endif

    private static Button Quiet(string text, Action onTap, double size) =>
        UI.Plain(text, onTap, Theme.Muted).Also(b => { b.FontSize = size; b.HorizontalOptions = LayoutOptions.Center; });

    private void Render()
    {
        var f = _store.Forecast;
        _scroll.IsVisible = f is not null;
        if (f is null || ReferenceEquals(f, _drawn)) return;
        _drawn = f;

        var noticing = Noticing.From(f);
        var all = UI.Stack(20, UI.Stack(8, UI.Heading("What Salus is noticing"), UI.Body(noticing.Summary)), new GrowIn(Found(f, noticing.Main)));
        for (var i = 0; i < noticing.More.Count; i++)
            all.Add(UI.Card(UI.Stack(6, UI.Title(noticing.More[i].Title), UI.Body(noticing.More[i].Detail)), i % 2 == 0 ? Theme.Card : Theme.Sage, outline: false, padding: 22));

        var today = UI.Stack(8, UI.Title("What's shaping today"));
        if (f.ContextFactors.Count == 0)
            today.Add(UI.Body(f.Sleep is null ? "Nothing yet. Answer \"How did you sleep?\" on Today to add something." : "Nothing unusual, so the forecast follows your usual days."));
        else today.Add(UI.List(f.ContextFactors.Select(x => x.Label)));
        all.Add(UI.Card(today, Theme.Soft, outline: false, padding: 22));

        if (f.Archetypes.Count > 0)
        {
            var quiz = UI.Stack(10, UI.Title("Your quiz gave Salus a starting point"), UI.Body("These are common patterns, not things it has noticed about you."));
            foreach (var a in f.Archetypes)
                quiz.Add(new Label
                {
                    LineHeight = 1.15,
                    FormattedText = new FormattedString
                    {
                        Spans =
                        {
                            new Span { Text = $"{a.Name}. ", FontFamily = UI.Font(Weight.SemiBold), FontSize = 16, TextColor = Theme.Ink },
                            new Span { Text = a.Description, FontFamily = UI.Font(Weight.Regular), FontSize = 16, TextColor = Theme.Body }
                        }
                    }
                });
            all.Add(UI.Card(quiz, outline: false, padding: 22));
        }
        _noticing.Content = all;
    }

    private static View Found(ForecastDto f, Noticed main)
    {
        var title = UI.Heading(main.Title, 28);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        title.TextColor = Theme.OnDark;
        var detail = UI.Body(main.Detail);
        detail.TextColor = Theme.OnDark;

        var curve = Noticing.Hills(f);
        var hills = new GraphicsView { Drawable = new PatternDrawing(curve), HeightRequest = 150, BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(hills, false); // the words above say the same
        var times = new AbsoluteLayout { HeightRequest = 32, BackgroundColor = Theme.NightLeafRaised };
        foreach (var (name, hour) in PatternLand.Times)
        {
            var label = UI.Text(name, 14, Weight.Regular, Theme.OnDark);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AutomationProperties.SetIsInAccessibleTree(label, false);
            times.Add(label);
            times.SizeChanged += (_, _) => times.SetLayoutBounds(label, new Rect(Math.Min(curve.Along(hour) * times.Width - 45, times.Width - 82), 8, 90, 24));
        }
        var note = UI.Text("Not quite right? Check-ins and the evening checkout on Today both change what Salus notices.", 14, Weight.Regular, Theme.OnDark);
        note.LineHeight = 1.15;

        return UI.Card(UI.Stack(0,
                UI.Stack(8, title, detail).WithPadding(new Thickness(24, 24, 24, 12)),
                hills, times,
                new ContentView { Content = note, Padding = new Thickness(24, 16, 24, 20), BackgroundColor = Theme.NightLeafRaised }),
            Theme.NightLeaf, outline: false, padding: 0);
    }

    private async void SignOut()
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is not null && !await page.DisplayAlertAsync("Sign out?", "Your forecast stays saved to your account. Reminders stop on this phone until you sign in again.", "Sign out", "Cancel"))
            return;
        _nudges.CancelAll();
        await _auth.SignOutAsync();
    }
}

/// <summary>The hills under what Salus is noticing. The shapes come from <see cref="PatternLand"/>, which the web app draws too.</summary>
internal sealed class PatternDrawing(DayCurve curve) : IDrawable
{
    private readonly string _ridge = PatternLand.Ridge(curve);

    public void Draw(ICanvas canvas, RectF area)
    {
        var stretch = Matrix3x2.CreateScale(area.Width / 1000, area.Height / (float)PatternLand.Height);
        PathF Shape(string path, float down = 0) => LandscapeDrawing.Shape(path, Matrix3x2.CreateTranslation(0, down) * stretch);

        canvas.Plain(Theme.NightLeafRaised);
        canvas.FillPath(Shape(PatternLand.Closed(PatternLand.BackHill)));
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Theme.Watch), new PaintGradientStop(1, Theme.Leaf3)], new Point(0, .1), new Point(0, .9)), area);
        canvas.FillPath(Shape(PatternLand.Closed(_ridge)));
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.StrokeSize = 1;
        for (var i = 0; i < 7; i++)
        {
            canvas.StrokeColor = Theme.Sunlit.WithAlpha(.5f - i * .06f);
            canvas.DrawPath(Shape(_ridge, 9 + i * 14));
        }
        canvas.RestoreState();
    }
}

/// <summary>Where someone changes their mind about what Salus remembers.</summary>
internal sealed class KeptAnswersView : ContentView
{
    private readonly ForecastStore _store;
    private bool _busy, _confirming, _error;

    public KeptAnswersView(ForecastStore store)
    {
        _store = store;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    private void Render()
    {
        IsVisible = _store.Asks is not null;
        if (_store.Asks is not { } asks) { _confirming = _error = false; return; }

        var card = UI.Stack(12);
        void Say(string text) => card.Add(UI.Body(text).Also(l => l.TextColor = Theme.Ink));
        void Offer(params View[] answers) => card.Add(UI.Wrap(answers));
        View Set(string text, bool keep) => UI.Pill(text, false, () => Keep(keep));

        if (asks.Again)
        {
            Say(LoopText.KeptBefore);
            Offer(Set("Remember all of it", true), Set("Stop and erase", false));
        }
        else if (asks.KeepAnswers == true)
        {
            Say(LoopText.KeptOn);
            if (_confirming)
            {
                card.Add(UI.Text("Erase them for good? Your craving check-ins and forecast stay.", 16, Weight.SemiBold));
                Offer(Set("Stop and erase", false), UI.Pill("Keep them", false, () => { _confirming = false; Render(); }));
            }
            else Offer(UI.Pill("Stop remembering", false, () => { _confirming = true; Render(); }));
        }
        else
        {
            Say(LoopText.KeptOff);
            Offer(Set("Start remembering", true));
        }
        if (_error) card.Add(UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText));
        Content = UI.Stack(10, UI.Caps("Your check-in answers"), UI.Card(card, outline: false, padding: 20));
    }

    private async void Keep(bool keep)
    {
        if (_busy) return;
        _busy = true;
        _error = false;
        try
        {
            await _store.KeepAnswersAsync(keep);
            _confirming = false;
        }
        catch (Exception) { _error = true; }
        finally
        {
            _busy = false;
            Render();
        }
    }
}

/// <summary>The way in to the GLP-1 mode, on or off.</summary>
internal sealed class GlpSettingView : ContentView
{
    private readonly ForecastStore _store;

    public GlpSettingView(ForecastStore store)
    {
        _store = store;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    private void Render()
    {
        var stage = _store.Asks?.Glp?.Stage;
        Content = UI.Stack(10, UI.Caps("GLP-1 medicine"), UI.Card(UI.Stack(12,
            UI.Body(GlpText.Setting(stage)).Also(l => l.TextColor = Theme.Ink),
            UI.Pill(stage is null ? "See how" : "Change or turn off", false, () => GlpPage.Open(this)).Also(b => b.HorizontalOptions = LayoutOptions.Start)), outline: false, padding: 20));
    }
}
