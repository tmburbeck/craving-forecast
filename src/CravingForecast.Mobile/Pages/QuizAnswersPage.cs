using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>Changing a quiz answer later: a list of what was said, each opening its question.</summary>
public sealed class QuizAnswersPage : ContentPage
{
    private readonly ApiClient _api;
    private readonly ForecastStore _store;
    private readonly ContentView _body = new();
    private OnboardingRequest? _saved;
    private Dictionary<string, object> _answers = [];
    private HashSet<Trigger> _triggers = [];
    private string? _open, _error;
    private bool _busy, _others;

    public QuizAnswersPage(ApiClient api, ForecastStore store)
    {
        _api = api;
        _store = store;
        var page = UI.Stack(20,
            UI.IconButton(Icons.Close, "Close", Close).Also(b => b.HorizontalOptions = LayoutOptions.Start),
            UI.Stack(8, UI.Heading(AnswersText.Title), UI.Body(AnswersText.Lead)), _body);
        page.Padding = new Thickness(20, 16, 20, 32);
        page.MaximumWidthRequest = 600;
        Content = new ScrollView { Content = page };
        Loaded += (_, _) => { if (_saved is null) Load(); };
        Render();
    }

    public static async void Open(VisualElement from) => await from.Navigation.PushModalAsync(App.Instance.Create<QuizAnswersPage>());

#if DEBUG
    /// <summary>For the simulator's pictures.</summary>
    public void ShowExample()
    {
        Show(new(16, 8, WorkSchedule.Night, MealTime.Dinner, GrazeDriver.Fatigue, SkippedMeal.None, [Trigger.Slump, Trigger.Late], CravingType.Both, NudgeStyle.Mix, "America/Chicago"));
        _open = "wake";
        Render();
    }
#endif

    protected override void OnAppearing()
    {
        base.OnAppearing();
        SystemBars.UseDarkText(true);
    }

    private async void Close()
    {
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
    }

    private void Show(OnboardingRequest saved)
    {
        _saved = saved;
        (_answers, _triggers) = OnboardingQuiz.Read(saved);
    }

    private async void Load()
    {
        _error = null;
        Render();
        try { Show((await _api.GetAboutMeAsync())!.Answers); }
        catch (Exception) { _error = "Couldn't get your answers. Check your connection and try again."; }
        Render();
    }

    private void Render()
    {
        if (_saved is not { } saved)
        {
            _body.Content = _error is null ? UI.Body("Getting your answers…")
                : UI.Stack(12, UI.Text(_error, 15, Weight.SemiBold, Theme.DangerText), UI.Primary("Try again", Load));
            return;
        }

        var rows = UI.Stack(0);
        foreach (var q in OnboardingQuiz.Questions)
        {
            if (rows.Count > 0) rows.Add(new BoxView { HeightRequest = 1, Color = Theme.Border });
            rows.Add(Row(q));
        }

        var (answers, triggers) = OnboardingQuiz.Read(saved);
        var changed = !_triggers.SetEquals(triggers) || answers.Any(a => !a.Value.Equals(_answers[a.Key]));
        var sameHour = _answers["wake"].Equals(_answers["bed"]);
        var all = UI.Stack(16, UI.Card(rows, outline: false, padding: new Thickness(22, 4)));
        if (sameHour) all.Add(UI.Text(AnswersText.SameHour, 15, Weight.SemiBold, Theme.DangerText));
        if (_error is not null) all.Add(UI.Text(_error, 15, Weight.SemiBold, Theme.DangerText));
        all.Add(UI.Primary(_busy ? "Saving…" : AnswersText.Save, Save, changed && !sameHour && _triggers.Count > 0 && !_busy));
        all.Add(UI.Text($"Times are in {AnswersText.Place(saved.TimeZoneId ?? "")}. When you travel, Salus follows your phone.", 14, Weight.Regular, Theme.Muted)
            .Also(l => l.HorizontalTextAlignment = TextAlignment.Center));
        _body.Content = all;
    }

    private View Row(QuizQuestion q)
    {
        var open = _open == q.Key;
        var said = OnboardingQuiz.Say(q, _answers, _triggers);
        if (said.Length == 0) said = AnswersText.PickOne;
        var name = AnswersText.Short(q.Key);
        var words = UI.Stack(2, UI.Text(name, 14, Weight.Regular, Theme.Muted), UI.Text(said, 17, Weight.SemiBold));
        var arrow = UI.Icon(Icons.Back, Theme.Muted, 14, 2.2);
        arrow.Rotation = open ? 90 : -90;
        var head = new Grid
        {
            ColumnSpacing = 12, MinimumHeightRequest = 68, Padding = new Thickness(0, 12), BackgroundColor = Colors.Transparent,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        head.Add(words.Also(w => w.VerticalOptions = LayoutOptions.Center), 0);
        head.Add(arrow, 1);
        head.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { _open = open ? null : q.Key; _others = false; Render(); }) });
        SemanticProperties.SetDescription(head, $"{name}: {said}. {(open ? "Close" : "Change it")}");
        return !open ? head : UI.Stack(12, head, UI.Text(q.Text, 16, Weight.SemiBold),
            OnboardingPage.Options(q, _answers, _triggers, _others, () => { _others = !_others; Render(); }, v => Pick(q, v), Theme.Soft)
                .Also(o => o.Margin = new Thickness(0, 0, 0, 18)));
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
            _open = null;
        }
        Render();
    }

    private async void Save()
    {
        if (_busy) return;
        _busy = true;
        _error = null;
        Render();
        try
        {
            await _store.SaveAnswersAsync(OnboardingQuiz.BuildRequest(_answers, _triggers, _saved!.TimeZoneId!));
            SemanticScreenReader.Announce(AnswersText.Saved);
            Close();
            return;
        }
        catch (Exception) { _error = "Couldn't save your answers. Check your connection and try again."; }
        _busy = false;
        Render();
    }
}

/// <summary>The ways in to what someone can change about themselves, in Insights.</summary>
internal sealed class YoursView : ContentView
{
    public View Looks { get; }

    public YoursView(ForecastStore store)
    {
        View Way(string title, string offer, string go, Action open) => UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(title), UI.Body(offer)),
            UI.Pill(go, false, open).Also(b => b.HorizontalOptions = LayoutOptions.Start)), outline: false, padding: 20);
        Content = UI.Stack(10, UI.Caps("Make it yours"),
            Way(AnswersText.Title, AnswersText.Offer, "Change my answers", () => QuizAnswersPage.Open(this)),
            Way(GoToText.Title, GoToText.Offer, "See my go-tos", () => GoTosPage.Open(this)),
            Looks = new LookView(store));
    }
}
