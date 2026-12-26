using CravingForecast.Core;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The garden look's vines, from pictures the web app's painter made (tools/paint-phone.mjs). One crosses the screen and turns it like a page,
/// and one grows around a card as it arrives and then fades. The ocean look and phones that reduce movement have neither.
/// </summary>
internal static class Vines
{
    public static bool Grow => Theme.Look != SalusLook.Ocean && !Motion.Reduced;

    /// <summary>A picture nobody needs to hear about or tap.</summary>
    public static Image Picture(string name)
    {
        var picture = new Image { Source = name + ".webp", Aspect = Aspect.Fill, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(picture, false);
        return picture;
    }

    /// <summary>
    /// Turns from one sheet to the next, both already in <paramref name="stage"/>. The old one lies on top, and the vine takes it along to the left, or to the
    /// right when going back. Returns what ends it early. <paramref name="done"/> is called once, when the old sheet is out of sight.
    /// </summary>
    public static Action Turn(Grid stage, Sheet old, Sheet next, bool back, Action done)
    {
        double wide = stage.Width, tall = Math.Max(1000, stage.Height + 40), size = tall / 1000;
        var way = back ? -1 : 1;
        // Its stem runs down the middle of a strip 340 wide.
        var vine = new AbsoluteLayout { WidthRequest = 340 * size, HeightRequest = tall, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, InputTransparent = true, ZIndex = 3, SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
        AutomationProperties.SetExcludedWithChildren(vine, true);
        var shadow = new BoxView
        {
            Color = Colors.Transparent,
            Background = new LinearGradientBrush([new GradientStop(Theme.VineShadow.WithAlpha(.42f), 0), new GradientStop(Theme.VineShadow.WithAlpha(0), 1)], new Point(back ? 1 : 0, 0), new Point(back ? 0 : 1, 0))
        };
        Image behind = Picture("vine_behind"), front = Picture("vine");
        vine.Add(shadow);
        vine.SetLayoutBounds(shadow, new Rect(170 * size - (back ? 90 : 0), 0, 90, tall));
        foreach (var part in new[] { behind, front })
        {
            vine.Add(part);
            vine.SetLayoutBounds(part, new Rect(0, 0, 340 * size, tall));
        }
        old.ZIndex = 2;
        next.ZIndex = 1;
        old.InputTransparent = true;
        stage.Add(vine);

        double from = back ? -190 * size : wide + 190 * size, to = back ? wide + 190 * size : -190 * size, last = from, speed = 0;
        void At(double t)
        {
            var x = from + (to - from) * t;
            speed += (x - last - speed) * .3;
            last = x;
            var gone = Math.Clamp(back ? x / wide : 1 - x / wide, 0, 1);
            // The sheet is a window that slides, and what's on it slides back, so it's cut off along the stem.
            old.TranslationX = back ? Math.Clamp(x, 0, wide) : Math.Clamp(x - wide, -wide, 0);
            old.Ground.TranslationX = -old.TranslationX - way * 90 * gone;
            next.Ground.TranslationX = way * 110 * (1 - gone);
            vine.TranslationX = x - 170 * size;
            // The leaves fold back a little in the wind of their own movement.
            front.ScaleX = 1 - Math.Clamp(Math.Abs(speed) * .006, 0, .14);
            behind.ScaleX = 1 - Math.Clamp(Math.Abs(speed) * .009, 0, .2);
        }
        var over = false;
        void End()
        {
            if (over) return;
            over = true;
            stage.AbortAnimation("Turn");
            stage.Remove(vine);
            old.TranslationX = old.Ground.TranslationX = next.Ground.TranslationX = 0;
            old.InputTransparent = false;
            done();
        }
        At(0);
        new Animation(t => At(Motion.At(t)), 0, 1, Easing.CubicInOut).Commit(stage, "Turn", 16, 1150, finished: (_, _) => { if (!Motion.Holding) End(); });
        return End;
    }

    /// <summary>From the flower to the water nothing turns. The old sheet fades once the petals have gone, while the flower's heart rises as the sun.</summary>
    public static Action Melt(Grid stage, Sheet old, Sheet next, Action done)
    {
        old.ZIndex = 2;
        next.ZIndex = 1;
        old.InputTransparent = true;
        var over = false;
        void End()
        {
            if (over) return;
            over = true;
            stage.AbortAnimation("Melt");
            done();
        }
        new Animation { { .53, 1, new Animation(v => old.Opacity = v, 1, 0, Easing.SinInOut) } }.Commit(stage, "Melt", 16, PaintedSea.Waits + 800, finished: (_, _) => { if (!Motion.Holding) End(); });
        return End;
    }
}

internal static class Sheets
{
    /// <summary>
    /// The room beside what's on a sheet. The iPhone app is only ever upright, so nothing is at its sides, but it would count a sheet's own slide off the
    /// screen as room to leave there. A sideways Android phone can have its camera or buttons at one side.
    /// </summary>
    public static SafeAreaRegions Side => OperatingSystem.IsIOS() ? SafeAreaRegions.None : SafeAreaRegions.Container;
}

/// <summary>One screenful that can be turned like a page. Whatever is on it goes in <see cref="Ground"/>.</summary>
internal sealed class Sheet : Grid
{
    public Sheet(params View[] views)
    {
        SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None);
        IsClippedToBounds = true;
        Ground = new Grid { SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
        foreach (var view in views) Ground.Add(view);
        Add(Ground);
    }

    public Grid Ground { get; }
}

/// <summary>A card that grows into place: a vine runs around its edge both ways from a corner, then fades as the card settles. It can be tapped all along.</summary>
internal sealed class GrowIn : Grid
{
    private const double Room = 34;
    private static readonly int[] Kinds = [0, 1, 2, 1, 3, 0, 2, 4, 1, 0, 3];

    private readonly View _card;
    private bool _grown;

    public GrowIn(View card)
    {
        Add(_card = card);
        if (!Vines.Grow) return;
        card.Opacity = 0;
        SizeChanged += (_, _) => Start();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => End();
    }

    private void Start()
    {
        if (_grown || !IsLoaded || Width <= 0 || Height <= 0) return;
        _grown = true;
        double w = Width, h = Height;
        var vine = new AbsoluteLayout { Margin = -Room, InputTransparent = true, ZIndex = 3, SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
        AutomationProperties.SetExcludedWithChildren(vine, true);
        var outline = new Outline(w, h, Math.Min(28, h / 2));
        double end = outline.Length * .505, gap = Math.Max(21, end / 46);
        var stems = new Stems();
        var drawn = new GraphicsView { Drawable = stems, BackgroundColor = Colors.Transparent, ZIndex = 1 };
        vine.Add(drawn);
        vine.SetLayoutBounds(drawn, new Rect(0, 0, w + Room * 2, h + Room * 2));

        var leaves = new List<(Image View, double At)>();
        foreach (var way in new[] { 1, -1 })
        {
            (double X, double Y, double Angle) Along(double s)
            {
                Point a = outline.At(way * s), b = outline.At(way * (s + 1));
                double dx = b.X - a.X, dy = b.Y - a.Y, wander = 4 * Math.Sin(s / 19);
                return (a.X - dy * wander + Room, a.Y + dx * wander + Room, Math.Atan2(dy, dx) * 180 / Math.PI);
            }
            var points = new List<PointF>();
            for (var s = 0.0; s <= end; s += 5) { var (x, y, _) = Along(s); points.Add(new((float)x, (float)y)); }
            stems.Lines.Add(points);
            var i = 0;
            for (var s = 10.0; s < end; s += gap, i++)
            {
                var (x, y, angle) = Along(s);
                double tall = 29 + i * 13 % 11, wide = 15 + i * 7 % 5;
                Put($"leaf_{Kinds[(i + (way > 0 ? 4 : 0)) % Kinds.Length]}", new Rect(x - wide / 2, y - tall, wide, tall), angle + (i % 2 == 1 ? 49 : -49) + 90, 1, 0, s);
                if (i % 9 == 5) Put("blossom", new Rect(x - 11, y - 11, 22, 22), i * 20, .5, 2, s);
            }
        }
        void Put(string name, Rect place, double turn, double root, int order, double at)
        {
            var leaf = Vines.Picture(name);
            (leaf.AnchorY, leaf.Rotation, leaf.Scale, leaf.ZIndex) = (root, turn, 0, order);
            vine.Add(leaf);
            vine.SetLayoutBounds(leaf, place);
            leaves.Add((leaf, at));
        }
        Add(vine);

        new Animation(at =>
        {
            var t = Motion.At(at);
            var g = Math.Clamp(t * 2, 0, 1);
            g = g * g * (3 - 2 * g);
            if (stems.Grown < 1)
            {
                stems.Grown = g;
                drawn.Invalidate();
                foreach (var (view, s) in leaves)
                {
                    var open = Math.Clamp((g * 1.25 * end - s) / (end * .2), 0, 1);
                    view.Scale = 1 - Math.Pow(1 - open, 3) + Math.Sin(open * Math.PI) * .14;
                }
            }
            _card.Opacity = Math.Clamp((t - .17) / .25, 0, 1);
            vine.Opacity = 1 - Math.Clamp((t - .62) / .38, 0, 1);
        }).Commit(this, "Grow", 16, 3000, finished: (_, _) => { if (!Motion.Holding) End(); });
    }

    private void End()
    {
        this.AbortAnimation("Grow");
        _card.Opacity = 1;
        while (Count > 1) RemoveAt(1);
    }

    /// <summary>Points along the edge of a rounded box, clockwise from its bottom left corner.</summary>
    private sealed class Outline
    {
        private readonly (double Long, Func<double, Point> At)[] _parts;

        public Outline(double w, double h, double r)
        {
            const double turn = Math.PI / 2;
            Func<double, Point> Corner(double x, double y, double from) => u => new(x + r * Math.Cos(from + u / r), y + r * Math.Sin(from + u / r));
            _parts =
            [
                (h - 2 * r, u => new(0, h - r - u)), (r * turn, Corner(r, r, 2 * turn)),
                (w - 2 * r, u => new(r + u, 0)), (r * turn, Corner(w - r, r, 3 * turn)),
                (h - 2 * r, u => new(w, r + u)), (r * turn, Corner(w - r, h - r, 0)),
                (w - 2 * r, u => new(w - r - u, h)), (r * turn, Corner(r, h - r, turn))
            ];
            Length = _parts.Sum(p => p.Long);
        }

        public double Length { get; }

        public Point At(double s)
        {
            s = (s % Length + Length) % Length;
            foreach (var (along, at) in _parts)
            {
                if (s <= along) return at(s);
                s -= along;
            }
            return _parts[0].At(0);
        }
    }

    /// <summary>The two round stems: a dark edge, a green body and a thin line of light.</summary>
    private sealed class Stems : IDrawable
    {
        public List<List<PointF>> Lines { get; } = [];

        public double Grown { get; set; }

        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;
            foreach (var line in Lines)
            {
                var count = (int)(line.Count * Grown);
                if (count < 2) continue;
                var path = new PathF(line[0]);
                for (var i = 1; i < count; i++) path.LineTo(line[i]);
                foreach (var (size, aside, color) in new[] { (3.6f, 0f, Theme.VineEdge), (2.6f, -.18f, Theme.VineBody), (.72f, -.72f, Theme.VineLight) })
                {
                    canvas.SaveState();
                    canvas.Translate(aside, 0);
                    canvas.StrokeSize = size;
                    canvas.StrokeColor = color;
                    canvas.DrawPath(path);
                    canvas.RestoreState();
                }
            }
        }
    }
}
