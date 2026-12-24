using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>Someone's own foods and activities. Each change is saved as it's made.</summary>
public sealed class GoTosPage : ContentPage
{
    private readonly ApiClient _api;
    private readonly ForecastStore _store;
    private readonly ContentView _state = new();
    private readonly GoToListView _foods, _activities;
    private bool _loaded, _busy;

    public GoTosPage(ApiClient api, ForecastStore store)
    {
        _api = api;
        _store = store;
        _foods = new GoToListView(GoToText.Foods, GoToText.FoodsExample, items => Save(items, _activities!.Items)) { IsVisible = false };
        _activities = new GoToListView(GoToText.Activities, GoToText.ActivitiesExample, items => Save(_foods.Items, items)) { IsVisible = false };
        var page = UI.Stack(20,
            UI.IconButton(Icons.Close, "Close", Close).Also(b => b.HorizontalOptions = LayoutOptions.Start),
            UI.Stack(8, UI.Heading(GoToText.Title), UI.Body(GoToText.Lead)),
            _state, _foods, _activities, UI.Body(GoToText.Privacy, 14), UI.Text(Notes.Hunger, 16, Weight.SemiBold));
        page.Padding = new Thickness(20, 16, 20, 32);
        page.MaximumWidthRequest = 600;
        Content = new ScrollView { Content = page };
        Loaded += (_, _) => { if (!_loaded) Load(); };
    }

    public static async void Open(VisualElement from) => await from.Navigation.PushModalAsync(App.Instance.Create<GoTosPage>());

#if DEBUG
    /// <summary>For the simulator's pictures.</summary>
    public void ShowExample() => Show(["Toast with peanut butter", "Leftover curry"], ["Call my sister"]);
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

    private void Show(IReadOnlyList<string> foods, IReadOnlyList<string> activities)
    {
        _loaded = true;
        _state.Content = null;
        (_foods.Items, _activities.Items) = (foods, activities);
        _foods.IsVisible = _activities.IsVisible = true;
    }

    private async void Load()
    {
        _state.Content = UI.Body("Getting your list…");
        try
        {
            var me = (await _api.GetAboutMeAsync())!;
            Show(me.Foods, me.Activities);
        }
        catch (Exception) { _state.Content = UI.Stack(12, Problem(), UI.Primary("Try again", Load)); }
    }

    private static Label Problem() => UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText);

    private async Task<bool> Save(IReadOnlyList<string> foods, IReadOnlyList<string> activities)
    {
        if (_busy) return false;
        _busy = true;
        _state.Content = null;
        try
        {
            await _store.SaveGoTosAsync(foods, activities);
            return true;
        }
        catch (Exception)
        {
            _state.Content = Problem();
            SemanticScreenReader.Announce(Replies.Failed);
            return false;
        }
        finally { _busy = false; }
    }
}

/// <summary>One list, with a field for adding to it. The field stays in place when the list changes, so the keyboard does too.</summary>
internal sealed class GoToListView : ContentView
{
    private readonly Func<IReadOnlyList<string>, Task<bool>> _save;
    private readonly ContentView _items = new() { IsVisible = false };
    private readonly Label _full = UI.Text(GoToText.Full, 14, Weight.Regular, Theme.Muted);
    private readonly Entry _field;
    private readonly Grid _add;

    /// <param name="save">Saves the whole list, and says whether it went through.</param>
    public GoToListView(string title, string example, Func<IReadOnlyList<string>, Task<bool>> save)
    {
        _save = save;
        _field = UI.Field(example, Keyboard.Text);
        _field.MaxLength = GoTos.Longest;
        _field.IsSpellCheckEnabled = _field.IsTextPredictionEnabled = true;
        _field.ReturnType = ReturnType.Done;
        _field.Completed += (_, _) => Add();
        SemanticProperties.SetDescription(_field, title);
        _add = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        _add.Add(UI.Box(_field), 0);
        _add.Add(UI.Pill("Add", false, Add).Also(b => { b.Margin = 0; b.VerticalOptions = LayoutOptions.Center; }), 1);
        Content = UI.Card(UI.Stack(12, UI.Title(title), _items, _full, _add), outline: false, padding: 22);
        Items = [];
    }

    public IReadOnlyList<string> Items
    {
        get;
        set
        {
            field = value;
            _items.IsVisible = value.Count > 0;
            _items.Content = UI.Wrap(value.Select(item => (View)UI.Pill($"{item}  ×", false, () => Change([.. Items.Where(i => i != item)]))
                .Also(b => { b.LineBreakMode = LineBreakMode.WordWrap; SemanticProperties.SetDescription(b, $"Remove {item}"); })));
            _full.IsVisible = value.Count >= GoTos.Most;
            _add.IsVisible = !_full.IsVisible;
        }
    } = [];

    private async void Add()
    {
        var items = GoTos.Tidy(Items.Append(_field.Text));
        if (items.Count == Items.Count || await Try(items)) _field.Text = ""; // the same one twice is there already
    }

    private async void Change(IReadOnlyList<string> items) => await Try(items);

    private async Task<bool> Try(IReadOnlyList<string> items)
    {
        if (!await _save(items)) return false;
        Items = items;
        return true;
    }
}
