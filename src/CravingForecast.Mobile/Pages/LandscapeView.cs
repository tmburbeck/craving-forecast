using System.Numerics;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The day in the ocean look: the hills are swells, a boat sits on the hour, and the sun crosses the sky above them. The shapes come from
/// <see cref="DayLandscape"/> and <see cref="Shore"/>, which the web app draws too. Plants follow the clock only, never what someone did.
/// The land fills the bottom 300; anything above it is sky. The garden look has <see cref="PaintedGarden"/> instead.
/// </summary>
internal sealed class LandscapeView : GraphicsView
{
    private readonly LandscapeDrawing _drawing;

    public LandscapeView(ForecastDto forecast, double hour)
    {
        HeightRequest = DayLandscape.Height;
        InputTransparent = true;
        Drawable = _drawing = new LandscapeDrawing(new DayLandscape(forecast)) { Hour = hour };
    }

    public void Look(double hour)
    {
        _drawing.Hour = hour;
        Invalidate();
    }
}

internal sealed class LandscapeDrawing(DayLandscape land) : IDrawable
{
    // Reading a path from text is slow enough to notice while someone looks through their day, so keep the ones that don't change.
    private readonly Dictionary<(string Path, float Down), PathF> _wide = [];
    private float _wideFor;
    private string[]? _water;

