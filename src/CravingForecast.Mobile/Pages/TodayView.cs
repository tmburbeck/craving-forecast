using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace CravingForecast.Mobile.Pages;

/// <summary>The Today tab: the day as a landscape to look through, then what's next and today's small questions, set in the soil.</summary>
public sealed class TodayView : ContentView
{
    private readonly ForecastStore _store;
    private readonly RefreshView _refresh = new() { RefreshColor = Theme.Leaf };
    private readonly ScrollView _scroll = new();
    private readonly HashSet<DayPart> _came = []; // times of day picked in the evening checkout, until it is sent
    private bool _busy;
    private string? _asked; // the small question that has already grown in, so answering part of it doesn't start its vine again
    private string? _notice;
    private double? _look; // the hour someone moved to; null follows the clock
    private Action? _drawSky;
    private readonly List<Action<Color>> _onSoil = []; // colors the words that sit straight on the soil, which can be dark or pale
    private ForecastDto? _drawn;
    private VerticalStackLayout? _soil;
    private string? _open; // the one line that is open
    private readonly List<Action> _folds = [];
    private string? _fullnessReply;

    // Kept on this phone only, so the server never learns who said "No thanks".
    private const string GlpDismissedKey = "glpOfferDismissed";
    private static string Today => $"{DateTime.Now:yyyy-MM-dd}";

