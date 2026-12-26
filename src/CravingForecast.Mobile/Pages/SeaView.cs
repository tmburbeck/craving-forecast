using System.Diagnostics;
using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>Water that lifts for four seconds and settles for four. It holds still when paused or when the phone reduces movement.</summary>
internal abstract class Sea : AbsoluteLayout
{
    private readonly Stopwatch _clock = new();

    protected Sea(bool playing)
    {
        IsClippedToBounds = true;
        InputTransparent = true;
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None);
        SizeChanged += (_, _) => { if (Width > 0 && Height > 0) { Arrange(); Move(Seconds); } };
        // Nothing can move before it's on screen.
        Loaded += (_, _) => Playing = playing;
        Unloaded += (_, _) => Playing = false;
    }

    protected double Seconds => _clock.Elapsed.TotalSeconds;

    /// <summary>Called with the seconds breathed so far, each time the water moves.</summary>
    public Action<double>? Moved { get; set; }

    public bool Playing
    {
        get => _clock.IsRunning;
        set
        {
            if (value == _clock.IsRunning) return;
            if (value)
            {
                _clock.Start();
                new Animation(_ => { Move(Seconds); Moved?.Invoke(Seconds); }).Commit(this, "Breathe", 16, 1000, repeat: () => _clock.IsRunning);
            }
            else
            {
                _clock.Stop();
                this.AbortAnimation("Breathe");
            }
        }
    }

    protected abstract void Arrange();

    protected abstract void Move(double seconds);
}

/// <summary>
/// The ocean look's breathing wave: the water lifts for four seconds and settles for four. Each wave is drawn once and then only moved,
/// which keeps it smooth.
/// </summary>
internal sealed class SeaView : Sea
{
    private const double Below = 40; // the waves reach past the bottom edge, so lifting never shows a gap

    private static readonly (double Left, Plant Plant)[] Reeds =
    [
        (.07, Plant.Draw(.1, PlantKind.Grass, 120, 1, look: SalusLook.Ocean)), (.16, Plant.Draw(.25, PlantKind.Grass, 84, 2, look: SalusLook.Ocean)),
        (.84, Plant.Draw(.4, PlantKind.Grass, 96, 1, look: SalusLook.Ocean)), (.93, Plant.Draw(.55, PlantKind.Flower, 66, 2, look: SalusLook.Ocean))
    ];

    private readonly GraphicsView _sky = Layer(new Sky());
    private readonly GraphicsView _reeds = Layer(new ReedBed());
    private readonly (Swell Swell, GraphicsView View)[] _swells =
    [
        (Swell.Back, Layer(new Water(Swell.Back, Theme.Wave1))),
        (Swell.Middle, Layer(new Water(Swell.Middle, Theme.Wave2))),
        (Swell.Front, Layer(new Water(Swell.Front, Theme.Wave3, Theme.WaveDeep)))
    ];

    public SeaView(bool playing) : base(playing)
    {
        Children.Add(_sky);
        Children.Add(_swells[0].View);
        Children.Add(_reeds); // the water in front hides their roots
        Children.Add(_swells[1].View);
        Children.Add(_swells[2].View);
    }

    private static GraphicsView Layer(IDrawable drawing)
    {
        var layer = new GraphicsView { Drawable = drawing, BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(layer, false);
        return layer;
    }

    protected override void Arrange()
    {
        this.SetLayoutBounds(_sky, new Rect(0, 0, Width, Height));
        this.SetLayoutBounds(_reeds, new Rect(0, Height * Swell.Middle.Top - 98, Width, 160));
        foreach (var (swell, view) in _swells)
            this.SetLayoutBounds(view, new Rect(0, Height * swell.Top, Width + swell.Length, Height * (1 - swell.Top) + Below));
    }

    protected override void Move(double seconds)
    {
        foreach (var (swell, view) in _swells)
        {
            var (left, up) = swell.At(seconds);
            view.TranslationX = -left;
            view.TranslationY = -up;
        }
        _reeds.TranslationY = -Swell.Middle.At(seconds).Up;
    }

    internal sealed class Sky : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.Plain(Theme.WaveSky);
            canvas.FillRectangle(area);
            float x = area.Width * .72f, y = area.Height * .45f, reach = .6f * new PointF(x, area.Height - y).Distance(PointF.Zero);
            canvas.SetFillPaint(new RadialGradientPaint([new PaintGradientStop(0, Theme.WaveGlow), new PaintGradientStop(1, Theme.WaveGlow.WithAlpha(0))], new Point(.5, .5), .5),
                new RectF(x - reach, y - reach, reach * 2, reach * 2));
            canvas.FillCircle(x, y, reach);
        }
    }

    internal sealed class ReedBed : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.StrokeLineCap = LineCap.Round;
            foreach (var (left, plant) in Reeds) LandscapeDrawing.DrawPlant(canvas, Theme.LightAt(12), plant, (float)left * area.Width, area.Height, 1, true);
        }
    }

    internal sealed class Water(Swell swell, Color color, Color? deep = null) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            var crest = swell.Crest(area.Width);
            canvas.Plain(color);
            canvas.FillPath(PathBuilder.Build(FormattableString.Invariant($"{crest}V{area.Height}H0Z")));
            var line = PathBuilder.Build(crest);
            canvas.StrokeSize = 1;
            for (var i = 0; i < swell.Lines; i++)
            {
                canvas.SaveState();
                canvas.Translate(0, 8 + i * 12);
                canvas.StrokeColor = Theme.WaveLine.WithAlpha((float)swell.Fade(i));
                canvas.DrawPath(line);
                canvas.RestoreState();
            }
            if (deep is null) return;
            var below = new RectF(0, 60, area.Width, area.Height - 60);
            canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, deep.WithAlpha(0)), new PaintGradientStop(1, deep.WithAlpha(.6f))], new Point(0, 0), new Point(0, 1)), below);
            canvas.FillRectangle(below);
        }
    }
}

