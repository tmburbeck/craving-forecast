using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>Which look Salus wears, for people with Premium. Everyone else has the garden and isn't told otherwise here.</summary>
internal sealed class LookView : ContentView
{
    private readonly ForecastStore _store;
    private bool _busy, _error;

    public LookView(ForecastStore store)
    {
        _store = store;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Render);
        Render();
    }

    private void Render()
    {
        IsVisible = _store.Asks?.Look is not null;
        if (_store.Asks?.Look is not { } worn) { Content = null; return; }

        var looks = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        foreach (var look in Enum.GetValues<SalusLook>()) looks.Add(Choice(look, look == worn), (int)look);
        var card = UI.Stack(14, UI.Stack(4, UI.Title(LookText.Title), UI.Body(LookText.Lead)), looks);
        if (_error) card.Add(UI.Text(Replies.Failed, 15, Weight.SemiBold, Theme.DangerText));
        Content = UI.Card(card, outline: false, padding: 20);
    }

    private View Choice(SalusLook look, bool worn)
    {
        var picture = new Border
        {
            Content = look == SalusLook.Ocean
                ? new GraphicsView { Drawable = new LookDrawing(look), BackgroundColor = Colors.Transparent, InputTransparent = true }
                : new PaintedGarden(GardenSight.At(13.5, .4)) { Skyline = 72 },
            HeightRequest = 150, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 18 }
        };
        var name = UI.Text(LookText.Of(look), 16, Weight.SemiBold);
        name.HorizontalTextAlignment = TextAlignment.Center;
        var tap = UI.Plain("", () => Pick(look));
        SemanticProperties.SetDescription(tap, worn ? $"{LookText.Of(look)}, selected" : LookText.Of(look));
        var seen = UI.Stack(8, picture, name);
        AutomationProperties.SetExcludedWithChildren(seen, true); // the button over it says the same
        var tile = UI.Card(new Grid { Children = { seen, tap } }, Theme.Soft, radius: 24, padding: new Thickness(6, 6, 6, 12));
        (tile.Stroke, tile.StrokeThickness) = (new SolidColorBrush(worn ? Theme.Leaf : Theme.Soft), 2);
        return tile;
    }

    private async void Pick(SalusLook look)
    {
        if (_busy || look == _store.Asks?.Look) return;
        (_busy, _error) = (true, false);
        try { await _store.PickLookAsync(look); } // the app then draws its screens again
        catch (Exception)
        {
            _error = true;
            Render();
        }
        finally { _busy = false; }
    }
}
