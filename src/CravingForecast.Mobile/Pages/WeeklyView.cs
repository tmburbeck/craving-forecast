using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>The way in to the weekly story. It's an extra, so it stays hidden until there's a week to show, and when it can't be fetched.</summary>
internal sealed class WeeklyView : ContentView
{
    private readonly ForecastStore _store;
    private ForecastDto? _forecast;
    private bool _kept, _opening;

    public WeeklyView(ForecastStore store)
    {
        _store = store;
        IsVisible = false;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Refresh);
        Refresh();
    }

    // A new day can bring a new week, and erased answers can't stay in the words.
    private async void Refresh()
    {
        var (forecast, kept) = (_store.Forecast, _store.KeepsAnswers);
        if (ReferenceEquals(forecast, _forecast) && kept == _kept) return;
        (_forecast, _kept) = (forecast, kept);
        StoryDto? story = null;
        if (forecast is not null)
        {
            try { story = await _store.GetWeekAsync(); }
            catch (Exception) { /* nothing to show this time */ }
            if (!ReferenceEquals(forecast, _forecast) || kept != _kept) return; // a newer one is on its way
        }
        IsVisible = story is { Slides.Count: > 0 };
        Content = IsVisible ? Card(story!) : null;
    }

    private View Card(StoryDto story)
    {
        View picture = Theme.Look == SalusLook.Ocean
            ? new GraphicsView { Drawable = new StoryDrawing(below: 60), BackgroundColor = Colors.Transparent, InputTransparent = true }
            : new PaintedGarden(PaintedGarden.Of(StoryArt.For(new(StoryScene.Opening, "", []))), soft: true, plants: true) { Sheet = true, Lift = -60 };
        AutomationProperties.SetIsInAccessibleTree(picture, false);
        var words = UI.Stack(6, UI.Title(WeeklyText.CardTitle), UI.Text(story.Trying is { } trying ? WeeklyText.CardTrying(trying) : WeeklyText.CardLine, 16).Also(l => l.LineHeight = 1.15));
        words.HorizontalOptions = LayoutOptions.Start;
        words.MaximumWidthRequest = 200; // clear of the sun
        words.Margin = new Thickness(22);
        var open = UI.Primary(WeeklyText.Open, () => Open(story));
        open.Margin = new Thickness(22);
        open.VerticalOptions = LayoutOptions.End;
        return new Border
        {
            Content = new Grid { Children = { picture, words, open } },
            HeightRequest = 320,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 28 }
        };
    }

    private async void Open(StoryDto story)
    {
        if (_opening) return; // a double tap opens it once
        _opening = true;
        try { await Navigation.PushModalAsync(new StoryPage(_store, story) { Changed = changed => Content = Card(changed) }); }
        finally { _opening = false; }
    }
}