/// <summary>
/// The garden look's water, as the web app paints it: the hills over a lake that holds their reflection and the sun's path. The lake is six pictures of the
/// same water a moment apart (tools/paint-phone.mjs), blended one into the next so its ripples keep moving, and the whole of it lifts and settles with the breath.
/// </summary>
internal sealed class PaintedSea : Sea
{
    /// <summary>How long the sun waits for the flower's petals to leave before it rises, in milliseconds.</summary>
    public const uint Waits = 900;

    private const double Moment = .6, Tide = .042;

    private readonly PaintedGarden _garden;
    private readonly AbsoluteLayout _lake = new() { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
    private readonly Image[] _water;
    private readonly double _shore, _tide;
    private readonly Point? _from;
    private double _risen = 1;

    /// <param name="shore">How far down the water starts, 0 to 1.</param>
    /// <param name="from">Where the flower's heart was, for the sun to rise from.</param>
    public PaintedSea(bool playing, double shore = .565, Point? from = null) : base(playing)
    {
        AutomationProperties.SetExcludedWithChildren(this, true);
        _shore = shore;
        _tide = playing ? Tide : 0;
        _garden = new PaintedGarden(new GardenSight(Light, .5));
        _water = [.. Enumerable.Range(0, 6).Select(i => Vines.Picture($"water_{Light}_{i}"))];
        foreach (var picture in _water) _lake.Add(picture);
        Add(_garden);
        Add(_lake);
        if (from is null || Motion.Reduced) return;
        _from = from;
        _risen = 0;
        Loaded += (_, _) =>
        {
            if (_risen == 0) new Animation { { Waits / 3500.0, 1, new Animation(v => { _risen = v; PlaceSun(); }, 0, 1, Easing.CubicOut) } }.Commit(this, "Rise", 16, 3500);
        };
    }

    /// <summary>The water is always in late light: gold until the evening, and then night.</summary>
    public static int Light => GardenSight.LightAt(DateTime.Now.TimeOfDay.TotalHours) < 3 ? 2 : 4;

    /// <summary>The color of words over it, and of the very top of its sky.</summary>
    public static Color Ink => Theme.LightAt(Light == 2 ? 12 : 22).SkyInk;
    public static Color Top => Theme.PaintedSky(Light).Top;

    protected override void Arrange()
    {
        this.SetLayoutBounds(_garden, new Rect(0, 0, Width, Height));
        this.SetLayoutBounds(_lake, new Rect(0, 0, Width, Height * 1.1));
        // The pictures are 430 by 424, with the shore 18.6 down. They reach past the bottom edge, so lifting never shows a gap.
        double wide = Math.Max(Width, 430 * Height / 932), scale = Height * (1 - _shore + Tide + .01) / (424 - 18.6);
        foreach (var picture in _water)
            _lake.SetLayoutBounds(picture, new Rect((Width - wide) / 2, Height * _shore - 18.6 * scale, wide, 424 * scale));
        PlaceSun();
    }

    private void PlaceSun()
    {
        if (Width <= 0) return;
        Point rest = new(Width / 2, Height * .36), start = _from ?? rest;
        _garden.Disc = new(start.X + (rest.X - start.X) * _risen, start.Y + (rest.Y - start.Y) * _risen);
        _garden.Refresh();
    }

    protected override void Move(double seconds)
    {
        _lake.TranslationY = Height * _tide * (1 - 2 * Swell.Breathed(seconds));
        var at = seconds / Moment % _water.Length;
        var now = Math.Min((int)at, _water.Length - 1);
        var next = (now + 1) % _water.Length;
        for (var i = 0; i < _water.Length; i++)
            // The later picture lies on top and fades in. From the last back to the first, it's the last that fades out.
            _water[i].Opacity = i == now ? (next > now ? 1 : 1 - (at - now)) : i == next ? (next > now ? at - now : 1) : 0;
    }
}
