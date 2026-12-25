using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>What someone said helped, given back to them. Hidden until there's something to show.</summary>
internal sealed class HelpingView : ContentView
{
    private readonly ForecastStore _store;

    public HelpingView(ForecastStore store)
    {
        _store = store;
        store.Changed += () => MainThread.BeginInvokeOnMainThread(Refresh);
        Refresh();
    }

    private void Refresh()
    {
        var helping = _store.Asks?.Helping;
        IsVisible = helping is not null;
        if (helping is null) { Content = null; return; }
        var card = UI.Stack(14, UI.Title(HelpText.Title));
        foreach (var (title, items) in new[] { (HelpText.Cravings, helping.Cravings), (HelpText.Eating, helping.Eating) })
            if (items.Count > 0) card.Add(UI.Stack(6, UI.Text(title, 16, Weight.SemiBold), UI.List(items, 16)));
        card.Add(UI.Text(HelpText.Small, 14));
        Content = UI.Card(card, Theme.Sage, outline: false, padding: 22);
    }
}
