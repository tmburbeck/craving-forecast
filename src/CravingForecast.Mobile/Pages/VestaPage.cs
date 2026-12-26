using System.Net;
using System.Numerics;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// A chat with Vesta, for people with Premium. Every line is written ahead of time and comes with the first request, so taps stay on
/// this phone. Only a typed food goes to the server, which answers it and keeps nothing.
/// </summary>
public sealed class VestaPage : ContentPage
{
    private readonly ForecastStore _store;
    private readonly VestaTime _time;
    private readonly Light _light;
    private readonly Color _tray;
    private readonly Label _part;
    private readonly Button _undo;
    private readonly ScrollView _scroll = new();
    private readonly VerticalStackLayout _log = new() { Spacing = 12, Padding = new Thickness(16, 14, 16, 26), MaximumWidthRequest = 560 };
    private readonly ContentView _replies = new() { MinimumHeightRequest = 132 };
    private VestaTalk? _talk;
    private bool _busy, _closed;

    public VestaPage(ForecastStore store, VestaTime time)
    {
        _store = store;
        _time = time;
        _light = Theme.LightAt(VestaText.Light(time));
        _tray = Theme.Mix(_light.Soil, _light.SoilShade, .3f);
        BackgroundColor = _tray;

        var name = UI.Heading(VestaText.Name, 24);
        name.TextColor = _light.SkyInk;
        _part = UI.Text(VestaText.Of(time), 14, Weight.Regular, _light.SkyInk);
        _undo = Quiet(VestaText.Undo, Undo, _light.SkyInk);
        _undo.IsVisible = false;
        var top = new Grid
        {
            ColumnSpacing = 10, Padding = new Thickness(12, 10), BackgroundColor = VestaArt.Painted ? Theme.PaintedSky(GardenSight.LightAt(VestaText.Light(time))).Top : _light.Sky,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        top.Add(UI.IconButton(Icons.Back, "Back to Today", Close), 0);
        top.Add(UI.Stack(0, name, _part).Also(s => s.VerticalOptions = LayoutOptions.Center), 1);
        top.Add(_undo, 2);

        _scroll.BackgroundColor = _light.Soil;
        _scroll.Content = VestaArt.Painted ? VestaArt.Garden(_light, VestaText.Light(time), _log) : UI.Stack(0, VestaArt.Scene(_light), _log);

        var small = UI.Text(VestaText.Privacy, 14, Weight.Regular, _light.OnSoil.WithAlpha(.85f));
        small.HorizontalTextAlignment = TextAlignment.Center;
        var foot = UI.Stack(0, _replies, small, UI.WebLink("Find support", "support", 14, _light.OnSoil));
        foot.BackgroundColor = _tray;
        foot.Padding = new Thickness(14, 8, 14, 4);

        var page = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        page.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None);
        top.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
        foot.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.All); // above the keyboard too
        page.Add(top, 0, 0);
        page.Add(_scroll, 0, 1);
        page.Add(foot, 0, 2);
        Content = page;
        _ = LoadAsync();
    }

    public static async void Open(VisualElement from, VestaTime time) =>
        await from.Navigation.PushModalAsync(new VestaPage(App.Instance.Create<ForecastStore>(), time));

    /// <summary>Which chat of which day was finished on this phone, so her opening line on Today isn't asked twice.</summary>
    public static bool Talked(VestaTime time) => Preferences.Get(TalkedKey, "") == Which(time);

    private const string TalkedKey = "vestaTalked";
    private static string Which(VestaTime time) => $"{DateTime.Now:yyyy-MM-dd} {time}";

    protected override void OnAppearing()
    {
        base.OnAppearing();
        SystemBars.UseDarkText(_light.SkyInk.GetLuminosity() < .5);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _closed = true;
        SystemBars.UseDarkText(true);
    }

    private async void Close()
    {
        if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync();
        await _store.ReturnAsync(); // so Today shows the chat is done
    }

    private async Task LoadAsync()
    {
        _replies.Content = null;
        try
        {
            if (await _store.GetVestaAsync() is not { } chat) return;
            _log.Clear();
            _talk = new VestaTalk(chat);
            _part.Text = VestaText.Of(chat.Time);
            await SayAsync();
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) { Close(); }
        catch (Exception)
        {
            _replies.Content = Center(UI.Stack(12, Problem(Replies.Failed), Go("Try again", () => _ = LoadAsync())));
        }
    }

    /// <summary>Adds her newest line after a short pause, with a small flame while she writes. Anyone who asked for less motion gets it at once.</summary>
    private async Task SayAsync()
    {
        var talk = _talk!;
        _undo.IsVisible = false;
        _replies.Content = null;
        if (!Motion.Reduced)
        {
            var flame = VestaArt.Flame();
            var writing = Hers(flame);
            SemanticProperties.SetDescription(writing, VestaText.Writing);
            _log.Add(writing);
            _ = ToEndAsync();
            new Animation { { 0, .5, new Animation(v => flame.ScaleY = v, 1, 1.1, Easing.SinInOut) }, { .5, 1, new Animation(v => flame.ScaleY = v, 1.1, 1, Easing.SinInOut) } }
                .Commit(flame, "Flicker", 16, 900, repeat: () => !_closed && _log.Contains(writing));
            await Task.Delay(talk.Pause);
            _log.Remove(writing);
        }
        if (_closed || _talk != talk) return;
        _log.Add(Hers(UI.Text(talk.Now.Line, 17)));
        if (talk.Now.Help) _log.Add(Raised(UI.WebLink("Find support", "support", 16, Theme.Ink)).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.Margin = new Thickness(44, 0, 0, 0); }));
        Ask();
        SemanticScreenReader.Announce(talk.Now.Line);
        if (talk.Ended) Preferences.Set(TalkedKey, Which(talk.Time));
        await ToEndAsync();
    }

    private void Ask()
    {
        var talk = _talk!;
        _undo.IsVisible = talk.CanUndo;
        _replies.Content = Center(talk.Ended
            ? new HorizontalStackLayout { Spacing = 12, HorizontalOptions = LayoutOptions.Center, Children = { Go(VestaText.Leave, Close), Quiet(VestaText.Over, () => _ = LoadAsync(), _light.OnSoil) } }
            : ChoicesView.SmallClouds([.. talk.Now.Replies.Select(r => r.Text)], Pick));
    }

    private async void Pick(int i)
    {
        var reply = _talk!.Now.Replies[i];
        if (reply.Next.Length == 0) { Type(); return; }
        _talk.Pick(reply);
        _log.Add(Mine(reply.Text));
        await SayAsync();
    }

