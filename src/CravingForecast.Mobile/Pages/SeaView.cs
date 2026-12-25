using System.Diagnostics;
using CravingForecast.Core;
using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The breathing wave: the water lifts for four seconds and settles for four. Each wave is drawn once and then only moved,
/// which keeps it smooth. It holds still when paused or when the phone reduces movement.
/// </summary>
internal sealed class SeaView : AbsoluteLayout
{
    private const double Below = 40; // the waves reach past the bottom edge, so lifting never shows a gap

    private static readonly (double Left, Plant Plant)[] GardenReeds = Grown(SalusLook.Garden), DuneReeds = Grown(SalusLook.Ocean);

    private static (double Left, Plant Plant)[] Grown(SalusLook look) =>
    [
        (.07, Plant.Draw(.1, PlantKind.Grass, 120, 1, look: look)), (.16, Plant.Draw(.25, PlantKind.Grass, 84, 2, look: look)),
        (.84, Plant.Draw(.4, PlantKind.Grass, 96, 1, look: look)), (.93, Plant.Draw(.55, PlantKind.Flower, 66, 2, look: look))
    ];

    private readonly Stopwatch _clock = new();
    private readonly GraphicsView _sky = Layer(new Sky());
    private readonly GraphicsView _reeds = Layer(new ReedBed());
    private readonly (Swell Swell, GraphicsView View)[] _swells =
    [
        (Swell.Back, Layer(new Water(Swell.Back, Theme.Wave1))),
        (Swell.Middle, Layer(new Water(Swell.Middle, Theme.Wave2))),
        (Swell.Front, Layer(new Water(Swell.Front, Theme.Wave3, Theme.WaveDeep)))
    ];

    public SeaView(bool playing)
    {
        IsClippedToBounds = true;
        InputTransparent = true;
        Children.Add(_sky);
        Children.Add(_swells[0].View);
        Children.Add(_reeds); // the water in front hides their roots
        Children.Add(_swells[1].View);
        Children.Add(_swells[2].View);
        SizeChanged += (_, _) => Arrange();
        // Nothing can move before it's on screen.
        Loaded += (_, _) => Playing = playing;
        Unloaded += (_, _) => Playing = false;
    }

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
                new Animation(_ => Move()).Commit(this, "Breathe", 16, 1000, repeat: () => _clock.IsRunning);
            }
            else
            {
                _clock.Stop();
                this.AbortAnimation("Breathe");
            }
        }
    }

    private static GraphicsView Layer(IDrawable drawing)
    {
        var layer = new GraphicsView { Drawable = drawing, BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(layer, false);
        return layer;
    }

    private void Arrange()
    {
        if (Width <= 0 || Height <= 0) return;
        this.SetLayoutBounds(_sky, new Rect(0, 0, Width, Height));
        this.SetLayoutBounds(_reeds, new Rect(0, Height * Swell.Middle.Top - 98, Width, 160));
        foreach (var (swell, view) in _swells)
            this.SetLayoutBounds(view, new Rect(0, Height * swell.Top, Width + swell.Length, Height * (1 - swell.Top) + Below));
        Move();
    }

    private void Move()
    {
        var seconds = _clock.Elapsed.TotalSeconds;
        foreach (var (swell, view) in _swells)
        {
            var (left, up) = swell.At(seconds);
            view.TranslationX = -left;
            view.TranslationY = -up;
        }
        _reeds.TranslationY = -Swell.Middle.At(seconds).Up;
        Moved?.Invoke(seconds);
    }

    internal sealed class Sky : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.FillColor = Theme.WaveSky;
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
            foreach (var (left, plant) in Theme.Look == SalusLook.Ocean ? DuneReeds : GardenReeds) LandscapeDrawing.DrawPlant(canvas, Theme.LightAt(12), plant, (float)left * area.Width, area.Height, 1, true);
        }
    }

    internal sealed class Water(Swell swell, Color color, Color? deep = null) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            var crest = swell.Crest(area.Width);
            canvas.FillColor = color;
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