    public TodayView(ForecastStore store)
    {
        _store = store;
        _refresh.Command = new Command(async () =>
        {
            _notice = null;
            try { await _store.LoadAsync(force: true); }
            catch (Exception) { await UI.Alert("Couldn't refresh", "Check your connection and try again."); }
            finally { _refresh.IsRefreshing = false; }
        });
        _refresh.Content = _scroll;
        Content = _refresh;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    /// <summary>The light on the land, so the page around this view can match it. Null when there's no forecast to draw.</summary>
    internal Light? Light { get; private set; }

    /// <summary>The color at the very top of the sky.</summary>
    internal Color? Top => Light is null ? null : _garden is null ? Light.Sky : Theme.PaintedSky(_garden.Sight.Light).Top;

    private PaintedGarden? _garden; // instead of the drawn hills, except with the ocean look

    public event Action? LightChanged;

    /// <summary>Shows another hour of the day, or the present one for null.</summary>
    public void Look(double? hour)
    {
        _look = hour;
        _drawSky?.Invoke();
    }

    private void Render()
    {
        if (_store.Forecast is not { } f)
        {
            _drawSky = null;
            SetLight(null);
            _scroll.Content = UI.Stack(8, UI.Title("No forecast yet"), UI.Body("Pull down to try again.")).WithPadding(new Thickness(20, 24));
            return;
        }

        if (_store.Notice is { } news) (_notice, _store.Notice) = (news, null);

        // The land only changes with the forecast. Leaving it in place keeps the page from jumping when a card below it changes.
        if (!ReferenceEquals(f, _drawn) || _drawSky is null)
        {
            _drawn = f;
            _scroll.Content = Land(f, _soil = new VerticalStackLayout { Spacing = 16, Padding = new Thickness(16, 8, 16, HomePage.BarSpace + 28) });
        }
        Fill(_soil!, f);
        _drawSky!();
    }

    private void Fill(VerticalStackLayout soil, ForecastDto f)
    {
        soil.Clear();
        _folds.Clear();
        if (_notice is not null) soil.Add(Notice(_notice));
        var asks = _store.Asks;
        if (asks?.Checkout is null) _came.Clear();

        // One of these small questions at a time. A new one grows in with a vine.
        if (asks?.FollowUp is { } ask)
            Ask("follow-up", SmallQuestion(LoopText.Question(ask.Choice), [.. FollowUps.AnswersFor(ask.Choice), FollowUpAnswer.Passed],
                LoopText.Answer, a => Run(() => _store.FollowUpAsync(ask, a), LoopText.Thanks(a))));
        else if (_store.WentWell is { } well) Ask("helped", WhatHelped(well));
        else if (_store.CheckoutBody) Ask("body", Question(FullnessText.Question, FullnessText.Lead(MealMoment.EndOfDay), Fullness(MealMoment.EndOfDay)));
        else if (asks?.Checkout is { } checkout) Ask("checkout", CheckoutAsk(checkout));
        else if (asks?.Glp is { } due && (due.AskComfort || due.AskChange || _store.ComfortGiven is not null))
            Ask("medicine", new GlpAskView(_store, due, reply => { _notice = reply; Render(); }));
        else if (_store.NeedsSleepTap && DateTime.Now.Hour >= SleepText.AskFromOn(f)) Ask("sleep", SleepPrompt());
        else _asked = null;

        if (asks?.Vesta is { } vesta) soil.Add(VestaArt.Card(vesta, VestaPage.Talked(vesta.Time), () => VestaPage.Open(this, vesta.Time)));
        soil.Add(Explore(f, asks));

        var support = UI.WebLink("Eating feels harder lately? Find support", "support", 15);
        support.HorizontalOptions = LayoutOptions.Start;
        var advice = UI.Text("General patterns, not medical advice.", 14).Also(l => l.Margin = new Thickness(8, 0));
        soil.Add(UI.Stack(0, support, advice));
        _onSoil.Clear();
        _onSoil.Add(ink => support.TextColor = advice.TextColor = ink);

        void Ask(string about, View card)
        {
            soil.Add(_asked == about ? card : new GrowIn(card));
            _asked = about;
        }
    }

    /// <summary>The headline, the hills and a slider for looking through the day, with the soil's cards below. Moving it changes these in place, so the slider stays under the finger.</summary>
    private View Land(ForecastDto f, View soil)
    {
        var day = UI.Text($"{f.Date.ToDateTime(TimeOnly.MinValue):dddd}", 15, Weight.SemiBold);
        day.VerticalOptions = LayoutOptions.Center;
        var sleep = f.Sleep ?? ForecastStore.SleepTapToday;
        var sleptWord = UI.Text($"Sleep: {(sleep is { } known ? SleepText.Of(known).ToLowerInvariant() : SleepText.NoAnswer)}", 15, Weight.SemiBold);
        var sleptDot = Dot(sleep);
        sleptWord.VerticalOptions = LayoutOptions.Center;
        var slept = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.End, MinimumHeightRequest = 48, BackgroundColor = Colors.Transparent, Children = { sleptDot, sleptWord } };
        var now = UI.Pill("Back to now", false, () => Look(null));
        now.Margin = 0;
        now.BorderWidth = 0;
        now.HorizontalOptions = LayoutOptions.End;
        var top = new Grid { HeightRequest = 48, Children = { day, slept, now } };

        var headline = UI.Heading("", 36);
        var detail = UI.Body("");
        // Tall enough for a two-line headline and what follows it, so the hills hold still while someone looks along them.
        var words = UI.Stack(10, top, headline, detail);
        words.Padding = new Thickness(24, 8, 24, 0);
        words.MinimumHeightRequest = 226;

        var curve = new DayCurve(f);
        var drawn = Theme.Look == SalusLook.Ocean ? new LandscapeView(f, 0) { HeightRequest = -1 } : null;
        var rail = drawn is null ? new DayRail(f) : null;
        _garden = rail is null ? null : new PaintedGarden(GardenSight.At(12, .5) with { Plants = 1 }, plants: true) { Skyline = 290, Fade = 150, Over = rail.Draw, TopChanged = _ => LightChanged?.Invoke() };
        View land = _garden is null ? drawn! : _garden;
        View? why = null;
        if (sleep is { } answer)
        {
            why = SleepWhy(answer);
            why.IsVisible = false;
            sleptWord.TextDecorations = TextDecorations.Underline;
            SemanticProperties.SetDescription(slept, $"{sleptWord.Text}. Why, and change it");
            slept.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => why.IsVisible = !why.IsVisible) });
        }
        _sleepWhy = why;

        List<Label> names = [];
        var hours = new AbsoluteLayout { HeightRequest = 20, Margin = new Thickness(24, 0, 24, 8), VerticalOptions = LayoutOptions.End, InputTransparent = true };
        foreach (var (text, along) in new[] { ("Morning", 0), ("Midday", curve.Along(12)), ("Evening", curve.Along(18)), ("Night", 1) })
        {
            var label = UI.Text(text, 14, Weight.SemiBold);
            names.Add(label);
            AutomationProperties.SetIsInAccessibleTree(label, false);
            AbsoluteLayout.SetLayoutFlags(label, AbsoluteLayoutFlags.PositionProportional);
            AbsoluteLayout.SetLayoutBounds(label, new Rect(along, 0, AbsoluteLayout.AutoSize, AbsoluteLayout.AutoSize));
            hours.Children.Add(label);
        }
        var hills = new RowDefinition(rail is null ? new GridLength(DayLandscape.Height - 72) : HillsRow(_scroll.Height));
        var sky = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), hills } };
        if (rail is not null) _scroll.SizeChanged += (_, _) => hills.Height = HillsRow(_scroll.Height);
        sky.Add(land, 0, 0);
        Grid.SetRowSpan(land, 2);
        sky.Add(words, 0, 0);
        sky.Add(hours, 0, 1);
        if (why is not null)
        {
            sky.Add(why, 0, 0); // floats over the hills, so opening it moves nothing
            Grid.SetRowSpan(why, 2);
        }

        var moving = false; // true while this code moves the slider, rather than a finger
        var slider = new Slider
        {
            Maximum = curve.LastHour - .25, Minimum = DayCurve.FirstHour,
            Margin = new Thickness(20, 0, 20, 8)
        };
        slider.ValueChanged += (_, e) => { if (!moving) Look(Math.Round(e.NewValue * 4) / 4); };
        slider.DragStarted += (_, _) => _held = true;
        slider.DragCompleted += (_, _) => _held = false;

        var page = UI.Stack(0, sky, soil);
        if (rail is null) page.Insert(1, slider);
        else
        {
            // The bead on the rail is what someone sees and moves. The phone's own slider lies over it, all but clear, so it can also be read aloud and
            // stepped through. At 0 it would stop taking touches. It rises and falls with the bead, to stay under the finger.
            slider.Opacity = .02;
            slider.HeightRequest = 44;
            slider.Margin = new Thickness(10, 0, 10, DayRail.Foot - 22);
            slider.VerticalOptions = LayoutOptions.End;
            var tap = new TapGestureRecognizer(); // a tap on the hills goes to that time too
            tap.Tapped += (_, e) => { if (e.GetPosition(sky) is { } at) Look(Math.Round(Math.Clamp(rail.Hour((at.X - DayRail.Side) / (sky.Width - 2 * DayRail.Side)), slider.Minimum, slider.Maximum) * 4) / 4); };
            var touch = new BoxView { Color = Colors.Transparent };
            AutomationProperties.SetIsInAccessibleTree(touch, false);
            touch.GestureRecognizers.Add(tap);
            sky.Insert(1, touch);
            Grid.SetRow(touch, 1);
            sky.Add(slider, 0, 1);
        }
        _drawSky = () =>
        {
            var clock = DateTime.Now;
            var hour = _look ?? clock.Hour + clock.Minute / 60.0;
            var outlook = OutlookBuilder.For(f, clock, _store.SendsNextNudge);
            (headline.Text, detail.Text) = _look is { } look ? OutlookBuilder.At(f, (int)look) : (outlook.Headline, outlook.Detail);
            SetLight(Theme.LightAt(hour));
            day.TextColor = sleptWord.TextColor = headline.TextColor = detail.TextColor = Light!.SkyInk;
            page.BackgroundColor = Light.Soil;
            if (_garden is not null)
            {
                _garden.Soil = Light.Soil;
                slider.TranslationY = -rail!.Up(curve.Place(hour));
                _garden.Show(GardenSight.At(hour, curve.Along(hour)) with { Plants = 1 }, _held);
            }
            slider.MinimumTrackColor = slider.MaximumTrackColor = Light.SoilLine;
            slider.ThumbColor = Light.OnSoil;
            foreach (var name in names) name.TextColor = Light.OnSoil;
            foreach (var paint in _onSoil) paint(Light.OnSoil);
            now.IsVisible = _look is not null;
            sleptDot.Stroke = new SolidColorBrush(Light.SkyInk);
            slept.IsVisible = _look is null;
            if (_look is not null && why is not null) why.IsVisible = false;
            drawn?.Look(hour);
            if (Math.Abs(slider.Value - curve.Place(hour)) >= .25) // closer than that is a finger already on it
            {
                moving = true;
                slider.Value = curve.Place(hour);
                moving = false;
            }
            SemanticProperties.SetDescription(slider, $"Look through your day. {TimeText.Around((int)hour)}: {headline.Text}");
        };
        return page;
    }

    private bool _held; // a finger is on the slider

    /// <summary>The painted hills reach down to just above the floating bar, so the first card peeks out over it.</summary>
    private static GridLength HillsRow(double screen) => new(Math.Clamp(screen - HomePage.BarSpace - 50 - 226, 300, 470));

    private void SetLight(Light? light)
    {
        if (Equals(Light, light)) return;
        Light = light;
        LightChanged?.Invoke();
    }

    private static bool FromQuiz(ForecastDto f) => f.PersonalShare < 0.1;

    private View Coming(WindowCard card, bool fromQuiz)
    {
        var words = UI.Stack(12);
        if (card.Next)
        {
            words.Add(UI.Body(card.When));
            if (card.Ideas.Count > 0) words.Add(UI.List(card.Ideas));
            words.Add(UI.Text(Notes.Hunger, 16, Weight.SemiBold));
        }
        if (card.Later is { } later) words.Add(UI.Text(later, 14, Weight.Regular, Theme.Muted));
        if (fromQuiz) words.Add(UI.Text(TodayText.FromQuiz, 14, Weight.Regular, Theme.Muted));
        if (card.Ideas.Count > 0) words.Add(Left(GoToText.AddYours, () => GoTosPage.Open(this), Theme.Link));
        return words;
    }

    /// <summary>Everything nobody has to read: one line each, and a tap opens it.</summary>
    private View Explore(ForecastDto f, AsksDto? asks)
    {
        List<View> lines = [];
        var card = OutlookBuilder.CardFor(f, DateTime.Now);
        if (card.Line(FromQuiz(f)) is { } coming) lines.Add(Fold(coming, () => Coming(card, FromQuiz(f))));
        if (asks?.Glp is { } mode) lines.Add(Fold(GlpText.Heading(mode.Stage), () => Medicine(mode)));
        lines.Add(Fold(TodayText.Tip, Tip));
        if (asks is not null && !_store.CheckoutBody) lines.Add(Fold(TodayText.Fullness, FullnessAnytime));
        if (asks is { Glp: null } && !Preferences.Get(GlpDismissedKey, false)) lines.Add(Fold(GlpText.OfferTitle, GlpOffer));
        if (PhoneOffer() is var (title, offer)) lines.Add(Fold(title, offer));

        var list = UI.Stack(0, UI.Caps(TodayText.Explore).Also(l => l.Margin = new Thickness(0, 0, 0, 6)));
        foreach (var line in lines)
        {
            if (list.Count > 1) list.Add(new BoxView { HeightRequest = 1, Color = Theme.Ink.WithAlpha(.14f) });
            list.Add(line);
        }
        return UI.Card(list, Theme.Soft, outline: false, padding: new Thickness(22, 22, 22, 8));
    }

    /// <summary>One line that opens in place. Opening one closes the others, so there's never much to read at once.</summary>
    private View Fold(string title, Func<View> inside)
    {
        var name = UI.Text(title, 17, Weight.SemiBold).Also(l => l.VerticalOptions = LayoutOptions.Center);
        AutomationProperties.SetIsInAccessibleTree(name, false); // the button over it says the same
        var arrow = UI.Icon(Icons.Down, Theme.Link, 14);
        var tap = UI.Plain("", () =>
        {
            _open = _open == title ? null : title;
            foreach (var show in _folds) show();
        });
        var line = new Grid { MinimumHeightRequest = 56, ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        line.Add(name, 0);
        line.Add(arrow, 1);
        line.Add(tap, 0);
        Grid.SetColumnSpan(tap, 2);

        var body = new ContentView { Padding = new Thickness(0, 2, 0, 20) };
        void Show()
        {
            var open = _open == title;
            if (open != body.IsVisible || body.Content is null) body.Content = open ? inside() : null;
            body.IsVisible = open;
            arrow.Rotation = open ? 180 : 0;
            SemanticProperties.SetDescription(tap, $"{title}, {(open ? "open" : "closed")}");
        }
        _folds.Add(Show);
        Show();
        return UI.Stack(0, line, body);
    }

    private View SleepPrompt() => UI.Card(UI.Stack(12, UI.Title("How did you sleep?"),
        UI.Wrap(SleepText.Answers.Select(a => (View)UI.Pill(SleepText.Of(a), false, () => Run(() => _store.SetSleepAsync(a), Replies.Sleep(a)))))), Theme.Sage, outline: false, padding: 22);

    private View? _sleepWhy;

    private static Ellipse Dot(SleepQuality? sleep) => new()
    {
        WidthRequest = 14, HeightRequest = 14, VerticalOptions = LayoutOptions.Center, StrokeThickness = 1.5, Stroke = new SolidColorBrush(Theme.Ink),
        Fill = new SolidColorBrush(sleep is { } known ? Theme.Sleep(known) : Colors.Transparent)
    };

    /// <summary>What the sleep dot means, and a way to change the answer.</summary>
    private View SleepWhy(SleepQuality current)
    {
        var words = UI.Stack(12, UI.Text(SleepText.Why, 16));
        if (current != SleepQuality.Good) words.Add(UI.Body(SleepText.Kind));
        words.Add(UI.Wrap(SleepText.Answers.Select(a => (View)UI.Pill(SleepText.Of(a), a == current, () =>
        {
            if (a == current) _sleepWhy!.IsVisible = false;
            else Run(() => _store.SetSleepAsync(a), Replies.Sleep(a));
        }))));
        words.Add(UI.WebLink("Where this comes from", SleepText.SourceUrl, 14, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; }));
        var card = UI.Card(words, outline: false, padding: 22);
        card.Margin = new Thickness(24, 58, 24, 0);
        card.VerticalOptions = LayoutOptions.Start;
        card.Shadow = new Shadow { Brush = new SolidColorBrush(Theme.Shade), Opacity = .32f, Radius = 34, Offset = new Point(0, 14) };
        return card;
    }

    /// <summary>One tip a day, the same all day.</summary>
    private static View Tip()
    {
        var tip = DailyTips.For(DateOnly.FromDateTime(DateTime.Now));
        var words = UI.Heading(tip.Text, 22);
        SemanticProperties.SetHeadingLevel(words, SemanticHeadingLevel.None);
        return UI.Stack(8,
            words,
            UI.Body(tip.Try),
            UI.Text($"{tip.EvidenceText}. Checked {DailyTips.Checked}.", 14, Weight.Regular, Theme.Muted),
            UI.WebLink(tip.Source, tip.Url, 14, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; b.LineBreakMode = LineBreakMode.WordWrap; }));
    }

    private static Button Left(string text, Action onTap, Color? color = null) =>
        UI.Plain(text, onTap, color ?? Theme.Muted).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; });

    private View Medicine(GlpDto mode)
    {
        var words = UI.Stack(6, UI.Body($"One idea for today: {GlpText.TodaysIdea(mode.Stage, DateTime.Now)}."));
        if (mode.Relearning) words.Add(UI.Body(GlpText.Forecast(mode.Stage), 14));
        words.Add(Left("More, and when to call someone", () => GlpPage.Open(this), Theme.Link));
        return words;
    }

    private View GlpOffer() => UI.Stack(12, UI.Body(GlpText.OfferBody), UI.Wrap(
    [
        UI.Pill("See how", false, () => GlpPage.Open(this)),
        UI.Plain("No thanks", () => { Preferences.Set(GlpDismissedKey, true); Render(); }, Theme.Muted)
    ]));

    /// <summary>What this phone could do for someone, one offer at a time. The phone's own question comes only after a tap here.</summary>
    private (string Title, Func<View> Inside)? PhoneOffer()
    {
        static (string, Func<View>) Offer(string title, string body, Func<IEnumerable<View>> answers) =>
            (title, () => UI.Stack(12, UI.Body(body), UI.Wrap(answers())));

        if (PhoneChoices.Notifications is null)
            return Offer(TodayText.HeadsUps, TodayText.HeadsUpsBody, () =>
            [
                UI.Pill(PhoneText.NotifyOn, false, () => Use(() => _store.UseNotificationsAsync(true), PhoneText.NotifyDone, PhoneText.NotifyBlocked)),
                UI.Plain("Not now", () => { PhoneChoices.Notifications = false; Render(); }, Theme.Muted)
            ]);

        var health = _store.HealthAvailable && PhoneChoices.Health is null;
        if (!health && PhoneChoices.Calendar is not null) return null;
        return Offer(PhoneText.SignalsTitle, health ? PhoneText.HealthOffer : PhoneText.CalendarOffer, () =>
        {
            var answers = new List<View>();
            if (health) answers.Add(UI.Pill(PhoneText.HealthOn, false, () => Use(() => _store.UseHealthAsync(true), PhoneText.HealthDone, PhoneText.HealthBlocked)));
            if (PhoneChoices.Calendar is null) answers.Add(UI.Pill(PhoneText.CalendarOn, false, () => Use(() => _store.UseCalendarAsync(true), PhoneText.CalendarDone, PhoneText.CalendarBlocked)));
            answers.Add(UI.Plain("No thanks", () => { PhoneChoices.Health ??= false; PhoneChoices.Calendar ??= false; Render(); }, Theme.Muted));
            return answers;
        });
    }

    private void Use(Func<Task<bool>> turnOn, string done, string blocked)
    {
        var allowed = false;
        RunThen(async () => allowed = await turnOn(), () => allowed ? done : blocked);
    }

    // ---------- Hunger and fullness, in words ----------

    private View FullnessAnytime() => _fullnessReply is { } reply
        ? UI.Stack(12, UI.Text(reply, 16, Weight.SemiBold),
            UI.Pill("Answer again", false, () => { _fullnessReply = null; Render(); }).Also(b => b.HorizontalOptions = LayoutOptions.Start))
        : UI.Stack(12, UI.Body(FullnessText.Lead(MealMoment.Anytime)), Fullness(MealMoment.Anytime));

    /// <summary>The words in order down one stem. Every leaf is the same size, so no answer looks like the goal.</summary>
    private View Fullness(MealMoment moment)
    {
        var words = UI.Stack(8);
        foreach (var feeling in FullnessText.Scale)
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(new GridLength(38)), new ColumnDefinition(GridLength.Star) } };
            row.Add(new Polygon { Points = [new(0, 12), new(3, 4), new(10, 0), new(18, 0), new(15, 8), new(8, 12)], Fill = new SolidColorBrush(Theme.Leaf1), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 5, 0) }, 0);
            row.Add(UI.Pill(FullnessText.Of(feeling), false, () => Feel(moment, feeling)).Also(b => { b.Margin = 0; b.FontSize = 16; b.MinimumHeightRequest = 48; b.CornerRadius = 24; }), 1);
            words.Add(row);
        }
        var scale = new Grid();
        scale.Add(new BoxView { Color = Theme.Stem, WidthRequest = 4, CornerRadius = 2, HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(13, 10, 0, 10) });
        scale.Add(words);
        List<View> others = [UI.Pill(FullnessText.Of(BodyFeeling.NotSure), false, () => Feel(moment, BodyFeeling.NotSure))];
        if (moment != MealMoment.Anytime) others.Add(UI.Plain(FullnessText.Of(BodyFeeling.Passed), () => Feel(moment, BodyFeeling.Passed), Theme.Body));
        return UI.Stack(12, scale, UI.Wrap(others));
    }

    private async void Feel(MealMoment moment, BodyFeeling feeling)
    {
        if (_busy) return;
        _busy = true;
        string? reply;
        try { reply = await _store.FullnessAsync(moment, feeling); }
        catch (Exception) { reply = Replies.Failed; }
        finally { _busy = false; }
        // An answer nobody asked for is given further down the page, so its reply stays there too.
        if (moment == MealMoment.Anytime) _fullnessReply = reply;
        else _notice = reply;
        Render();
        if (reply is not null) SemanticScreenReader.Announce(reply);
    }

