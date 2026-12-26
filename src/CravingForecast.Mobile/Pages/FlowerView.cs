using System.Diagnostics;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// A bud at level 0 that is fully open at 10. It springs to each new level, sways a little, then holds still.
/// The ocean look's flower, the same as craving-flower in the web app's garden.js. The garden's is <see cref="PaintedFlower"/>.
/// </summary>
internal sealed class FlowerView : GraphicsView
{
    private readonly FlowerDrawing _drawing;
    private readonly Stopwatch _clock = new();
    private int _level;
    private double _speed, _last;

    public FlowerView(int level)
    {
        _level = level;
        BackgroundColor = Colors.Transparent;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
        Drawable = _drawing = new FlowerDrawing { Size = level };
        Unloaded += (_, _) => this.AbortAnimation("Open");
    }

    public void Open(int level)
    {
        _level = level;
        if (Motion.Reduced || !IsLoaded) { Rest(); return; }
        _clock.Restart();
        _last = 0;
        if (!this.AnimationIsRunning("Open"))
            new Animation(_ => Step()).Commit(this, "Open", 16, 1000, repeat: () => _clock.IsRunning);
    }

    private void Step()
    {
        const double lasts = 3;
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _last, 0, .04);
        _last = now;
        _speed += ((_level - _drawing.Size) * 90 - _speed * 11) * dt;
        _drawing.Size += _speed * dt;
        if (now >= lasts)
        {
            _clock.Stop();
            this.AbortAnimation("Open");
            Rest();
            return;
        }
        _drawing.Sway = 2 * Math.Sin(now / .7) * Math.Min(1, (lasts - now) / 1.5);
        Invalidate();
    }

    private void Rest()
    {
        _drawing.Size = _level;
        _drawing.Sway = _speed = 0;
        Invalidate();
    }
}

internal sealed class FlowerDrawing : IDrawable
{
    private const float Middle = -38;

    private static readonly PathF
        Stem = PathBuilder.Build("M4 122C-6 70 8 30 0 -38"),
        LeftLeaf = PathBuilder.Build("M2 84C-14 48 -44 42 -66 52C-50 80 -24 92 2 84Z"),
        RightLeaf = PathBuilder.Build("M2 72C14 42 40 36 60 44C48 70 26 80 2 72Z"),
        Ribs = PathBuilder.Build("M2 84C-20 72 -44 60 -62 54M-14 74L-20 60M-28 67L-36 55M-16 73L-30 74M-32 65L-46 64M2 72C20 62 40 52 56 46M18 63L22 51M32 56L40 46M20 62L34 62");

    /// <summary>0 to 10. It can pass 10 a little while it springs.</summary>
    public double Size { get; set; }

