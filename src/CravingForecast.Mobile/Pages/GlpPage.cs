using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>The optional GLP-1 mode: turning it on, what it offers while it's on, and when to call someone either way.</summary>
public sealed class GlpPage : ContentPage
{
    private readonly ForecastStore _store;
    private readonly NudgeScheduler _nudges;
    private readonly ScrollView _scroll = new();
    private readonly View _care = Care();
    private readonly ContentView _above = new(), _below = new(); // drawn again on a change, so "When to call someone" holds still
    private GlpStage? _picked;
    private bool _busy, _confirming, _error, _noReminders;

    public GlpPage(ForecastStore store, NudgeScheduler nudges)
    {
        _store = store;
        _nudges = nudges;
        var page = UI.Stack(20, UI.IconButton(Icons.Close, "Close", Close).Also(b => b.HorizontalOptions = LayoutOptions.Start), _above, _care, _below);
        page.Padding = new Thickness(20, 16, 20, 32);
        page.MaximumWidthRequest = 600;
        _scroll.Content = page;
        Content = _scroll;
        Render();
        Loaded += async (_, _) =>
        {
            if (!ToCare) return;
            await Task.Delay(400); // the cards above need their height first
            await _scroll.ScrollToAsync(_care, ScrollToPosition.Start, false);
        };
    }

    /// <summary>Opens at "When to call someone".</summary>
    public bool ToCare { get; set; }

    public static async void Open(VisualElement from, bool toCare = false) =>
        await from.Navigation.PushModalAsync(App.Instance.Create<GlpPage>().Also(page => page.ToCare = toCare));

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _store.Changed += OnChanged;
        SystemBars.UseDarkText(true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _store.Changed -= OnChanged;
        _store.ForgetComfort();
    }

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(Render);

    private async void Close()
    {
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
    }

    private void Render()
    {
        var mode = _store.Asks?.Glp;
        _above.Content = mode is null ? Start() : On(mode);
        _below.IsVisible = mode is not null;
        _below.Content = mode is null ? null : Change(mode);
    }

    private View? Problem() => _error ? UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText) : null;

    // ---------- Before it's on ----------

    private View Start()
    {
        var where = UI.Stack(12,
            UI.Title("Where are you with it?"),
            Stages(_picked, stage => { _picked = stage; Render(); }),
            UI.Body(GlpText.Keeps),
            UI.WebLink("Privacy policy", "privacy", 15, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; }),
            UI.Primary("Turn on GLP-1 mode", () => Run(() => _store.SetGlpAsync(_picked)), _picked is not null));
        if (Problem() is { } problem) where.Add(problem);
        return UI.Stack(20,
            UI.Stack(8, UI.Heading(GlpText.StartTitle), UI.Body(GlpText.StartLead)),
            UI.Card(UI.Stack(8, UI.Title("What changes"), UI.List(GlpText.WhatChanges)), outline: false, padding: 22),
            UI.Card(where, Theme.Soft, outline: false, padding: 22));
    }

    private static View Stages(GlpStage? current, Action<GlpStage> pick) =>
        UI.Wrap(Enum.GetValues<GlpStage>().Select(stage => (View)UI.Pill(GlpText.Label(stage), stage == current, () => pick(stage))));

    // ---------- While it's on ----------

    private View On(GlpDto mode)
    {
        var all = UI.Stack(20, UI.Stack(8, UI.Caps($"GLP-1 mode · {GlpText.Label(mode.Stage)}"), UI.Heading(GlpText.Heading(mode.Stage)), UI.Body(GlpText.Lead(mode.Stage))));
        if (mode.Stage != GlpStage.Stopped) all.Add(new GlpAskView(_store, mode, _ => { }, always: true, toCare: () => _ = _scroll.ScrollToAsync(_care, ScrollToPosition.Start, true)));

        var ideas = UI.Stack(8, UI.Title("A few ideas"), UI.List(GlpText.Ideas(mode.Stage)));
        if (mode.Relearning) ideas.Add(UI.Body(GlpText.Forecast(mode.Stage), 14));
        ideas.Add(UI.Body("If you're skipping meals on purpose, or eating feels frightening, support is here.", 14));
        ideas.Add(UI.WebLink("Find support", "support", 14, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; }));
        all.Add(UI.Card(ideas, outline: false, padding: 22));

        var hours = _store.Forecast is { } f ? MealReminders.Choices(f) : mode.MealHours;
        var meals = UI.Stack(12, UI.Stack(4, UI.Title("Meal reminders"), UI.Body(GlpText.Meals)), UI.Wrap(hours.Select(hour =>
        {
            var on = mode.MealHours.Contains(hour);
            var pill = UI.Pill(TimeText.Hour(hour), on, () => Run(async () =>
            {
                _noReminders = !on && !await _nudges.AskAsync(); // before saving, which schedules them
                await _store.SetMealsAsync(on ? mode.MealHours.Where(h => h != hour) : mode.MealHours.Append(hour));
            }));
            pill.IsEnabled = on || mode.MealHours.Count < GlpMode.MostMeals;
            if (!pill.IsEnabled) pill.Opacity = .5;
            return (View)pill;
        })));
        if (_noReminders) meals.Add(UI.Text("Your times are saved, but notifications are off for Salus on this phone. You can turn them on in the phone's settings.", 15, Weight.SemiBold));
        if (Problem() is { } problem) meals.Add(problem);
        all.Add(UI.Card(meals, outline: false, padding: 22));
        return all;
    }

    private View Change(GlpDto mode)
    {
        var card = UI.Stack(12, UI.Title("Has something changed?"), UI.Body("Pick where you are now. There's no need to say why."),
            Stages(mode.Stage, stage => Run(() => _store.SetGlpAsync(stage))));
        if (_confirming)
        {
            card.Add(UI.Text(GlpText.TurnOff, 16, Weight.SemiBold));
            card.Add(UI.Wrap(
            [
                UI.Pill("Turn off and erase", false, () => Run(async () =>
                {
                    await _store.SetGlpAsync(null);
                    _confirming = false;
                    _picked = null;
                })),
                UI.Pill("Keep it on", false, () => { _confirming = false; Render(); })
            ]));
        }
        else card.Add(UI.Plain("Turn GLP-1 mode off", () => { _confirming = true; Render(); }, Theme.Muted).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; }));
        if (Problem() is { } problem) card.Add(problem);
        return UI.Card(card, Theme.Soft, outline: false, padding: 22);
    }

    private async void Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        _error = false;
        try { await action(); }
        catch (Exception)
        {
            _error = true;
            SemanticScreenReader.Announce(Replies.Failed);
        }
        finally { _busy = false; }
        Render();
    }

    // ---------- When to call someone ----------

    /// <summary>Shown whether or not the mode is on: nobody should have to turn something on to read this.</summary>
    private static View Care()
    {
        var card = UI.Stack(14, UI.Title(GlpCareText.Title));
        foreach (var (heading, signs, then) in GlpCareText.Parts)
            card.Add(UI.Stack(6, UI.Text(heading, 16, Weight.SemiBold), UI.List(signs), UI.Body(then, 14)));
        card.Add(UI.Stack(6, UI.Text(GlpCareText.DiabetesTitle, 16, Weight.SemiBold), UI.Body(GlpCareText.Diabetes)));
        card.Add(UI.Body(GlpCareText.NotEverything, 14));

        var sources = UI.Stack(4);
        sources.IsVisible = false;
        foreach (var (name, url, purpose) in GlpCareText.Sources)
            sources.Add(UI.Stack(0, UI.WebLink(name, url, 14, Theme.Link).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; b.LineBreakMode = LineBreakMode.WordWrap; }),
                UI.Body(char.ToUpperInvariant(purpose[0]) + purpose[1..], 14)));
        card.Add(UI.Plain("Where this comes from", () => sources.IsVisible = !sources.IsVisible, Theme.Body).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Padding = 0; b.FontSize = 14; }));
        card.Add(sources);
        return UI.Card(card, outline: false, padding: 22);
    }
}