#if DEBUG
    /// <summary>Taps a reply once the example chat is open, for screenshots.</summary>
    public VestaPage Tapping(int reply)
    {
        Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), () => Pick(reply));
        return this;
    }
#endif

    private void Type(string typed = "", string? problem = null)
    {
        var box = UI.Field(VestaText.Example, Keyboard.Text);
        (box.Text, box.MaxLength, box.ReturnType) = (typed, VestaReply.Longest, ReturnType.Send);
        SemanticProperties.SetDescription(box, VestaText.Ask);
        box.Completed += (_, _) => Send(box.Text);
        var form = UI.Stack(10, UI.Text(VestaText.Ask, 16, Weight.SemiBold, _light.OnSoil), UI.Box(box),
            new HorizontalStackLayout { Spacing = 10, Children = { Go(VestaText.Send, () => Send(box.Text)), Quiet(VestaText.Never, Ask, _light.OnSoil) } });
        if (problem is not null) form.Insert(0, Problem(problem));
        _replies.Content = Center(form);
        box.Loaded += (_, _) => box.Focus();
    }

    private async void Send(string? typed)
    {
        if (_busy || string.IsNullOrWhiteSpace(typed)) return;
        _busy = true;
        var text = typed.Trim();
        try
        {
            var answer = await _store.TellVestaAsync(new VestaTypedRequest(_talk!.Time, text));
            _talk.Typed(text, answer);
        }
        catch (Exception)
        {
            Type(text, VestaText.Lost);
            SemanticScreenReader.Announce(VestaText.Lost);
            return;
        }
        finally { _busy = false; }
        _log.Add(Mine(text));
        await SayAsync();
    }

    private void Undo()
    {
        _talk!.Undo();
        _log.Clear();
        foreach (var line in _talk.Log) _log.Add(line.Mine ? Mine(line.Text) : Hers(UI.Text(line.Text, 17)));
        Ask();
        _ = ToEndAsync();
    }

    private async Task ToEndAsync()
    {
        await Task.Delay(60); // the new line needs its height first
        if (!_closed) await _scroll.ScrollToAsync(0, Math.Max(0, _scroll.ContentSize.Height - _scroll.Height), !Motion.Reduced);
    }

    // ---------- Pieces ----------

    private static View Center(View view)
    {
        view.VerticalOptions = LayoutOptions.Center;
        view.MaximumWidthRequest = 560;
        return view;
    }

    private static View Bubble(View words, Color color, CornerRadius corners) => new Border
    {
        Content = words, Padding = new Thickness(16, 12), BackgroundColor = color, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = corners }
    };

    private static View Mine(string text)
    {
        var bubble = Bubble(UI.Text(text, 17), Theme.Sage, new CornerRadius(22, 22, 22, 6));
        bubble.HorizontalOptions = LayoutOptions.End;
        bubble.Margin = new Thickness(64, 0, 0, 0);
        return bubble;
    }

    private static View Hers(View words)
    {
        var line = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 0, 36, 0), ColumnDefinitions = { new ColumnDefinition(new GridLength(36)), new ColumnDefinition(GridLength.Star) } };
        var face = new Border { Content = new Image { Source = "vesta_face.png", Aspect = Aspect.AspectFill }, WidthRequest = 36, HeightRequest = 36, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 18 }, VerticalOptions = LayoutOptions.End };
        AutomationProperties.SetExcludedWithChildren(face, true);
        line.Add(face, 0);
        line.Add(Bubble(words, Theme.Card, new CornerRadius(22, 22, 6, 22)).Also(b => b.HorizontalOptions = LayoutOptions.Start), 1);
        return line;
    }

    private Label Problem(string text) => UI.Text(text, 15, Weight.SemiBold, _light.OnSoil);

    private static Button Go(string text, Action onTap) => Raised(UI.Plain(text, onTap, Theme.Ink));

    private static Button Raised(Button button)
    {
        (button.BackgroundColor, button.CornerRadius, button.HeightRequest, button.Padding) = (Theme.Card, 24, 48, new Thickness(22, 0));
        return button;
    }

    private static Button Quiet(string text, Action onTap, Color ink)
    {
        var button = UI.Plain(text, onTap, ink);
        (button.BackgroundColor, button.CornerRadius, button.HeightRequest, button.Padding, button.FontSize) = (ink.WithAlpha(.12f), 22, 44, new Thickness(16, 0), 15);
        button.VerticalOptions = LayoutOptions.Center;
        return button;
    }
}

