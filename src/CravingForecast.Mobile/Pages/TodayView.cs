using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Layouts;

namespace CravingForecast.Mobile.Pages;

/// <summary>The Today tab: the day as a landscape to look through, then what's next and today's small questions, set in the soil.</summary>
public sealed class TodayView : ContentView
{
    private readonly ForecastStore _store;
    private readonly RefreshView _refresh = new() { RefreshColor = Theme.Leaf };
    private readonly ScrollView _scroll = new();
    private bool _pickingHour;
    private bool _busy;
    private string? _notice;
    private double? _look; // the hour someone moved to; null follows the clock
    private Action? _drawSky;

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

        var soil = UI.Stack(16);
        soil.Padding = new Thickness(16, 8, 16, HomePage.BarSpace + 28);
        if (_notice is not null) soil.Children.Add(Notice(_notice));
        var asking = true; // one of these small questions at a time
        if (_store.Asks?.FollowUp is { } ask)
            soil.Children.Add(SmallQuestion(LoopText.Question(ask.Choice), [.. FollowUps.AnswersFor(ask.Choice), FollowUpAnswer.Passed],
                LoopText.Answer, a => Run(() => _store.FollowUpAsync(ask, a), LoopText.Thanks(a))));
        else if (_store.Asks?.Night is { } night)
            soil.Children.Add(SmallQuestion(NightText.Question, [NightAnswer.Noticed, NightAnswer.DidntNotice, NightAnswer.Passed],
                NightText.Answer, a => Run(() => _store.NightAsync(night, a), NightText.Thanks(a))));
        else asking = false;
        soil.Children.Add(NextWindow(f));
        if (_store.NeedsSleepTap) soil.Children.Add(SleepPrompt());
        if (!asking && _store.Pending.FirstOrDefault() is { } pending) soil.Children.Add(FeedbackPrompt(pending));
        var support = UI.WebLink("Eating feels harder lately? Find support", "support", 15, Theme.OnLeaf);
        support.HorizontalOptions = LayoutOptions.Start;
        soil.Children.Add(UI.Stack(0, support, UI.Text("General patterns, not medical advice.", 14, Weight.Regular, Theme.OnDark).Also(l => l.Margin = new Thickness(8, 0))));

        _scroll.Content = Land(f, soil);
        _drawSky!();
    }

    /// <summary>The headline, the hills and a slider for looking through the day, with the soil's cards below. Moving it changes these in place, so the slider stays under the finger.</summary>
    private View Land(ForecastDto f, View soil)
    {
        var day = UI.Text($"{f.Date.ToDateTime(TimeOnly.MinValue):dddd}", 15, Weight.SemiBold);
        day.VerticalOptions = LayoutOptions.Center;
        var slept = UI.Text((f.Sleep ?? ForecastStore.SleepTapToday) switch
        {
            SleepQuality.Good => "Slept well",
            SleepQuality.Ok => "Slept okay",
            SleepQuality.Poor => "Slept poorly",
            _ => ""
        }, 15, Weight.SemiBold);
        slept.HorizontalOptions = LayoutOptions.End;
        slept.VerticalOptions = LayoutOptions.Center;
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
            var outlook = OutlookBuilder.For(f, clock);
            (headline.Text, detail.Text) = _look is { } look ? OutlookBuilder.At(f, (int)look) : (outlook.Headline, outlook.Detail);
            SetLight(Theme.LightAt(hour));
            day.TextColor = slept.TextColor = headline.TextColor = detail.TextColor = Light!.SkyInk;
            page.BackgroundColor = Light.Soil;
            now.IsVisible = _look is not null;
            slept.IsVisible = _look is null;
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

    private static View NextWindow(ForecastDto f)
    {
        var next = OutlookBuilder.CardFor(f, DateTime.Now);
        var card = UI.Stack(8, UI.Title(next.Title), UI.Body(next.When));
        if (next.Ideas.Count > 0)
        {
            card.Children.Add(UI.Body("A few ideas, if you'd like one:"));
            foreach (var idea in next.Ideas) card.Children.Add(UI.Body($"•  {idea}"));
        }
        card.Children.Add(UI.Text(Notes.Hunger, 16, Weight.SemiBold));
        if (next.Later is { } later) card.Children.Add(UI.Text(later, 14, Weight.Regular, Theme.Muted));
        if (f.PersonalShare < 0.1) card.Children.Add(UI.Text("Today's hills come from your quiz. They take your shape as you check in.", 14, Weight.Regular, Theme.Muted));
        return UI.Card(card, outline: false, padding: 22);
    }

    private View SleepPrompt() => Question("How did you sleep?", "One tap helps today's forecast.",
        UI.Wrap(new[] { (SleepQuality.Good, "Well"), (SleepQuality.Ok, "Okay"), (SleepQuality.Poor, "Poorly") }
            .Select(o => (View)UI.Pill(o.Item2, false, () => Run(() => _store.SetSleepAsync(o.Item1), Replies.Sleep(o.Item1))))));

    private View FeedbackPrompt(ZoneDto z)
    {
        var answers = UI.Stack(12, UI.Wrap(
        [
            UI.Pill("Yes, it hit", false, () => Feedback(z, FeedbackVerdict.Accurate, null)),
            UI.Pill("I was fine", false, () => Feedback(z, FeedbackVerdict.Missed, null)),
            UI.Pill("Different time", _pickingHour, () => { _pickingHour = !_pickingHour; Render(); })
        ]));
        if (_pickingHour)
        {
            answers.Children.Add(UI.Text("When did it hit?", 14, Weight.SemiBold, Theme.Body));
            answers.Children.Add(UI.Wrap(Enumerable.Range(6, 18).Select(h => (View)UI.Pill(TimeText.Hour(h), false,
                () => Feedback(z, FeedbackVerdict.DifferentTime, h)))));
        }
        answers.Children.Add(UI.Text("Either answer teaches Salus your days.", 14, Weight.Regular, Theme.Body));
        return Question("Was this accurate?", TriggerLabels.FeedbackPrompt(z), answers);
    }

    private static View Question(string title, string body, View answers) =>
        UI.Card(UI.Stack(12, UI.Stack(4, UI.Title(title), UI.Body(body)), answers), Theme.Sage, outline: false, padding: 22);

    /// <summary>A question with nothing to explain. The last answer is Skip, so it looks quieter.</summary>
    private static View SmallQuestion<T>(string question, IReadOnlyList<T> answers, Func<T, string> label, Action<T> pick) =>
        UI.Card(UI.Stack(12, UI.Title(question), UI.Wrap(answers.Select((a, i) => (View)(i < answers.Count - 1
            ? UI.Pill(label(a), false, () => pick(a))
            : UI.Plain(label(a), () => pick(a), Theme.Body))))), Theme.Sage, outline: false, padding: 22);

    private void Feedback(ZoneDto z, FeedbackVerdict verdict, int? hour)
    {
        _pickingHour = false;
        Run(() => _store.FeedbackAsync(z, verdict, hour), Replies.Feedback(verdict));
    }

    private static View Notice(string text)
    {
        var g = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        g.Add(UI.Icon(Icons.Check, Theme.Link, 18, 2.2), 0);
        g.Add(UI.Text(text, 16, Weight.SemiBold).Also(l => l.VerticalOptions = LayoutOptions.Center), 1);
        return UI.Card(g, Theme.Soft, outline: false, radius: 22, padding: new Thickness(20, 16));
    }

    private async void Run(Func<Task> action, string? reply)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await action();
            _notice = reply;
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
