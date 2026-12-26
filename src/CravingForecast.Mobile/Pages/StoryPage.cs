using System.Numerics;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>The weekly look back as a few full-screen slides. Nothing moves on by itself: a tap or the buttons do that.</summary>
public sealed class StoryPage : ContentPage
{
    private readonly ForecastStore _store;
    private StoryDto _story;
    private readonly StoryDrawing _drawing = new();
    private readonly GraphicsView? _picture;
    private readonly PaintedGarden? _garden; // instead of the drawing, except with the ocean look
    private readonly AbsoluteLayout _labels = new() { InputTransparent = true, SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) }; // measured from the screen's edges, like the picture
    private readonly ContentView _words = new();
    private readonly Grid _bars = new() { ColumnSpacing = 6, HeightRequest = 4, VerticalOptions = LayoutOptions.Center };
    private readonly Button _back, _next;
    private int _at;
    private bool _busy;

    /// <summary>Called when someone takes on the last slide's idea or lets it go.</summary>
    public Action<StoryDto>? Changed { get; init; }

    public StoryPage(ForecastStore store, StoryDto story, int at = 0)
    {
        _store = store;
        _story = story;
        _drawing.Art = StoryArt.For(story.Slides[Math.Clamp(at, 0, story.Slides.Count - 1)], Theme.Look);
        View picture = Theme.Look == SalusLook.Ocean
            ? _picture = new GraphicsView { Drawable = _drawing, BackgroundColor = Colors.Transparent, InputTransparent = true }
            : _garden = new PaintedGarden(PaintedGarden.Of(_drawing.Art), soft: true, plants: true) { Sheet = true, Fade = 150 };
        AutomationProperties.SetIsInAccessibleTree(picture, false); // the words say the same
        AutomationProperties.SetExcludedWithChildren(_labels, true);
        _labels.SizeChanged += (_, _) => PlaceLabels();
        _back = Move("Back", -1);
        _next = Move("Next", 1);

        for (var i = 0; i < story.Slides.Count; i++)
        {
            _bars.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _bars.Add(new BoxView { CornerRadius = 2 }, i);
        }
        var top = new Grid { ColumnSpacing = 14, Padding = new Thickness(20, 10, 16, 0), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        top.Add(_bars, 0);
        top.Add(UI.IconButton(Icons.Close, "Close", Close), 1);
        var foot = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None), Padding = new Thickness(20, 0, 20, 14), Children = { _back.Also(b => b.HorizontalOptions = LayoutOptions.Start), _next.Also(b => b.HorizontalOptions = LayoutOptions.End) } };

        var front = new Grid
        {
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container),
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
        };
        front.Add(top, 0, 0);
        front.Add(new ScrollView { Content = _words, VerticalScrollBarVisibility = ScrollBarVisibility.Never }, 0, 1);
        front.Add(foot, 0, 2);
        // The buttons sit above the phone's own bar at the bottom, so the ground rises by as much to leave room for its labels.
        foot.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(Y) or nameof(Height)) || foot.Height <= 0) return;
            var below = (float)Math.Min(0, foot.Y + foot.Height - front.Height);
            if (Math.Abs(below - _drawing.Below) < .5) return;
            _drawing.Below = below;
            _picture?.Invalidate();
            if (_garden is not null) { _garden.Lift = -below; _garden.Refresh(); }
            PlaceLabels();
        };
        // The quick way, as in other apps' stories: the left third goes back and the rest goes on.
        OnTap(front);
        OnTap(_words);
        Content = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None), Children = { picture, _labels, front } };
        Show(Math.Clamp(at, 0, story.Slides.Count - 1));
    }

    private void OnTap(View view)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, e) => { if (e.GetPosition(this) is { } p) Go(p.X < Width / 3 ? -1 : 1); };
        view.GestureRecognizers.Add(tap);
    }

    private Button Move(string text, int by)
    {
        var button = UI.Plain(text, () => { if (by > 0 && _at == _story.Slides.Count - 1) Close(); else Go(by); }, Theme.Ink);
        button.BackgroundColor = Theme.Card;
        button.HeightRequest = 50;
        button.CornerRadius = 25;
        button.MinimumWidthRequest = 104;
        return button;
    }

    private void Go(int by)
    {
        if (_at + by >= 0 && _at + by < _story.Slides.Count) Show(_at + by);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UseBars();
    }

    private Light Light => Theme.LightAt(_drawing.Art.Hour);

    private void UseBars() => SystemBars.UseDarkText(Light.SkyInk.GetLuminosity() < .5);

    private async void Close()
    {
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
        SystemBars.UseDarkText(true);
    }

    private void Show(int at)
    {
        _at = at;
        var slide = _story.Slides[at];
        _drawing.Art = StoryArt.For(slide, Theme.Look);
        _picture?.Invalidate();
        if (_garden is not null)
        {
            (_garden.Soil, _garden.Way) = (Light.Soil, _drawing.Art.Way is { } way ? PathBuilder.Build(way) : null);
            _garden.Show(PaintedGarden.Of(_drawing.Art, _garden.Sight));
        }
        var ink = Light.SkyInk;
        BackgroundColor = Light.Sky;

        for (var i = 0; i < _bars.Count; i++) ((BoxView)_bars[i]).Color = ink.WithAlpha(i <= at ? 1 : .25f);
        SemanticProperties.SetDescription(_bars, $"Slide {at + 1} of {_story.Slides.Count}");
        _back.IsVisible = at > 0;
        _back.TextColor = Light.OnSoil;
        _back.BackgroundColor = Light.OnSoil.WithAlpha(.16f);
        _next.Text = at == _story.Slides.Count - 1 ? "Done" : "Next";

        Label Line(string text) => UI.Text(text, 19, Weight.Regular, ink).Also(l => l.LineHeight = 1.15);
        Label Small(string text) => UI.Text(text, 16, Weight.SemiBold, ink);
        var title = UI.Heading(slide.Title, 38);
        title.TextColor = ink;
        var words = UI.Stack(12);
        if (slide.Scene == StoryScene.Focus) words.Add(Small(WeeklyText.FocusCaption));
        words.Add(title);
        if (slide.Scene == StoryScene.Opening) words.Add(Small(TimeText.Days(_story.From, _story.To)));
        if (slide.Scene == StoryScene.Working) words.Add(UI.List(slide.Lines, 19));
        else foreach (var line in slide.Lines) words.Add(Line(line));
        if (slide.Clouds is { } clouds) words.Add(Clouds(clouds));
        if (slide.Scene == StoryScene.Focus && _story.Offer) words.Add(Offer(ink));
        words.Padding = new Thickness(24, 20, 24, 16);
        words.MaximumWidthRequest = 520;
        _words.Content = words;

        _labels.Clear();
        foreach (var (_, text) in _drawing.Art.Labels)
            _labels.Add(UI.Text(text, 14, Weight.SemiBold, Light.OnSoil).Also(l => l.HorizontalTextAlignment = TextAlignment.Center));
        PlaceLabels();

        if (IsLoaded) UseBars();
        title.Loaded += (_, _) => title.SetSemanticFocus();
        if (!Motion.Reduced)
            words.Loaded += (_, _) => new Animation(v => { words.Opacity = v; words.TranslationY = 12 * (1 - v); }, 0, 1, Easing.CubicOut).Commit(words, "Arrive", 16, 400);
    }

    /// <summary>One tap takes the idea on as this week's experiment, and another lets it go.</summary>
    private View Offer(Color ink)
    {
        var offer = UI.Stack(6);
        if (_story.Trying is null)
        {
            var yes = UI.Primary(WeeklyText.Try, () => Try(true));
            yes.HeightRequest = 50;
            yes.CornerRadius = 25;
            yes.Padding = new Thickness(24, 0);
            yes.HorizontalOptions = LayoutOptions.Start;
            offer.Add(yes);
        }
        else
        {
            offer.Add(UI.Text(WeeklyText.Trying, 17, Weight.SemiBold, ink));
            offer.Add(UI.Plain(WeeklyText.StopTrying, () => Try(false), ink).Also(b => { b.Padding = 0; b.HorizontalOptions = LayoutOptions.Start; }));
        }
        return offer;
    }

    private async void Try(bool yes)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (await _store.TryAsync(yes) is not { Slides.Count: > 0 } story || story.Slides.Count != _story.Slides.Count) { Close(); return; } // a new week began meanwhile
            _story = story;
            Changed?.Invoke(story);
            Show(_at);
        }
        catch (Exception) { await UI.Alert("That didn't go through", "Check your connection and try again."); }
        finally { _busy = false; }
    }

    private void PlaceLabels()
    {
        if (_labels.Width <= 0) return;
        var scale = StoryDrawing.Scale(_labels.Width);
        for (var i = 0; i < _labels.Count && i < _drawing.Art.Labels.Count; i++)
            _labels.SetLayoutBounds(_labels[i], new Rect((_labels.Width - StoryArt.Width * scale) / 2 + _drawing.Art.Labels[i].X * scale - 80,
                _labels.Height + _drawing.Below - (StoryArt.Height - StoryArt.LabelTop) * scale, 160, 22));
    }

    private static View Clouds(IReadOnlyList<StoryCloud> clouds)
    {
        var sky = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Center };
        for (var i = 0; i < clouds.Count; i++)
        {
            var size = clouds[i].Size switch { 3 => 22, 2 => 18, _ => 15 };
            var words = UI.Text(clouds[i].Text, size, Weight.SemiBold);
            words.HorizontalTextAlignment = TextAlignment.Center;
            words.VerticalTextAlignment = TextAlignment.Center;
            words.Margin = CloudDrawing.Around;
            var shape = new GraphicsView { Drawable = new CloudDrawing(i % 2 == 1), BackgroundColor = Colors.Transparent, InputTransparent = true };
            AutomationProperties.SetIsInAccessibleTree(shape, false);
            var cloud = new Grid
            {
                HeightRequest = CloudDrawing.Tall + CloudDrawing.Around.VerticalThickness,
                WidthRequest = Math.Max(150, clouds[i].Text.Length * size * .56 + 66),
                Margin = new Thickness(0, -6),
                Children = { shape, words }
            };
            FlexLayout.SetShrink(cloud, 0);
            sky.Add(cloud);
        }
        return sky;
    }
}