/// <summary>Vesta in the garden: on her plinth above a chat, and on her card on Today.</summary>
internal static class VestaArt
{
    public const double Height = 192;

    /// <summary>The ocean look's scene is drawn; the garden's is painted.</summary>
    public static bool Painted => Theme.Look != SalusLook.Ocean;

    /// <summary>Her corner of the painted garden, on a hill that goes on under the chat and fades into the soil.</summary>
    public static View Garden(Light light, double hour, View log)
    {
        var small = DeviceDisplay.MainDisplayInfo is { Density: > 0 } screen && screen.Height / screen.Density <= 740;
        double tall = small ? 232 : 284;
        var sight = GardenSight.At(hour, .16) with { Ridge = [.. Enumerable.Range(0, 41).Select(i => 7 * Math.Sin(i / 5.0 - 1.5))] };
        var land = new PaintedGarden(sight) { Deep = 560, Skyline = small ? 104 : 126, Ground = small ? 212 : 262, Fade = 340, Soil = light.Soil };
        var statue = new Image
        {
            Source = sight.Night > 0 ? "vesta_garden_night.webp" : "vesta_garden.webp", Aspect = Aspect.AspectFit, HeightRequest = tall, WidthRequest = tall * 484 / 840,
            HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(tall * 484 / 840 + 8, 0, 0, 0)
        };
        SemanticProperties.SetDescription(statue, VestaText.Portrait);
        return new Grid { Children = { land, UI.Stack(0, statue, log) } };
    }