/// <summary>One question at a time for someone in the GLP-1 mode: how eating feels, then (about monthly) whether anything has changed.</summary>
internal sealed class GlpAskView : ContentView
{
    private readonly ForecastStore _store;
    private readonly GlpDto _glp;
    private readonly Action<string?> _onReply;
    private readonly Action _toCare;
    private readonly bool _always;
    private bool _busy, _error;

    /// <param name="always">On the mode's own page the comfort question is always there, so there's nothing to skip.</param>
    public GlpAskView(ForecastStore store, GlpDto glp, Action<string?> onReply, bool always = false, Action? toCare = null)
    {
        _store = store;
        _glp = glp;
        _onReply = onReply;
        _always = always;
        _toCare = toCare ?? (() => GlpPage.Open(this, toCare: true));
        Render();
    }

    private void Render()
    {
        var card = UI.Stack(12);
        if (_store.ComfortGiven is { } given)
        {
            card.Add(UI.Stack(8, UI.Title(GlpText.Answer(given)), UI.Body(GlpText.Reply(given)!)));
            if (given != Comfort.Fine)
            {
                if (_glp.WorthACall) card.Add(UI.Text(GlpText.WorthACall, 16, Weight.SemiBold));
                card.Add(UI.Pill(GlpCareText.Title, false, _toCare).Also(b => b.HorizontalOptions = LayoutOptions.Start));
            }
        }
        else if (_glp.AskComfort || _always)
        {
            var answers = new[] { Comfort.Fine, Comfort.Nauseous, Comfort.TooFull, Comfort.HardToEat }
                .Select(a => (View)UI.Pill(GlpText.Answer(a), false, () => Run(() => _store.ComfortAsync(a), null))).ToList();
            if (!_always) answers.Add(UI.Plain(GlpText.Answer(Comfort.Passed), () => Run(() => _store.ComfortAsync(Comfort.Passed), null), Theme.Body));
            card.Add(UI.Title(GlpText.Question));
            card.Add(UI.Wrap(answers));
        }
        else
        {
            card.Add(UI.Title(GlpText.Change));
            card.Add(UI.Wrap(
            [
                UI.Pill("No, the same", false, () => Run(_store.GlpSameAsync, "Noticed. Thanks.")),
                UI.Pill("Yes, update it", false, () => GlpPage.Open(this))
            ]));
        }
        if (_error) card.Add(UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText));
        Content = UI.Card(card, Theme.Sage, outline: false, padding: 22);
    }

    private async void Run(Func<Task> action, string? reply)
    {
        if (_busy) return;
        _busy = true;
        _error = false;
        try
        {
            await action();
            if (reply is not null) _onReply(reply);
            if ((_store.ComfortGiven is { } given ? GlpText.Reply(given) : reply) is { } words) SemanticScreenReader.Announce(words);
        }
        catch (Exception)
        {
            _error = true;
            Render();
        }
        finally { _busy = false; }
    }
}
