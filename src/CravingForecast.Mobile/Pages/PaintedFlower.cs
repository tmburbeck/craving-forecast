using System.Diagnostics;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The craving flower as the web app paints it: a bud at level 0 that is fully open at 10. There's one picture for every half level (tools/paint-phone.mjs),
/// and it blends from one to the next as it springs open or shut.
/// </summary>
internal sealed class PaintedFlower : Grid
{
    /// <summary>The sheet each picture is painted on, and how long the petals of an open flower are there.</summary>
    private const double Wide = 390, Tall = 340, Petal = 143;

    private readonly Image[] _open = [.. Enumerable.Range(0, 21).Select(i => Vines.Picture($"flower_{i}"))];
    private readonly Stopwatch _clock = new();
    private int _level;
    private double _size, _speed, _lean, _leanSpeed, _last;

    public PaintedFlower(int level)
    {
        _size = _level = level;
        InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(this, true);
        foreach (var picture in _open)
        {
            picture.Aspect = Aspect.AspectFit;
            Add(picture);
        }
        AnchorY = 1;
        Draw();
        Unloaded += (_, _) => this.AbortAnimation("Open");
    }

    public void Open(int level)
    {
        if (!Motion.Reduced) _leanSpeed += Math.Clamp(level - _level, -4, 4) * 5; // a quick slide leans the stem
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
        _speed += ((_level - _size) * 90 - _speed * 11) * dt;
        _size += _speed * dt;
        _leanSpeed += (_lean * -60 - _leanSpeed * 6) * dt;
        _lean += _leanSpeed * dt;
        if (now >= lasts)
        {
            _clock.Stop();
            this.AbortAnimation("Open");
            Rest();
            return;
        }
        Rotation = _lean + 1.2 * Math.Sin(now / .7) * Math.Min(1, (lasts - now) / 1.5);
        Draw();
    }

    private void Rest()
    {
        (_size, _speed, _lean, _leanSpeed) = (_level, 0, 0, 0);
        Rotation = 0;
        Draw();
    }

    /// <summary>Two neighbors at a time, one of them always solid, so nothing shows through the flower.</summary>
    private void Draw()
    {
        var at = Math.Clamp(_size, 0, 10) * 2;
        var first = Math.Min((int)at, _open.Length - 2);
        var after = at - first;
        for (var i = 0; i < _open.Length; i++)
            _open[i].Opacity = i == first ? Math.Min(1, 2 - after * 2) : i == first + 1 ? Math.Min(1, after * 2) : 0;
        Scale = 1 + Math.Clamp(_size - 10, 0, 1) * .04; // a little past full bloom while it springs
    }

    /// <summary>Where the flower's heart is, from its own top left corner.</summary>
    private Point Heart(out double scale)
    {
        scale = Math.Min(Width / Wide, Height / Tall);
        return new(Width / 2, Height / 2 + (-.03 * Tall + Petal * .42 * (1 - _level / 10.0)) * scale);
    }

    /// <summary>Where its heart is on a view that holds it, however deep.</summary>
    public Point HeartOn(View view)
    {
        var at = Heart(out _);
        for (Element? e = this; e is VisualElement part && !ReferenceEquals(e, view); e = e.Parent)
            at = at.Offset(part.X - (part is ScrollView scroll ? scroll.ScrollX : 0), part.Y - (part is ScrollView down ? down.ScrollY : 0));
        return at;
    }

    /// <summary>The petals lift away on a breeze, over everything on the screen, and the stem fades. Only the heart stays.</summary>
    public void LetGo(Layout screen)
    {
        this.AbortAnimation("Open");
        Heart(out var scale);
        var heart = HeartOn(screen);
        var open = _level / 10.0;
        double size = Petal * scale * (.62 + .38 * open), w = screen.Width, h = screen.Height;
        const int count = 22;
        var sky = new AbsoluteLayout { InputTransparent = true, ZIndex = 5, SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None) };
        AutomationProperties.SetExcludedWithChildren(sky, true);
        var petals = Enumerable.Range(0, count).Select(i =>
        {
            double turn = i * 2.39996, ring = Math.Sqrt((count - i) / (double)count), reach = size * (.26 + .4 * ring), drift = i * 61 % 13 / 13.0;
            // Spread flat when it's open, and standing up together as a bud.
            double x = Math.Cos(turn) * reach * (.2 + .8 * open), y = Math.Sin(turn) * reach * (.15 + .75 * open) - (1 - open) * size * .45;
            double lean = Math.Atan2(y, x) * 180 / Math.PI + 90, tall = size * (.52 + .34 * ring);
            var petal = Vines.Picture($"petal_{Math.Clamp((_level + 1) / 2, 1, 5)}");
            sky.Add(petal);
            sky.SetLayoutBounds(petal, new Rect(heart.X + x - tall * .21, heart.Y + y - tall / 2, tall * .42, tall));
            petal.Rotation = lean;
            petal.Opacity = 0;
            return (View: petal, Lean: lean, Drift: drift, Wait: i * 7 % count * .018);
        }).ToList();
        // The heart stays behind and becomes the sun. A bud's is still hidden.
        var gold = Vines.Picture("heart");
        var round = 84 * scale * (.62 + .38 * open) * Math.Clamp((open - .1) / .9, 0, 1);
        sky.Add(gold);
        sky.SetLayoutBounds(gold, new Rect(heart.X - round / 2, heart.Y - round / 2, round, round));
        gold.Opacity = 0;
        screen.Add(sky);
        new Animation(t =>
        {
            var seconds = Motion.At(t) * 1.7;
            Opacity = 1 - Math.Clamp(seconds / .4, 0, 1);
            gold.Opacity = Math.Clamp(seconds / .12, 0, 1);
            foreach (var (view, lean, drift, wait) in petals)
            {
                double away = Math.Pow(Math.Clamp((seconds - wait) / (.9 + drift * .4), 0, 1), 1.5), far = away * away;
                view.TranslationX = far * w * (.6 + drift * .5);
                view.TranslationY = -far * h * (.1 + drift * .34) + Math.Sin(away * 6 + drift * 8) * 22 * away;
                view.Rotation = lean + away * (1.6 + drift * 3) * 180 / Math.PI;
                view.Scale = 1 - away * .45;
                view.Opacity = Math.Clamp(seconds / .12, 0, 1) * Math.Clamp((1 - away) * 2.2, 0, 1);
            }
        }).Commit(sky, "Away", 16, 1700);
    }
}