    public static View Scene(Light light)
    {
        var land = new GraphicsView { Drawable = new VestaLand(light), BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(land, false);
        return new Grid { HeightRequest = Height, Children = { land, Bust(92, new Thickness(178, 8, 0, 0), LayoutOptions.Center) } };
    }

    /// <summary>Her card, with her opening line, or a quieter one once that chat is done.</summary>
    public static View Card(VestaDto vesta, bool talked, Action open)
    {
        var light = Theme.LightAt(VestaText.Light(vesta.Time));
        Label Ink(Label label) { label.TextColor = light.SkyInk; return label; }
        var hello = UI.Heading(talked ? VestaText.Again : vesta.Hello, 21);
        SemanticProperties.SetHeadingLevel(hello, SemanticHeadingLevel.None);
        hello.LineHeight = 1.15;
        var words = UI.Stack(10, Ink(UI.Title(VestaText.Name)), Ink(hello), UI.Pill(VestaText.Open, false, open).Also(b => { b.HorizontalOptions = LayoutOptions.Start; b.BorderWidth = 0; b.Margin = new Thickness(0, 6, 0, 0); }));
        words.Padding = new Thickness(22, 22, 0, 22);
        var row = new Grid { MinimumHeightRequest = 196, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(140)) } };
        View hill = Painted
            ? new PaintedGarden(GardenSight.At(VestaText.Light(vesta.Time), .5) with { Sun = 0 }, soft: true) { Skyline = 104, Zoom = 1.5 }
            : new GraphicsView { Drawable = new VestaHill(light), BackgroundColor = Colors.Transparent, HeightRequest = VestaHill.Height, VerticalOptions = LayoutOptions.End, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(hill, false);
        Grid.SetColumnSpan(hill, 2);
        row.Add(hill);
        row.Add(words, 0);
        row.Add(Bust(136, new Thickness(0, 12, 4, -10), LayoutOptions.End), 1);
        row.IsClippedToBounds = true;
        return UI.Card(row, light.Sky, outline: false, padding: 0);
    }

    private static Image Bust(double width, Thickness margin, LayoutOptions across)
    {
        var bust = new Image { Source = "vesta.png", WidthRequest = width, HeightRequest = width * 675 / 526, Aspect = Aspect.AspectFit, Margin = margin, HorizontalOptions = across, VerticalOptions = across.Alignment == LayoutAlignment.End ? LayoutOptions.End : LayoutOptions.Start };
        SemanticProperties.SetDescription(bust, VestaText.Portrait);
        return bust;
    }

    public static View Flame()
    {
        Microsoft.Maui.Controls.Shapes.Path Part(string data, Color color) => new() { Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!, Fill = new SolidColorBrush(color), StrokeThickness = 0 };
        return new Grid
        {
            WidthRequest = 24, HeightRequest = 24, AnchorY = .9,
            Children =
            {
                Part("M12 2C13 6 18 8.2 18 14A6 6 0 0 1 6 14C6 11.4 7.3 10 8.4 8.6C9.7 7 11.6 5 12 2Z", Theme.Flame),
                Part("M12.2 10C12.7 12 14.8 13 14.8 15.4A2.8 2.8 0 0 1 9.2 15.4C9.2 13.2 11.5 12.4 12.2 10Z", Theme.FlameHeart)
            }
        };
    }
}