/// <summary>Draws a slide's picture (see <see cref="StoryArt"/>), as wide as the screen and standing on its bottom edge.</summary>
internal sealed class StoryDrawing(float below = 0) : IDrawable
{
    /// <summary>How far the picture's bottom edge is under the screen's, or above it when negative.</summary>
    public float Below { get; set; } = below;

    public StoryArt Art { get; set; } = StoryArt.For(new(StoryScene.Opening, "", []), Theme.Look);

    /// <summary>Wide screens get a middle-sized picture with the ground carried on beside it.</summary>
    public static double Scale(double width) => Math.Min(width / StoryArt.Width, 1.4);

    public void Draw(ICanvas canvas, RectF area)
    {
        var light = Theme.LightAt(Art.Hour);
        var scale = (float)Scale(area.Width);
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.Antialias = true;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.FillColor = light.Sky;
        canvas.FillRectangle(area);
        var ground = area.Bottom + Below - (float)(StoryArt.Height - StoryArt.Ground) * scale;
        canvas.FillColor = light.Soil;
        canvas.FillRectangle(area.X, ground, area.Width, area.Bottom - ground);
        canvas.Translate(area.X + (area.Width - (float)StoryArt.Width * scale) / 2, area.Bottom + Below - (float)StoryArt.Height * scale);
        canvas.Scale(scale, scale);

        foreach (var s in Art.Shapes)
        {
            var color = s.Paint switch
            {
                StoryPaint.FarHill => light.FarHill,
                StoryPaint.Soil => light.Soil,
                StoryPaint.Sun => light.Sun,
                StoryPaint.Meadow => light.Edge,
                StoryPaint.Hill => light.HillLow,
                _ => light.Contour
            };
            var shape = PathBuilder.Build(s.Path);
            if (s.Line > 0)
            {
                canvas.StrokeColor = color.WithAlpha((float)s.Opacity);
                canvas.StrokeSize = (float)s.Line;
                canvas.DrawPath(shape);
                continue;
            }
            if (s.Paint == StoryPaint.Hill)
                canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, light.HillHigh), new PaintGradientStop(1, light.HillLow)], new Point(0, 0), new Point(0, 1)),
                    new RectF(0, (float)StoryArt.HillTop, (float)StoryArt.Width, (float)(StoryArt.Ground - StoryArt.HillTop)));
            else canvas.FillColor = color.WithAlpha((float)s.Opacity);
            canvas.FillPath(shape);
        }
        foreach (var (x, y, size, plant) in Art.Plants)
            LandscapeDrawing.DrawPlant(canvas, light, plant, (float)x, (float)y, (float)size, true);
        canvas.RestoreState();
    }
}
