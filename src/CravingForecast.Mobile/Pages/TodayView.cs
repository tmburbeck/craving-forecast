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
    private string? _notice;
    private double? _look; // the hour someone moved to; null follows the clock
    private Action? _drawSky;
    private ForecastDto? _drawn;
    private VerticalStackLayout? _soil;
    private bool _noticingFullness; // the hunger and fullness words are open, though Salus didn't ask
    private string? _fullnessReply;

    // Kept on this phone only, so the server never learns who said "Not today" or "No thanks".
    private const string TipSkippedKey = "tipSkippedOn", GlpDismissedKey = "glpOfferDismissed";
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
        if (_notice is not null) soil.Add(Notice(_notice));
        var asks = _store.Asks;
        if (asks?.Checkout is null) _came.Clear();

        // One of these small questions at a time.
        if (asks?.FollowUp is { } ask)
            soil.Add(SmallQuestion(LoopText.Question(ask.Choice), [.. FollowUps.AnswersFor(ask.Choice), FollowUpAnswer.Passed],
                LoopText.Answer, a => Run(() => _store.FollowUpAsync(ask, a), LoopText.Thanks(a))));
        else if (_store.WentWell is { } well) soil.Add(WhatHelped(well));
        else if (_store.CheckoutBody) soil.Add(Fullness(MealMoment.EndOfDay));
        else if (asks?.Checkout is { } checkout) soil.Add(CheckoutAsk(checkout));
        else if (asks?.Glp is { } due && (due.AskComfort || due.AskChange || _store.ComfortGiven is not null))
            soil.Add(new GlpAskView(_store, due, reply => { _notice = reply; Render(); }));

        soil.Add(NextWindow(f));
        if (asks?.Vesta is { } vesta) soil.Add(VestaArt.Card(vesta, VestaPage.Talked(vesta.Time), () => VestaPage.Open(this, vesta.Time)));
        if (Preferences.Get(TipSkippedKey, "") != Today) soil.Add(TipCard());
        if (asks?.Glp is { } mode) soil.Add(Medicine(mode));
        if (_store.NeedsSleepTap && DateTime.Now.Hour >= SleepText.AskFromOn(f)) soil.Add(SleepPrompt());
        if (asks is not null && !_store.CheckoutBody) soil.Add(FullnessOffer());
        if (asks is { Glp: null } && !Preferences.Get(GlpDismissedKey, false)) soil.Add(GlpOffer());
        if (PhoneOffer() is { } offer) soil.Add(offer);

        var support = UI.WebLink("Eating feels harder lately? Find support", "support", 15, Theme.OnLeaf);
        support.HorizontalOptions = LayoutOptions.Start;
        soil.Add(UI.Stack(0, support, UI.Text("General patterns, not medical advice.", 14, Weight.Regular, Theme.OnDark).Also(l => l.Margin = new Thickness(8, 0))));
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

        var land = new LandscapeView(f, 0) { HeightRequest = -1 };
        var curve = new DayCurve(f);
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

        var hours = new AbsoluteLayout { HeightRequest = 20, Margin = new Thickness(24, 0, 24, 8), VerticalOptions = LayoutOptions.End, InputTransparent = true };
        foreach (var (text, along) in new[] { ("Morning", 0), ("Midday", curve.Along(12)), ("Evening", curve.Along(18)), ("Night", 1) })
        {
            var label = UI.Text(text, 14, Weight.SemiBold, Theme.OnDark);
            AutomationProperties.SetIsInAccessibleTree(label, false);
            AbsoluteLayout.SetLayoutFlags(label, AbsoluteLayoutFlags.PositionProportional);
            AbsoluteLayout.SetLayoutBounds(label, new Rect(along, 0, AbsoluteLayout.AutoSize, AbsoluteLayout.AutoSize));
            hours.Children.Add(label);
        }
        var sky = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(new GridLength(DayLandscape.Height - 72)) } };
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
            MinimumTrackColor = Theme.SoilLine, MaximumTrackColor = Theme.SoilLine, ThumbColor = Theme.Sunlit,
            Margin = new Thickness(20, 0, 20, 8)
        };
        slider.ValueChanged += (_, e) => { if (!moving) Look(Math.Round(e.NewValue * 4) / 4); };

        var page = UI.Stack(0, sky, slider, soil);
        _drawSky = () =>
        {
            var clock = DateTime.Now;
            var hour = _look ?? clock.Hour + clock.Minute / 60.0;
            var outlook = OutlookBuilder.For(f, clock, _store.SendsNextNudge);
            (headline.Text, detail.Text) = _look is { } look ? OutlookBuilder.At(f, (int)look) : (outlook.Headline, outlook.Detail);
            SetLight(Theme.LightAt(hour));
            day.TextColor = sleptWord.TextColor = headline.TextColor = detail.TextColor = Light!.SkyInk;
            page.BackgroundColor = Light.Soil;
            now.IsVisible = _look is not null;
            sleptDot.Stroke = new SolidColorBrush(Light.SkyInk);
            slept.IsVisible = _look is null;
            if (_look is not null && why is not null) why.IsVisible = false;
            land.Look(hour);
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

    private void SetLight(Light? light)
    {
        if (Equals(Light, light)) return;
        Light = light;
        LightChanged?.Invoke();
    }

    private View NextWindow(ForecastDto f)
    {
        var next = OutlookBuilder.CardFor(f, DateTime.Now);
        var card = UI.Stack(8, UI.Title(next.Title), UI.Body(next.When));
        if (next.Ideas.Count > 0)
        {
            card.Children.Add(UI.Body("A few ideas, if you'd like one:"));
            card.Children.Add(UI.List(next.Ideas));
            card.Children.Add(Left(GoToText.AddYours, () => GoTosPage.Open(this), Theme.Link));
        }
        card.Children.Add(UI.Text(Notes.Hunger, 16, Weight.SemiBold));
        if (next.Later is { } later) card.Children.Add(UI.Text(later, 14, Weight.Regular, Theme.Muted));
        if (f.PersonalShare < 0.1) card.Children.Add(UI.Text("Today's hills come from your quiz. They take your shape as you check in.", 14, Weight.Regular, Theme.Muted));
        return UI.Card(card, outline: false, padding: 22);
    }

    private View SleepPrompt() => Question("How did you sleep?", "One tap helps today's forecast.",
        UI.Wrap(SleepText.Answers.Select(a => (View)UI.Pill(SleepText.Of(a), false, () => Run(() => _store.SetSleepAsync(a), Replies.Sleep(a))))));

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
        card.Shadow = new Shadow { Brush = new SolidColorBrush(Theme.SoilShade), Opacity = .32f, Radius = 34, Offset = new Point(0, 14) };
        return card;
    }

    /// <summary>One tip a day, the same all day.</summary>
    private View TipCard()
    {
        var tip = DailyTips.For(DateOnly.FromDateTime(DateTime.Now));
        var words = UI.Heading(tip.Text, 22);
        SemanticProperties.SetHeadingLevel(words, SemanticHeadingLevel.None);
        return UI.Card(UI.Stack(8,
            UI.Caps("Something good to know"),
            words,
            UI.Body(tip.Try),
            UI.Text($"{tip.EvidenceText}. Checked {DailyTips.Checked}.", 14, Weight.Regular, Theme.Muted),
            UI.WebLink(tip.Source, tip.Url, 14, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; b.LineBreakMode = LineBreakMode.WordWrap; }),
            Left("Not today", () => { Preferences.Set(TipSkippedKey, Today); Render(); })), outline: false, padding: 22);
    }

    private static Button Left(string text, Action onTap, Color? color = null) =>
        UI.Plain(text, onTap, color ?? Theme.Muted).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; });

    private View Medicine(GlpDto mode)
    {
        var card = UI.Stack(6, UI.Title(GlpText.Heading(mode.Stage)), UI.Body($"One idea for today: {GlpText.TodaysIdea(mode.Stage, DateTime.Now)}."));
        if (mode.Relearning) card.Add(UI.Body(GlpText.Forecast(mode.Stage), 14));
        card.Add(Left("More, and when to call someone", () => GlpPage.Open(this), Theme.Link));
        return UI.Card(card, Theme.Soft, outline: false, padding: 22);
    }

    private View GlpOffer() => UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(GlpText.OfferTitle), UI.Body(GlpText.OfferBody)), UI.Wrap(
    [
        UI.Pill("See how", false, () => GlpPage.Open(this)),
        UI.Plain("No thanks", () => { Preferences.Set(GlpDismissedKey, true); Render(); }, Theme.Muted)
    ])), Theme.Soft, outline: false, padding: 22);

    /// <summary>What this phone could do for someone, one offer at a time. The phone's own question comes only after a tap here.</summary>
    private View? PhoneOffer()
    {
        View Offer(string title, string body, IEnumerable<View> answers) =>
            UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(title), UI.Body(body)), UI.Wrap(answers)), Theme.Soft, outline: false, padding: 22);

        if (PhoneChoices.Notifications is null)
            return Offer(PhoneText.NotifyTitle, PhoneText.NotifyBody,
            [
                UI.Pill(PhoneText.NotifyOn, false, () => Use(() => _store.UseNotificationsAsync(true), PhoneText.NotifyDone, PhoneText.NotifyBlocked)),
                UI.Plain("Not now", () => { PhoneChoices.Notifications = false; Render(); }, Theme.Muted)
            ]);

        var health = _store.HealthAvailable && PhoneChoices.Health is null;
        if (!health && PhoneChoices.Calendar is not null) return null;
        var answers = new List<View>();
        if (health) answers.Add(UI.Pill(PhoneText.HealthOn, false, () => Use(async () => { await _store.UseHealthAsync(true); return true; }, PhoneText.HealthDone, "")));
        if (PhoneChoices.Calendar is null) answers.Add(UI.Pill(PhoneText.CalendarOn, false, () => Use(() => _store.UseCalendarAsync(true), PhoneText.CalendarDone, PhoneText.CalendarBlocked)));
        answers.Add(UI.Plain("No thanks", () => { PhoneChoices.Health ??= false; PhoneChoices.Calendar ??= false; Render(); }, Theme.Muted));
        return Offer(PhoneText.SignalsTitle, health ? PhoneText.HealthOffer : PhoneText.CalendarOffer, answers);
    }

    private void Use(Func<Task<bool>> turnOn, string done, string blocked)
    {
        var allowed = false;
        RunThen(async () => allowed = await turnOn(), () => allowed ? done : blocked);
    }

    // ---------- Hunger and fullness, in words ----------

    private View FullnessOffer()
    {
        if (_noticingFullness) return Fullness(MealMoment.Anytime);
        return UI.Card(UI.Stack(12,
            UI.Stack(4, UI.Title("Hungry, full or in between?"), _fullnessReply is { } reply ? UI.Text(reply, 16, Weight.SemiBold) : UI.Body(FullnessText.Offer)),
            UI.Pill(_fullnessReply is null ? "Take a moment" : "Answer again", false, () => { _noticingFullness = true; _fullnessReply = null; Render(); })
                .Also(b => b.HorizontalOptions = LayoutOptions.Start)), Theme.Soft, outline: false, padding: 22);
    }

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
        return Question(FullnessText.Question, FullnessText.Lead(moment), UI.Stack(12, scale, UI.Wrap(
        [
            UI.Pill(FullnessText.Of(BodyFeeling.NotSure), false, () => Feel(moment, BodyFeeling.NotSure)),
            moment == MealMoment.Anytime
                ? UI.Plain("Close", () => { _noticingFullness = false; Render(); }, Theme.Body)
                : UI.Plain(FullnessText.Of(BodyFeeling.Passed), () => Feel(moment, BodyFeeling.Passed), Theme.Body)
        ])));
    }

    private async void Feel(MealMoment moment, BodyFeeling feeling)
    {
        if (_busy) return;
        _busy = true;
        string? reply;
        try
        {
            reply = await _store.FullnessAsync(moment, feeling);
            _noticingFullness = false;
        }
        catch (Exception) { reply = Replies.Failed; }
        finally { _busy = false; }
        // An answer nobody asked for is given further down the page, so its reply stays there too.
        if (moment == MealMoment.Anytime) _fullnessReply = reply;
        else _notice = reply;
        if (reply == Replies.Failed) _noticingFullness = false;
        Render();
        if (reply is not null) SemanticScreenReader.Announce(reply);
    }

#if DEBUG
    /// <summary>For the simulator's pictures.</summary>
    public void ShowLower(bool end = false) => Loaded += async (_, _) => { await Task.Delay(1500); await _scroll.ScrollToAsync(0, end ? _scroll.ContentSize.Height : 640, false); };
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