    public double Hour { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.Translate(area.X, area.Bottom - (float)DayLandscape.Height);
        canvas.Antialias = true;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;
        var light = Theme.LightAt(Hour);
        float width = area.Width, height = (float)DayLandscape.Height, above = Math.Max(0, area.Height - height);
        if (width != _wideFor) { _wide.Clear(); _wideFor = width; }

        // Lines keep their thickness because only the shapes stretch, not the canvas.
        PathF Wide(string path, float down = 0)
        {
            if (!_wide.TryGetValue((path, down), out var shape))
                _wide[(path, down)] = shape = Shape(path, Matrix3x2.CreateScale(width / (float)DayLandscape.Width, 1) * Matrix3x2.CreateTranslation(0, down));
            return shape;
        }
        void Fade(PathF shape, float top, float bottom, Color from, Color to, params PaintGradientStop[] between)
        {
            canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, from), .. between, new PaintGradientStop(1, to)], new Point(0, 0), new Point(0, 1)), new RectF(0, top, width, bottom - top));
            canvas.FillPath(shape);
        }
        void Fill(PathF shape, Color color)
        {
            canvas.Plain(color);
            canvas.FillPath(shape);
        }
        void Line(PathF shape, Color color, double opacity, float thickness = 1)
        {
            canvas.StrokeColor = color.WithAlpha((float)opacity);
            canvas.StrokeSize = thickness;
            canvas.DrawPath(shape);
        }

        canvas.Plain(light.Sky);
        canvas.FillRectangle(0, -above, width, height + above);

        var roomy = width >= 768;
        Sea();
        canvas.RestoreState();

        void Plants(float down)
        {
            foreach (var p in DayLandscape.PlantsOf(Theme.Look).Where(p => roomy || !p.Roomy))
            {
                var open = land.Opened(Hour, p.X);
                DrawPlant(canvas, light, p, (float)p.X * width, (float)DayLandscape.Ground(p.X) + down, (float)(.66 * (.3 + .7 * open)), open >= .55);
            }
        }

        void Sea()
        {
            const float horizon = (float)Shore.Horizon;
            var along = land.Curve.Along(Hour);
            var x = (float)along * width;
            var time = DayLandscape.LightAt(Hour);
            Sun(canvas, light, x, (float)Shore.SunY(along));
            if (time != DayLight.Night) Line(Shape(Shore.Gulls, Matrix3x2.CreateTranslation(width * .7f, 63)), light.SkyInk, .55, 1.4f);

            var head = Matrix3x2.CreateTranslation(width * .13f - 60, horizon - 69);
            if (time is DayLight.Night or DayLight.Dusk)
            {
                canvas.Plain(Theme.Sunlit.WithAlpha(time == DayLight.Night ? .22f : .3f));
                canvas.FillCircle(width * .13f - 4, horizon - 57.5f, 17);
            }
            Fill(Shape(Shore.Headland, head), light.Rock);
            Fill(Shape(Shore.Tower, head), light.Foam);
            Fill(Shape(Shore.Band, head), light.Bloom);
            Fill(Shape(Shore.Lamp, head), Theme.Sunlit);
            Line(Shape(Shore.Lamp, head), Theme.Shade, 1, .6f);
            Fill(Shape(Shore.Roof, head), light.Bloom);

            Fade(Box(0, horizon, width, height - horizon), horizon, 210, light.FarHill, light.HillHigh);
            canvas.StrokeLineCap = LineCap.Butt;
            for (var i = 0; i < 5; i++)
            {
                canvas.StrokeDashPattern = [60 + i * 34, 26 + i * 8, 18 + i * 9, 40 + i * 6];
                Line(Shape("M0 0H1000", Matrix3x2.CreateScale(width / 1000, 1) * Matrix3x2.CreateTranslation(0, horizon + 5 + i * (6 + i))), light.Contour, .6 - i * .07);
            }
            canvas.StrokeDashPattern = null;
            canvas.StrokeLineCap = LineCap.Round;
            Line(Shape("M-17 3H17M-22 9H9M13 9H24M-13 15H20M-26 22H-6M0 22H15M-10 29H10M-4 37H15", Matrix3x2.CreateTranslation(x, horizon)), light.Sun, .55, 2);

            // It floats at 20,38 of its own 40 by 42 sheet, and leans around that point.
            var boat = Matrix3x2.CreateScale(40 / 44f) * Matrix3x2.CreateRotation((float)(Shore.Lean(land, Hour) * Math.PI / 180), new Vector2(20, 37.8f))
                * Matrix3x2.CreateTranslation(x - 20, (float)Shore.Y(land, Hour) + 2 - 37);
            Line(Shape(Shore.Mast, boat), Theme.Shade, 1, 1.3f);
            foreach (var (sail, color) in new[] { (Shore.MainSail, light.Foam), (Shore.Jib, Theme.Sunlit) })
            {
                Fill(Shape(sail, boat), color);
                Line(Shape(sail, boat), Theme.Shade, .3, .7f);
            }
            Fill(Shape(Shore.Hull, boat), light.Bloom);

            _water ??= [.. Enumerable.Range(0, 8).Select(row => Shore.Water(land, row))];
            Fade(Wide(DayLandscape.Closed(_water[0])), 95, 235, light.HillHigh, light.HillHigh, new PaintGradientStop(.55f, light.HillLow));
            for (var i = 1; i < _water.Length; i++) Line(Wide(_water[i]), light.Contour, .62 - i * .05);
            Line(Wide(_water[0]), light.Foam, 1, 2.6f);

            var sand = DayLandscape.Closed(Shore.Foam);
            Fill(Wide(sand, -7), light.Foam.WithAlpha(.55f));
            Fill(Wide(sand), light.Soil);
            Line(Wide(Shore.Foam, 7), light.SoilShade, .13, 13);
            Line(Wide(Shore.Foam), light.Foam, 1, 5);
            Line(Wide(Shore.Tide, 7), light.Foam, .6, 1.6f);
            Line(Wide(Shore.Tide, 30), light.SoilLine, .5);
            Plants(15);

            foreach (var (p, i) in DayLandscape.Plants.Where(p => p.Stem.Length > 0).Select((p, i) => (p, i)).Where(t => roomy || !t.p.Roomy))
                Line(Shape(Shore.Finds[i % 3], Matrix3x2.CreateScale(.9f) * Matrix3x2.CreateRotation((float)((i * 47 % 60 - 30) * Math.PI / 180), new Vector2(0, 6))
                    * Matrix3x2.CreateTranslation((float)(p.X + .022) * width, (float)DayLandscape.Ground(p.X) + 17 + i % 2 * 5)), light.Root, .8, 1.5f);
        }
    }

    private static void Sun(ICanvas canvas, Light light, float x, float y)
    {
        const float glow = 205;
        canvas.SetFillPaint(new RadialGradientPaint(
            [new PaintGradientStop(0, light.Sun.WithAlpha(.46f)), new PaintGradientStop(.5f, light.Sun.WithAlpha(.15f)), new PaintGradientStop(1, light.Sun.WithAlpha(0))],
            new Point(.5, .5), .5), new RectF(x - glow, y - glow, glow * 2, glow * 2));
        canvas.FillCircle(x, y, glow);
        canvas.Plain(light.Sun.WithAlpha(.28f));
        canvas.FillCircle(x, y, 30);
        canvas.Plain(light.Sun);
        canvas.FillCircle(x, y, 17);
    }

    /// <summary>One plant rooted at a point. Its flower shows once it's <paramref name="blooming"/>.</summary>
    internal static void DrawPlant(ICanvas canvas, Light light, Plant p, float x, float y, float size, bool blooming)
    {
        var place = Matrix3x2.CreateScale(size) * Matrix3x2.CreateTranslation(x, y);
        var green = p.Shade == 1 ? light.Plant1 : light.Plant2;

        if (p.Stem.Length > 0)
        {
            canvas.StrokeColor = green;
            canvas.StrokeSize = 3 * size;
            canvas.DrawPath(Shape(p.Stem, place));
        }
        canvas.Plain(green);
        canvas.FillPath(Shape(p.Leaves, place));
        if (p.Lit.Length > 0)
        {
            canvas.Plain(Theme.Sunlit.WithAlpha(.26f));
            canvas.FillPath(Shape(p.Lit, place));
        }
        if (p.Head.Length == 0 || !blooming) return;
        var head = Shape(p.Head, place);
        canvas.Plain(light.Bloom);
        canvas.FillPath(head);
        canvas.StrokeColor = Theme.Ink.WithAlpha(.28f);
        canvas.StrokeSize = .8f * size;
        canvas.DrawPath(head);
        canvas.Plain(Theme.BloomHeart);
        canvas.FillCircle(x, y - (float)p.Height * size, 4.5f * size);
    }

    internal static PathF Shape(string path, Matrix3x2 place)
    {
        var shape = PathBuilder.Build(path);
        shape.Transform(place);
        return shape;
    }

    private static PathF Box(float x, float y, float width, float height)
    {
        var box = new PathF();
        box.AppendRectangle(x, y, width, height);
        return box;
    }
}

/// <summary>A small picture of a look, for choosing between them.</summary>
internal sealed class LookDrawing(SalusLook look) : IDrawable
{
    private readonly LandscapeDrawing _land = new(new DayLandscape(DayLandscape.Example)) { Hour = 13.5 };

    public void Draw(ICanvas canvas, RectF area) => Theme.Draw(look, () =>
    {
        const float scale = .62f;
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.Translate(area.X, area.Y);
        canvas.Scale(scale, scale);
        _land.Draw(canvas, new RectF(0, 0, area.Width / scale, (area.Height + 34) / scale)); // the soil runs on below the edge
        canvas.RestoreState();
    });
}

internal static class CanvasExtensions
{
    /// <summary>Fills what comes next with one color. Setting FillColor isn't enough: on Android the last gradient would stay in use.</summary>
    public static void Plain(this ICanvas canvas, Color color) => canvas.SetFillPaint(new SolidPaint(color), RectF.Zero);
}
