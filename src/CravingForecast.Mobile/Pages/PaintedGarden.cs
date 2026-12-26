using CravingForecast.Core.Presentation;
using CravingForecast.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace CravingForecast.Mobile.Pages;

/// <summary>What the painted garden shows. The numbers move smoothly from one view to the next.</summary>
/// <param name="Light">How far along the five lights in <see cref="Theme.Painted"/>.</param>
/// <param name="X">Where the sun or moon is across, 0 to 1. On a sheet, in its units.</param>
/// <param name="Y">On a sheet, how high the sun or moon is.</param>
/// <param name="Sun">0 hides the sun and moon.</param>
/// <param name="Far">On a sheet, how high the hills behind start.</param>
/// <param name="Ridge">The top of a hill in front, left to right, as heights. Empty for none.</param>
internal sealed record GardenSight(double Light, double X, double Y = 0, double Sun = 1, double Far = 0, double Plants = 0, params double[] Ridge)
{
    public static GardenSight At(double hour, double along) => new(LightAt(hour), along);

    // Clock hours, on a 24+ scale after midnight, and the light at each. The jump at 8 PM is where the words on top turn from dark to light.
    private static readonly (double Hour, double Light)[] Clock = [(5, 0), (9, .8), (12, 1), (16.4, 2), (19.95, 2.3), (20, 3.5), (21, 4), (29, 4)];

    public static double LightAt(double hour)
    {
        if (hour < 5) hour += 24;
        var i = Math.Clamp(Array.FindIndex(Clock, c => c.Hour >= hour), 1, Clock.Length - 1);
        var (a, b) = (Clock[i - 1], Clock[i]);
        return a.Light + (b.Light - a.Light) * Math.Clamp((hour - a.Hour) / (b.Hour - a.Hour), 0, 1);
    }

    public double Night => Math.Clamp((Light - 3.1) / .9, 0, 1);

    public GardenSight Toward(GardenSight to, double t)
    {
        double Mix(double a, double b) => a + (b - a) * t;
        return new(Mix(Light, to.Light), Mix(X, to.X), Mix(Y, to.Y), Mix(Sun, to.Sun), Mix(Far, to.Far), Mix(Plants, to.Plants), [.. to.Ridge.Select((y, i) => i < Ridge.Length ? Mix(Ridge[i], y) : y)]);
    }
}

/// <summary>
/// The web app's painted garden, from pictures its own painter made (tools/paint-phone.mjs). There's one picture of the hills for each of five lights,
/// and the hours between are two of them blended. The sky, sun, moon and stars are drawn behind the hills, and whatever stands in front is drawn over them.
/// It fills whatever room it's given and asks for none.
/// </summary>
internal sealed class PaintedGarden : Microsoft.Maui.Controls.Layout
{
    /// <summary>The hills' picture is this big, and their far edge starts this far down it.</summary>
    private const double Wide = 1024, Tall = 936, Edge = 118;

    private readonly Image?[] _hills = new Image?[5], _meadow = new Image?[5];
    private readonly Image[] _young = [];
    private readonly GraphicsView _sky, _front;
    private readonly bool _soft;