    /// <summary>Degrees it leans to one side.</summary>
    public double Sway { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        canvas.Antialias = true;
        canvas.StrokeLineCap = LineCap.Round;
        var scale = Math.Min(area.Width / 342, area.Height / 290);
        canvas.Translate(area.Center.X, area.Center.Y + 20 * scale);
        canvas.Scale(scale, scale);

        var full = Math.Clamp(Size / 10, 0, 1.04);
        var open = Math.Min(1, .06 + full * 1.1);
        var spread = 9 + 36 * open; // eight petals: folded together as a bud, evenly round the center when open
        double Angle(int i, double off) => -90 + (i - 3.5) * spread + off * open + Sway;
        var (deep, main, tip) = Colors(full);

        canvas.StrokeColor = Theme.Stem;
        canvas.StrokeSize = 6;
        canvas.DrawPath(Stem);
        canvas.Plain(Theme.Leaf1);
        canvas.FillPath(LeftLeaf);
        canvas.Plain(Theme.Leaf2);
        canvas.FillPath(RightLeaf);
        canvas.StrokeColor = Theme.Sunlit.WithAlpha(.45f);
        canvas.StrokeSize = 1.2f;
        canvas.DrawPath(Ribs);

        PathF back = new(), front = new(), veins = new();
        var length = 52 + full * 68;
        for (var i = 0; i < 8; i++)
        {
            Petal(back, 48 + full * 62, 12 + full * 13, Angle(i, 22.5));
            Petal(front, length, 13 + full * 15, Angle(i, 0));
            foreach (var k in new[] { -7, 0, 7 })
            {
                veins.MoveTo(At(length * .2, 0, Angle(i, 0)));
                veins.QuadTo(At(length * .5, 0, Angle(i, 0) + k), At(length * (k == 0 ? .86 : .74), 0, Angle(i, 0) + k * .55));
            }
        }
        canvas.Plain(deep);
        canvas.FillPath(back);
        canvas.StrokeColor = Theme.Ink.WithAlpha(.35f);
        canvas.StrokeSize = 1;
        canvas.DrawPath(back);
        const float glow = 122;
        canvas.SetFillPaint(new RadialGradientPaint([new PaintGradientStop(.08f, deep), new PaintGradientStop(.55f, main), new PaintGradientStop(1, tip)], new Point(.5, .5), .5),
            new RectF(-glow, Middle - glow, glow * 2, glow * 2));
        canvas.FillPath(front);
        canvas.StrokeColor = deep;
        canvas.StrokeSize = 1.4f;
        canvas.DrawPath(front);
        canvas.StrokeColor = deep.WithAlpha(.6f);
        canvas.StrokeSize = 1;
        canvas.DrawPath(veins);

        canvas.Plain(Theme.FlowerHeart);
        canvas.FillCircle(0, Middle, (float)full * 21);
        if (full > .25)
        {
            canvas.Plain(Theme.Pollen);
            var turned = 0;
            foreach (var (count, reach, dot) in new[] { (14, 1.02, 2.3), (9, .62, 1.9), (4, .26, 1.7) })
            {
                for (var i = 0; i < count; i++) canvas.FillCircle(At(full * 21 * reach, 0, 360.0 * i / count + turned), (float)(dot * (.4 + full * .6)));
                turned += 57;
            }
        }
        canvas.RestoreState();
    }

    /// <summary>It turns brown between ochre and fig, because a straight blend looks salmon.</summary>
    private static (Color Deep, Color Main, Color Tip) Colors(double full)
    {
        double first = Math.Min(1, full * 2), second = Math.Clamp(full * 4 - 2, 0, 1), third = Math.Clamp(full * 4 - 3, 0, 1);
        Color Mix(Color bud, Color half, Color late, Color bloom) => Blend(Blend(Blend(bud, half, first), late, second), bloom, third);
        return (Mix(Theme.Bud.Deep, Theme.Half.Deep, Theme.Late.Deep, Theme.Full.Deep),
            Mix(Theme.Bud.Main, Theme.Half.Main, Theme.Late.Main, Theme.Full.Main),
            Mix(Theme.Bud.Tip, Theme.Half.Tip, Theme.Late.Tip, Theme.Full.Tip));
    }

    private static Color Blend(Color a, Color b, double share)
    {
        var s = (float)share;
        return new Color(a.Red + (b.Red - a.Red) * s, a.Green + (b.Green - a.Green) * s, a.Blue + (b.Blue - a.Blue) * s);
    }

    private static void Petal(PathF path, double length, double width, double degrees)
    {
        path.MoveTo(At(0, 0, degrees));
        path.CurveTo(At(length * .3, -width * 1.25, degrees), At(length * .85, -width * 1.2, degrees), At(length, 0, degrees));
        path.CurveTo(At(length * .85, width * 1.2, degrees), At(length * .3, width * 1.25, degrees), At(0, 0, degrees));
        path.Close();
    }

    /// <summary>A point along and across a petal that leans by some degrees.</summary>
    private static PointF At(double x, double y, double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return new((float)(x * cos - y * sin), Middle + (float)(x * sin + y * cos));
    }
}
