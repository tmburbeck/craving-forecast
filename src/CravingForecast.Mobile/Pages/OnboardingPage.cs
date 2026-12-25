using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>Layer 1: the one-minute quiz that gives Salus a starting pattern.</summary>
public sealed class OnboardingPage : ContentPage
{
    private readonly ApiClient _api;
    private readonly ForecastStore _store;
    private readonly Dictionary<string, object> _answers = [];
    private readonly HashSet<Trigger> _triggers = [];
    private int _step;
    private bool _busy, _others;

    private static IReadOnlyList<QuizQuestion> Quiz => OnboardingQuiz.Questions;

    public OnboardingPage(ApiClient api, ForecastStore store)
    {
        _api = api;
        _store = store;
        Render();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_step == 0) return base.OnBackButtonPressed();
        _step--;
        Render();
        return true;
    }

    private void Render()
    {
        var q = Quiz[_step];
        bool answered = q.Multi ? _triggers.Count > 0 : _answers.ContainsKey(q.Key);
        bool last = _step == Quiz.Count - 1;

        // Back button + one segment per question
        var segments = new Grid { ColumnSpacing = 4, VerticalOptions = LayoutOptions.Center };
        for (var i = 0; i < Quiz.Count; i++)
        {
            segments.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            segments.Add(new BoxView { HeightRequest = 6, CornerRadius = 3, Color = i < _step ? Theme.Leaf : i == _step ? Theme.Watch : Theme.Chip }, i);
        }
        var bar = new Grid { ColumnSpacing = 12 };
        bar.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(48)));
        bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (_step > 0) bar.Add(UI.IconButton(Icons.Back, "Back", () => { _step--; Render(); }), 0);
        bar.Add(segments, 1);
        SemanticProperties.SetDescription(segments, $"Question {_step + 1} of {Quiz.Count}");

        var body = UI.Stack(18);
        if (_step == 0)
            body.Children.Add(UI.Body("Nine quick taps give Salus a starting pattern, so your forecast works from today."));
        body.Children.Add(UI.Heading(q.Text));
        if (q.Multi) body.Children.Add(UI.Text("Pick all that apply", 14, Weight.SemiBold, Theme.Muted));
        body.Children.Add(Options(q, _answers, _triggers, _others, () => { _others = !_others; Render(); }, v => Pick(q, v)));

        var action = UI.Primary(last ? (_busy ? "Building your forecast…" : "See my forecast") : "Next", Next, answered && !_busy);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.Add(UI.Stack(14, bar, UI.Text($"Question {_step + 1} of {Quiz.Count} · about a minute", 14, Weight.SemiBold, Theme.Muted))
            .WithPadding(new Thickness(20, 16, 20, 0)), 0, 0);
        grid.Add(new ScrollView { Content = body.WithPadding(new Thickness(20, 18, 20, 20)) }, 0, 1);
        grid.Add(new ContentView { Content = action, Padding = new Thickness(20, 12, 20, 24) }, 0, 2);
        Content = grid;
    }

    /// <summary>The answers to one question. The less common hours sit behind "Another time". Changing an answer later uses these too.</summary>
    internal static View Options(QuizQuestion q, IReadOnlyDictionary<string, object> answers, IReadOnlySet<Trigger> triggers, bool open, Action toggle, Action<object> pick, Color? plain = null)
    {
        bool Selected(object v) => q.Multi ? triggers.Contains((Trigger)v) : answers.TryGetValue(q.Key, out var current) && current.Equals(v);
        var options = UI.Stack(10);
        foreach (var o in q.Options) options.Add(Option(o.Label, Selected(o.Value), () => pick(o.Value), plain));
        if (q.Others is null) return options;

        var others = OnboardingQuiz.OthersFor(q, answers);
        open |= others.Any(o => Selected(o.Value));
        options.Add(Option(OnboardingQuiz.Another, null, toggle, plain));
        if (open) options.Add(UI.Wrap(others.Select(o => (View)UI.Pill(o.Label, Selected(o.Value), () => pick(o.Value)))));
        return options;
    }

    /// <summary>A full-width answer card with a selection dot, or without one when it only opens more answers (null).</summary>
    private static View Option(string label, bool? picked, Action onTap, Color? plain)
    {
        var selected = picked == true;
        var dot = new Ellipse
        {
            WidthRequest = 22, HeightRequest = 22,
            Stroke = new SolidColorBrush(selected ? Theme.OnDark : Theme.Outline), StrokeThickness = 2,
            Fill = new SolidColorBrush(selected ? Theme.OnDark : Theme.Card),
            VerticalOptions = LayoutOptions.Center,
            IsVisible = picked is not null
        };
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        row.Add(UI.Text(label, 17, Weight.SemiBold, selected ? Theme.OnDark : Theme.Ink).Also(l => l.VerticalOptions = LayoutOptions.Center), 0);
        row.Add(dot, 1);

        var card = new Border
        {
            Content = row,
            MinimumHeightRequest = 58,
            Padding = new Thickness(22, 12),
            BackgroundColor = selected ? Theme.NightLeaf : plain ?? Theme.Card,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 29 }
        };
        card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        SemanticProperties.SetDescription(card, selected ? $"{label}, selected" : label);
        return card;
    }

    private void Pick(QuizQuestion q, object v)
    {
        if (_busy) return;
        if (q.Multi)
        {
            var t = (Trigger)v;
            if (!_triggers.Remove(t)) _triggers.Add(t);
        }
        else
        {
            _answers[q.Key] = v;
            _others = false;
            if (q.Key == "wake" && _answers.TryGetValue("bed", out var bed) && bed.Equals(v)) _answers.Remove("bed"); // the same hour can't be both
            if (_step < Quiz.Count - 1) _step++;
        }
        Render();
    }

    private async void Next()
    {
        if (_step < Quiz.Count - 1) { _step++; Render(); return; }

        _busy = true; Render();
        try
        {
            var req = OnboardingQuiz.BuildRequest(_answers, _triggers, TimeZoneInfo.Local.Id);
            var res = await _api.CreateProfileAsync(req);
            _store.Seed(res.Forecast);
            App.Instance.Show<HomePage>();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("Couldn't save your answers", "Check your connection and try again.", "OK");
            _busy = false; Render();
        }
    }
}
