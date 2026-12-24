using System.Numerics;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The day as hills, with the sun on the hour being looked at. The shapes come from <see cref="DayLandscape"/>, which the web app draws too.
/// Plants follow the clock only, never what someone did. The land fills the bottom 300; anything above it is sky.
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
        void Fade(PathF shape, float top, float bottom, Color from, Color to)
        {
            canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, from), new PaintGradientStop(1, to)], new Point(0, 0), new Point(0, 1)), new RectF(0, top, width, bottom - top));
            canvas.FillPath(shape);
        }
        void Fill(PathF shape, Color color)
        {
            canvas.FillColor = color;
            canvas.FillPath(shape);
        }
        void Line(PathF shape, Color color, double opacity, float thickness = 1)
        {
            canvas.StrokeColor = color.WithAlpha((float)opacity);
            canvas.StrokeSize = thickness;
            canvas.DrawPath(shape);
        }

        canvas.FillColor = light.Sky;
        canvas.FillRectangle(0, -above, width, height + above);

        Fill(Wide(DayLandscape.Closed(DayLandscape.FarHill)), light.FarHill.WithAlpha(.5f));
        Fill(Wide(DayLandscape.Closed(DayLandscape.BackHill)), light.FarHill);
        for (var i = 0; i < 4; i++) Line(Wide(DayLandscape.BackHill, 8 + i * 9), light.SkyInk, .16 - i * .033);
        Fade(Box(0, 110, width, 110), 110, 220, light.Sky.WithAlpha(0), light.Sky.WithAlpha(.5f));

        Sun(canvas, light, (float)land.Curve.Along(Hour) * width, (float)land.Y(Hour) - 16);

        var hill = Wide(DayLandscape.Closed(land.Ridge));
        Fade(hill, 65, 165, light.HillHigh, light.HillLow);
        for (var i = 0; i < 9; i++) Line(Wide(land.Ridge, 8 + i * 11), light.Contour, .42 - i * .037);
        Fade(hill, 165, 250, Theme.Shade.WithAlpha(0), Theme.Shade.WithAlpha(.34f));

        var roomy = width >= 768;
        foreach (var (x, _) in DayLandscape.Trees.Where(t => roomy || !t.Roomy))
            Fill(Shape(DayLandscape.TreeShape, Matrix3x2.CreateTranslation((float)x * width - 30, height * .69f - 38)), Theme.Shade.WithAlpha(.42f));

        var plants = DayLandscape.Plants.Where(p => roomy || !p.Roomy).ToList();
        foreach (var p in plants)
        {
            var open = land.Opened(Hour, p.X);
            DrawPlant(canvas, light, p, (float)p.X * width, (float)DayLandscape.Ground(p.X) + 9, (float)(.66 * (.3 + .7 * open)), open >= .55);
        }

        Fill(Wide(DayLandscape.Closed(DayLandscape.FrontHill)), light.Soil);
        Line(Wide(DayLandscape.FrontHill, 17), Theme.SoilLine, .3);
        Line(Wide(DayLandscape.FrontHill, 24), Theme.SoilShade, .2, 5);
        Line(Wide(DayLandscape.FrontHill, 41), Theme.SoilLine, .2);
        Line(Wide(DayLandscape.FrontHill), light.Plant1, 1, 9);
        canvas.StrokeLineCap = LineCap.Butt;
        canvas.StrokeDashPattern = [1.4f, 3.6f, .7f, 5];
        Line(Wide(DayLandscape.FrontHill, -3.5f), Theme.Sunlit, .5, 1.4f);
        canvas.StrokeDashPattern = null;
        canvas.StrokeLineCap = LineCap.Round;

        foreach (var p in plants.Where(p => p.Stem.Length > 0))
            Line(Shape(DayLandscape.RootShape, Matrix3x2.CreateTranslation((float)p.X * width, (float)DayLandscape.Ground(p.X) + 8)), Theme.Root, .45, 2);
        canvas.RestoreState();
    }

    private static void Sun(ICanvas canvas, Light light, float x, float y)
    {
        const float glow = 205;
        canvas.SetFillPaint(new RadialGradientPaint(
            [new PaintGradientStop(0, light.Sun.WithAlpha(.46f)), new PaintGradientStop(.5f, light.Sun.WithAlpha(.15f)), new PaintGradientStop(1, light.Sun.WithAlpha(0))],
            new Point(.5, .5), .5), new RectF(x - glow, y - glow, glow * 2, glow * 2));
        canvas.FillCircle(x, y, glow);
        canvas.FillColor = light.Sun.WithAlpha(.28f);
        canvas.FillCircle(x, y, 30);
        canvas.FillColor = light.Sun;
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
        canvas.FillColor = green;
        canvas.FillPath(Shape(p.Leaves, place));
        if (p.Lit.Length > 0)
        {
            canvas.FillColor = Theme.Sunlit.WithAlpha(.26f);
            canvas.FillPath(Shape(p.Lit, place));
        }
        if (p.Head.Length == 0 || !blooming) return;
        var head = Shape(p.Head, place);
        canvas.FillColor = light.Bloom;
        canvas.FillPath(head);
        canvas.StrokeColor = Theme.Ink.WithAlpha(.28f);
        canvas.StrokeSize = .8f * size;
        canvas.DrawPath(head);
        canvas.FillColor = Theme.BloomHeart;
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