    public PaintedGarden(GardenSight sight, bool soft = false, bool plants = false)
    {
        _soft = soft;
        Sight = sight;
        InputTransparent = true;
        IsClippedToBounds = true;
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None);
        AutomationProperties.SetExcludedWithChildren(this, true);
        _sky = new GraphicsView { Drawable = new Drawing(DrawSky), BackgroundColor = Colors.Transparent, ZIndex = 0 };
        _front = new GraphicsView { Drawable = new Drawing(DrawFront), BackgroundColor = Colors.Transparent, ZIndex = 30 };
        Add(_sky);
        Add(_front);
        if (!plants) return;
        _young = [Picture("young_left_day", 20), Picture("young_right_day", 20), Picture("young_left_night", 21), Picture("young_right_night", 21)];
        foreach (var plant in _young) (plant.AnchorX, plant.AnchorY) = (.5, 270 / 280.0);
    }

    public GardenSight Sight { get; private set; }

    /// <summary>How far down the hills start. Left out, a little above the middle.</summary>
    public double? Skyline { get; init; }

    public double Zoom { get; init; } = 1;

    /// <summary>How tall the picture is, when that isn't the height of its place. The rest is cut off.</summary>
    public double? Deep { get; init; }

    /// <summary>The picture is a sheet 400 wide standing on the bottom edge, as in <see cref="StoryArt"/>.</summary>
    public bool Sheet { get; init; }

    /// <summary>How far up from the bottom edge the sheet stands.</summary>
    public double Lift { get; set; }

    /// <summary>How far down the near hill is, when it isn't on a sheet.</summary>
    public double Ground { get; init; }

    /// <summary>The soil the picture fades into at its foot, over this many points at the bottom, and none if it's 0.</summary>
    public double Fade { get; init; }
    public Color Soil { get; set; } = Colors.Transparent;

    /// <summary>How far up from the bottom the young plants stand.</summary>
    public double Bed { get; init; } = 74;

    /// <summary>Where the sun or moon stands, when it doesn't follow the hour.</summary>
    public Point? Disc { get; set; }

    /// <summary>A path up the near hill, on the sheet.</summary>
    public PathF? Way { get; set; }

    /// <summary>Drawn over everything else.</summary>
    public Action<ICanvas, RectF, GardenSight>? Over { get; init; }

    /// <summary>Called with the color at the very top each time it changes, so whatever is above can match.</summary>
    public Action<Color>? TopChanged { get; set; }

    /// <summary>Moves to another view. The sun goes straight there while a finger is moving it, and only the light follows.</summary>
    public void Show(GardenSight sight, bool held = false)
    {
        this.AbortAnimation("Light");
        if (Motion.Reduced || !IsLoaded) { Set(sight); return; }
        var from = held ? Sight with { X = sight.X } : Sight;
        new Animation(t => Set(from.Toward(sight, t)), 0, 1, Easing.CubicOut).Commit(this, "Light", 16, 520);
    }

    private void Set(GardenSight sight)
    {
        var before = Sight.Light;
        Sight = sight;
        if (Width > 0) Place(Width, Deep ?? Height);
        _sky.Invalidate();
        _front.Invalidate();
        if (before != sight.Light) TopChanged?.Invoke(Theme.PaintedSky(sight.Light).Top);
    }

    /// <summary>Draws it again after <see cref="Soil"/>, <see cref="Lift"/>, <see cref="Way"/> or <see cref="Disc"/> changed.</summary>
    public void Refresh() => Set(Sight);

    protected override ILayoutManager CreateLayoutManager() => new Manager(this);

    private sealed class Manager(PaintedGarden garden) : ILayoutManager
    {
        public Size Measure(double width, double height)
        {
            foreach (var child in garden) child.Measure(width, height);
            return Size.Zero;
        }

        public Size ArrangeChildren(Rect bounds)
        {
            garden.Place(bounds.Width, garden.Deep ?? bounds.Height);
            return bounds.Size;
        }
    }

    // ---------- Where things are ----------

    private static double Unit(double width) => Math.Min(width, 560) / 400;
    private double SkylineIn(double width, double height) => Sheet ? height - Lift - Sight.Far * Unit(width) : Skyline ?? height * .44;
    private double GroundIn(double height) => Sheet ? height - Lift : Ground;

    private Image Picture(string name, int order, Geometry? cut = null)
    {
        var picture = new Image { Source = name + ".webp", Aspect = Aspect.Fill, ZIndex = order, Clip = cut };
        Add(picture);
        return picture;
    }

    private void Place(double width, double height)
    {
        ((IView)_sky).Arrange(new Rect(0, 0, width, height));
        ((IView)_front).Arrange(new Rect(0, 0, width, Math.Max(height, Height))); // the soil goes on down when the place is taller than the picture

        double skyline = SkylineIn(width, height), scale = Math.Max(width / Wide, (height - skyline) / 720) * Zoom;
        Blend(_hills, _soft ? "hills_soft_" : "hills_", 1, new Rect((width - Wide * scale) / 2, skyline - Edge * scale, Wide * scale, Tall * scale));

        if (Sight.Ridge.Length > 0)
        {
            var near = Math.Max(width / Wide, .62 * Unit(width));
            var top = Ridge(width, height).Min(p => p.Y) - 2;
            var place = new Rect((width - Wide * near) / 2, top, Wide * near, 640 * near);
            Blend(_meadow, "meadow_", 10, place, Outline(Grass(width, height), place));
        }

        for (var i = 0; i < _young.Length; i++)
        {
            var plant = _young[i];
            ((IView)plant).Arrange(new Rect(i % 2 == 0 ? 0 : width - 110, height - Lift - Bed - 280, 110, 280));
            plant.Scale = .42 + .58 * Math.Clamp(Sight.Light / 3, 0, 1);
            plant.TranslationX = (i % 2 == 0 ? -1 : 1) * 55 * (1 - plant.Scale); // stays at the picture's edge while it's small
            plant.Opacity = Sight.Plants * (i < 2 ? 1 : Sight.Night);
        }
    }

    /// <summary>Shows the two pictures nearest to this light, the brighter one solid and the later one over it.</summary>
    private void Blend(Image?[] pictures, string name, int order, Rect place, Geometry? cut = null)
    {
        var first = Math.Min((int)Sight.Light, pictures.Length - 1);
        var after = Sight.Light - first;
        for (var i = 0; i < pictures.Length; i++)
        {
            var shown = i == first || i == first + 1 && after > .01;
            if (!shown && pictures[i] is null) continue; // a light that's never been needed isn't loaded
            var picture = pictures[i] ??= Picture(name + i, order + i, cut);
            picture.IsVisible = shown;
            if (!shown) continue;
            picture.Opacity = i == first ? 1 : after;
            if (cut is not null) picture.Clip = cut; // before it's placed: on iPhone, cutting a picture moves it back to the corner
            ((IView)picture).Measure(place.Width, place.Height);
            ((IView)picture).Arrange(place);
        }
    }

    /// <summary>The near hill's edge as points across the whole width. Beside a sheet the ground carries on level.</summary>
    private Point[] Ridge(double width, double height)
    {
        double unit = Unit(width), left = Sheet ? (width - 400 * unit) / 2 : 0, across = Sheet ? 400 * unit : width, ground = GroundIn(height);
        double[] r = Sight.Ridge;
        return [.. Enumerable.Range(0, 121).Select(i =>
        {
            var x = i / 120.0 * width;
            var at = Math.Clamp((x - left) / across, 0, .99999) * (r.Length - 1);
            var n = (int)at;
            var f = at - n;
            double a = r[Math.Max(n - 1, 0)], b = r[n], c = r[n + 1], d = r[Math.Min(n + 2, r.Length - 1)];
            return new Point(x, ground - unit * (b + .5 * f * (c - a + f * (2 * a - 5 * b + 4 * c - d + f * (3 * (b - c) + d - a)))));
        })];
    }

    /// <summary>The same edge, uneven with grass.</summary>
    private Point[] Grass(double width, double height)
    {
        var ridge = Ridge(width, height);
        return [.. Enumerable.Range(0, 361).Select(i =>
        {
            var (a, b) = (ridge[i / 3], ridge[Math.Min(i / 3 + 1, 120)]);
            var blade = Math.Sin(i * 12.9898) * 43758.5453;
            return new Point(a.X + (b.X - a.X) * (i % 3) / 3, a.Y + (b.Y - a.Y) * (i % 3) / 3 + (blade - Math.Floor(blade)) * 3.4 - 1.7);
        })];
    }

    private static PathGeometry Outline(Point[] top, Rect place)
    {
        var line = new PolyLineSegment { Points = [.. top.Select(p => new Point(p.X - place.X, p.Y - place.Y)), new Point(place.Width, place.Height), new Point(0, place.Height)] };
        return new PathGeometry { Figures = [new PathFigure { StartPoint = new Point(0, top[0].Y - place.Y), IsClosed = true, Segments = [line] }] };
    }

    private (float X, float Y) SunIn(double width, double height)
    {
        if (Disc is { } disc) return ((float)disc.X, (float)disc.Y);
        if (Sheet) return ((float)((width - 400 * Unit(width)) / 2 + Sight.X * Unit(width)), (float)(height - Lift - Sight.Y * Unit(width)));
        var skyline = SkylineIn(width, height);
        var day = Math.Clamp(Sight.Light / 2.4, 0, 1);
        return ((float)Math.Clamp(24 + Sight.X * (width - 48), 34, Math.Max(34, width - 34)), (float)(skyline + 4 - 80 * Math.Sin((.08 + day * .84) * Math.PI)));
    }

    private (float X, float Y) MoonIn(double width, double height) =>
        Sheet || Disc is not null ? SunIn(width, height) : ((float)(width * .5 + Math.Min(width * .3, 300)), (float)(SkylineIn(width, height) - 62));

    // ---------- What's drawn ----------

    private sealed class Drawing(Action<ICanvas, RectF> draw) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.SaveState();
            canvas.Antialias = true;
            draw(canvas, area);
            canvas.RestoreState();
        }
    }

    /// <summary>Colors spread evenly from the top of a box to its foot.</summary>
    private static void Down(ICanvas canvas, RectF box, params Color[] colors)
    {
        canvas.SetFillPaint(new LinearGradientPaint([.. colors.Select((c, i) => new PaintGradientStop(i / (colors.Length - 1f), c))], new Point(0, 0), new Point(0, 1)), box);
        canvas.FillRectangle(box);
    }

    /// <summary>
    /// Light that falls off quickly and then slowly, as two plain glows. One gradient with more colors would do, but it closes the Android emulator that
    /// checks the app, whose software drawing can't take more than a few.
    /// </summary>
    private static void Glow(ICanvas canvas, float x, float y, float size, Color color, double strength)
    {
        void One(float r, double most, double half)
        {
            canvas.SetFillPaint(new RadialGradientPaint([new PaintGradientStop(0, color.WithAlpha((float)(strength * most))), new PaintGradientStop(.45f, color.WithAlpha((float)(strength * half))), new PaintGradientStop(1, color.WithAlpha(0))],
                new Point(.5, .5), .5), new RectF(x - r, y - r, r * 2, r * 2));
            canvas.FillCircle(x, y, r);
        }
        One(size, .4, .13);
        One(size * .45f, .55, .2);
    }

    private void DrawSky(ICanvas canvas, RectF area)
    {
        var (top, low, sun) = Theme.PaintedSky(Sight.Light);
        var night = (float)Sight.Night;
        var deep = (float)Math.Max(60, SkylineIn(area.Width, area.Height) * 1.12);
        canvas.Plain(low);
        canvas.FillRectangle(area);
        // Eased from top to foot in short plain steps, each drawn over the end of the last so no seam shows.
        const int steps = 12;
        Color At(int i) { var k = (float)i / steps; return Theme.Mix(top, low, k * k * (3 - 2 * k)); }
        for (var i = 0; i < steps; i++) Down(canvas, new RectF(0, deep * i / steps, area.Width, deep / steps + 1), At(i), At(i + 1));

        for (var i = 0; night > 0 && i < 90; i++)
        {
            double Random(double by) { var v = Math.Sin(i * by + 1.7) * 43758.5453; return v - Math.Floor(v); }
            var y = (float)Random(78.233) * deep * .92f;
            canvas.Plain(Theme.Moon.WithAlpha((float)((.25 + .7 * Random(39.425)) * night * (1 - .8 * y / deep))));
            canvas.FillCircle((float)Random(12.9898) * area.Width, y, (float)(.5 + .7 * Random(93.989)));
        }

        var shown = (float)Sight.Sun;
        if (night > 0)
        {
            var (x, at) = MoonIn(area.Width, area.Height);
            Glow(canvas, x, at, 210, Theme.Moon, .34 * night * shown);
            canvas.Plain(Theme.Mix(low, Theme.Moon, .9f).WithAlpha(night * shown));
            canvas.FillCircle(x, at, 23);
            foreach (var (dx, dy, size) in new[] { (-7f, -5f, 13f), (5, 4, 15), (-3, 9, 9), (9, -9, 8) }) // its gray plains, without edges
            {
                canvas.SetFillPaint(new RadialGradientPaint([new PaintGradientStop(0, low.WithAlpha(.2f * night * shown)), new PaintGradientStop(1, low.WithAlpha(0))], new Point(.5, .5), .5),
                    new RectF(x + dx - size, at + dy - size, size * 2, size * 2));
                canvas.FillCircle(x + dx, at + dy, size);
            }
        }
        if (night >= 1) return;
        var (sunX, sunY) = SunIn(area.Width, area.Height);
        Glow(canvas, sunX, sunY, 230, sun, .62 * (1 - night) * shown);
        canvas.Plain(Theme.Mix(Theme.SunDisc, sun, Sight.Light > 2.4f ? .45f : .15f).WithAlpha((1 - night) * shown));
        canvas.FillCircle(sunX, sunY, 27);
    }

    private void DrawFront(ICanvas canvas, RectF whole)
    {
        var area = Deep is { } deep ? new RectF(0, 0, whole.Width, (float)deep) : whole;
        var (_, low, sun) = Theme.PaintedSky(Sight.Light);
        var night = Sight.Night;
        var (x, y) = night > .5 ? MoonIn(area.Width, area.Height) : SunIn(area.Width, area.Height);
        if (Sight.Ridge.Length > 0) Shape(Ridge(area.Width, area.Height));
        // The sun warms the land under it.
        Glow(canvas, x, y, Math.Max(area.Width * .8f, 260), sun, .26 * (1 - night) * Sight.Sun);

        if (Fade > 0)
        {
            var foot = (float)(Fade + Lift);
            var solid = (float)Math.Round(area.Height - foot * .1f);
            Down(canvas, new RectF(0, area.Height - foot, area.Width, foot * .9f), Soil.WithAlpha(0), Soil.WithAlpha(.74f), Soil);
            canvas.Plain(Soil);
            canvas.FillRectangle(0, solid - 1, area.Width, whole.Height - solid + 2);
        }
        Over?.Invoke(canvas, area, Sight);

        // The near hill is brighter where it faces the sun or moon, and hazy along its top.
        void Shape(Point[] ridge)
        {
            var grass = Grass(area.Width, area.Height);
            var hill = Under(area.Height);
            var stops = Enumerable.Range(0, 31).Select(i =>
            {
                var (a, p, b) = (ridge[Math.Max(i * 4 - 2, 0)], ridge[i * 4], ridge[Math.Min(i * 4 + 2, 120)]);
                double nx = b.Y - a.Y, ny = -(b.X - a.X), lx = x - p.X, ly = y - 60 - p.Y;
                var lit = Math.Max(0, (nx * lx + ny * ly) / (Math.Sqrt(nx * nx + ny * ny) * Math.Sqrt(lx * lx + ly * ly) + .001));
                return new PaintGradientStop(i / 30f, lit < .62 ? Theme.Shade.WithAlpha((float)((.62 - lit) * .75)) : Theme.Mix(sun, Theme.Moon, (float)night).WithAlpha((float)((lit - .62) * (night > .5 ? .1 : .34))));
            }).ToArray();
            canvas.SetFillPaint(new LinearGradientPaint(stops, new Point(0, 0), new Point(1, 0)), new RectF(0, 0, area.Width, area.Height));
            canvas.FillPath(hill);

            // Each band starts at the top and reaches a little deeper than the one before, so the haze thins without lines.
            canvas.Plain(low.WithAlpha((float)(.05 * (1 - night * .5))));
            for (var depth = 5; depth <= 65; depth += 6) canvas.FillPath(Under(depth, level: false));

            if (Way is null) return;
            var unit = (float)Unit(area.Width);
            canvas.SaveState();
            canvas.Translate((area.Width - 400 * unit) / 2, area.Height - (float)Lift - 120 * unit);
            canvas.Scale(unit, unit * (float)Low);
            canvas.Translate(0, -(float)StoryArt.Ground);
            canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Theme.RailHigh.WithAlpha(.34f)), new PaintGradientStop(.6f, Theme.RailHigh.WithAlpha(.3f)), new PaintGradientStop(1, Theme.RailHigh.WithAlpha(0))], new Point(0, 0), new Point(0, 1)), new RectF(120, 160, 200, 185));
            canvas.FillPath(Way);
            canvas.RestoreState();

            // The hill from its grassy top down to a level, or down to a depth all along it.
            PathF Under(float to, bool level = true)
            {
                var path = new PathF((float)grass[0].X, (float)grass[0].Y);
                foreach (var p in grass) path.LineTo((float)p.X, (float)p.Y);
                if (level) { path.LineTo(area.Width, to); path.LineTo(0, to); }
                else for (var i = grass.Length - 1; i >= 0; i--) path.LineTo((float)grass[i].X, (float)grass[i].Y + to);
                path.Close();
                return path;
            }
        }
    }

    // ---------- The weekly story ----------

    /// <summary>Painted hills look right a little lower than drawn ones, as in the web app's StoryGarden.</summary>
    private const double Low = .8;

    /// <summary>What a slide of the weekly story shows. A slide without a sun leaves it where it was, out of sight.</summary>
    public static GardenSight Of(StoryArt art, GardenSight? before = null)
    {
        static double Up(double y) => StoryArt.Height - StoryArt.Ground + (StoryArt.Ground - y) * Low;
        return new(GardenSight.LightAt(art.Hour), art.Light?.X ?? before?.X ?? 200, art.Light is { } sun ? Up(sun.Y) : before?.Y ?? 200, art.Light is null ? 0 : 1, Up(art.FarTop), art.Plants.Count > 0 ? 1 : 0, [.. art.Ridge.Select(Up)]);
    }
}