/// <summary>The low hill along the foot of her card, kept under her words so they stay on the sky.</summary>
internal sealed class VestaHill(Light light) : IDrawable
{
    public const double Height = 72;

    public void Draw(ICanvas canvas, RectF area)
    {
        var hill = new PathF();
        hill.MoveTo(area.Left, area.Bottom);
        hill.LineTo(area.Left, area.Top + 20);
        hill.QuadTo(area.Center.X, area.Top - 16, area.Right, area.Top + 14);
        hill.LineTo(area.Right, area.Bottom);
        hill.Close();
        canvas.Antialias = true;
        canvas.FillColor = light.HillLow;
        canvas.FillPath(hill);
    }
}

/// <summary>The hills, plants and plinth behind her, on a 390-wide sheet whose hills run on past both sides.</summary>
internal sealed class VestaLand(Light light) : IDrawable
{
    private const string
        Far = "M-1400 126C-1200 100 -1000 146 -800 126C-600 106 -500 100 -350 120C-200 140 -60 156 0 126C60 96 110 132 180 114C250 96 310 86 390 118C470 150 640 92 800 116C960 140 1300 90 1800 118V192H-1400Z",
        Hill = "M-1400 162C-1200 136 -1000 182 -800 162C-600 142 -500 136 -350 156C-200 176 -60 192 0 162C90 132 160 172 240 154C320 136 350 140 390 150C430 160 640 136 800 154C960 172 1300 130 1800 152V192H-1400Z",
        Soil = "M-1400 182C-1200 156 -1000 202 -800 182C-600 162 -500 156 -350 176C-200 196 -60 198 0 182C100 166 260 170 390 180C520 190 640 168 800 178C960 188 1300 166 1800 178",
        Plinth = "M-19 -30H19L21 0H-21Z", PlinthShade = "M9 -30H19L21 0H9Z";

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.Antialias = true;
        canvas.FillColor = light.Sky;
        canvas.FillRectangle(area);
        var across = area.Center.X - 195;
        var sheet = Matrix3x2.CreateTranslation(across, area.Y);
        void Fill(string path, Color color, Matrix3x2? place = null) { canvas.FillColor = color; canvas.FillPath(LandscapeDrawing.Shape(path, place ?? sheet)); }

        foreach (var (r, alpha) in new[] { (76, .16f), (54, .22f) })
        {
            canvas.FillColor = Theme.Sunlit.WithAlpha(alpha);
            canvas.FillCircle(across + 284, area.Y + 78, r);
        }
        Fill(Far, light.FarHill);
        Fill(Hill, light.HillLow);
        foreach (var (x, kind, tall, shade) in new[] { (44, PlantKind.Flower, 52, 1), (88, PlantKind.Leafy, 34, 2), (134, PlantKind.Leafy, 42, 1), (172, PlantKind.Grass, 24, 2), (222, PlantKind.Flower, 42, 1), (338, PlantKind.Leafy, 30, 2), (374, PlantKind.Leafy, 36, 1) })
            LandscapeDrawing.DrawPlant(canvas, light, Plant.Draw(x / 390.0, kind, tall * 2, shade, look: Theme.Look), across + x, area.Y + 180, .5f, true);

        var foot = Matrix3x2.CreateScale(1.28f) * Matrix3x2.CreateTranslation(across + 284, area.Y + 172);
        Fill(Plinth, Theme.Stone, foot);
        Fill(PlinthShade, Theme.StoneShade.WithAlpha(.55f), foot);
        canvas.FillColor = Theme.StoneLight;
        canvas.FillRoundedRectangle(across + 254, area.Y + 127, 60, 8, 2);

        Fill(Soil + "V192H-1400Z", light.Soil);
        canvas.StrokeColor = light.Edge;
        canvas.StrokeSize = 6;
        canvas.DrawPath(LandscapeDrawing.Shape(Soil, sheet));
        canvas.RestoreState();
    }
}
