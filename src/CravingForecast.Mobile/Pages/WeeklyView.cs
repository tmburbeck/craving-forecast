using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>The weekly look back. It's an extra, so it stays hidden until it has something to say, and when it can't be fetched.</summary>
internal sealed class WeeklyView : ContentView
{
    private readonly ForecastStore _store;
    private ForecastDto? _forecast;
    private bool _kept;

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
        IReadOnlyList<string> said = [];
        if (forecast is not null)
        {
            try { said = (await _store.GetReflectionAsync())?.Sentences ?? []; }
            catch (Exception) { /* nothing to show this time */ }
            if (!ReferenceEquals(forecast, _forecast) || kept != _kept) return; // a newer one is on its way
        }
        var words = UI.Stack(8, UI.Title(WeeklyText.Title));
        foreach (var x in said) words.Add(UI.Body(x));
        Content = UI.Card(words, Theme.Soft, outline: false, padding: 22);
        IsVisible = said.Count > 0;
    }
}