#if DEBUG
    /// <summary>For the simulator's pictures.</summary>
    public void ShowLower(bool end = false) => Loaded += async (_, _) => { await Task.Delay(1500); await _scroll.ScrollToAsync(0, end ? _scroll.ContentSize.Height : 640, false); };
    public void ShowOpen(string? title) { _open = title ?? OutlookBuilder.CardFor(_store.Forecast!, DateTime.Now).Line(true); Render(); }
    public void ShowSleep() { Preferences.Set($"sleepTap:{Today}", nameof(SleepQuality.Ok)); _drawn = null; Render(); _sleepWhy!.IsVisible = true; }
#endif

    // ---------- The evening checkout ----------

    /// <summary>The first half. Any number of times can be picked, and how the body feels comes after it.</summary>
    private View CheckoutAsk(CheckoutDto ask)
    {
        var parts = UI.Wrap(ask.Parts.Select(part => (View)UI.Pill(CheckoutText.Of(part), _came.Contains(part), () =>
        {
            if (!_came.Remove(part)) _came.Add(part);
            Render();
        })));
        var send = _came.Count > 0
            ? UI.Primary(CheckoutText.Done, () => Checkout(ask, [.. _came])).Also(b => { b.HeightRequest = 48; b.CornerRadius = 24; b.FontSize = 16; b.Padding = new Thickness(24, 0); b.Margin = new Thickness(0, 0, 8, 0); })
            : UI.Pill(CheckoutText.None, false, () => Checkout(ask, []));
        return Question(CheckoutText.Question, CheckoutText.Lead, UI.Stack(12, parts, UI.Wrap([send, UI.Plain(CheckoutText.Skip, () => Checkout(ask, null), Theme.Body)])));
    }

    private void Checkout(CheckoutDto ask, IReadOnlyCollection<DayPart>? parts) => Run(() => _store.CheckoutAsync(ask, parts), null);

    private static View Question(string title, string body, View answers) =>
        UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(title), UI.Body(body)), answers), Theme.Sage, outline: false, padding: 22);

    /// <summary>A question with nothing to explain. The last answer is Skip, so it looks quieter.</summary>
    private static View SmallQuestion<T>(string question, IReadOnlyList<T> answers, Func<T, string> label, Action<T> pick) =>
        UI.Card(UI.Stack(12, UI.Title(question), UI.Wrap(answers.Select((a, i) => (View)(i < answers.Count - 1
            ? UI.Pill(label(a), false, () => pick(a))
            : UI.Plain(label(a), () => pick(a), Theme.Body))))), Theme.Sage, outline: false, padding: 22);

    private View WhatHelped(FollowUpDto ask)
    {
        View Answer(string text, HelpedRequest what) => UI.Pill(text, false, () => Run(() => _store.HelpedAsync(ask, what), "Noticed. Thanks."));
        return UI.Card(UI.Stack(12, UI.Title(HelpText.Question(ask.Choice)),
            UI.Wrap([.. (ask.Own ?? []).Select(own => Answer(own, new(Own: own))), .. Helping.AnswersFor(ask.Choice).Select(help => Answer(HelpText.Of(help), new(help))),
                UI.Plain("Skip", () => Run(() => _store.HelpedAsync(ask, null), null), Theme.Body)]),
            UI.Text(HelpText.Optional, 14)), Theme.Sage, outline: false, padding: 22);
    }

    private static View Notice(string text)
    {
        var g = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        g.Add(UI.Icon(Icons.Check, Theme.Link, 18, 2.2), 0);
        g.Add(UI.Text(text, 16, Weight.SemiBold).Also(l => l.VerticalOptions = LayoutOptions.Center), 1);
        return UI.Card(g, Theme.Soft, outline: false, radius: 22, padding: new Thickness(20, 16));
    }

    private void Run(Func<Task> action, string? reply) => RunThen(action, () => reply);

    private async void RunThen(Func<Task> action, Func<string?> reply)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await action();
            _notice = reply();
        }
        catch (Exception) { _notice = Replies.Failed; }
        finally
        {
            _busy = false;
            Render();
        }
        if (_notice is not null) SemanticScreenReader.Announce(_notice);
    }
}
