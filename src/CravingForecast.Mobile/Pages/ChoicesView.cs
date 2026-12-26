using CravingForecast.Core;
using CravingForecast.Mobile.Services;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// Answers that arrive one by one, as clouds or as leaves on a stem. Picking one sends them all off on the same breeze,
/// the picked one last, so no answer looks better than another.
/// </summary>
internal sealed class ChoicesView : ContentView
{
    private readonly List<View> _choices = [];
    private readonly Action<int> _onPick;
    private bool _picked, _leaves;
    private View? _stem; // the painted one, which grows before its leaves

    private ChoicesView(Action<int> onPick)
    {
        _onPick = onPick;
        Loaded += (_, _) => Arrive();
    }

    /// <summary>Three answers as leaves.</summary>
    public static ChoicesView Leaves(IReadOnlyList<string> options, Action<int> onPick)
    {
        var view = new ChoicesView(onPick) { WidthRequest = 342, HeightRequest = 440, HorizontalOptions = LayoutOptions.Center, _leaves = true };
        var stem = new AbsoluteLayout();
        void Put(View part, Rect place)
        {
            AbsoluteLayout.SetLayoutBounds(part, place);
            stem.Add(part);
        }
        view.Content = stem;
        if (Theme.Look != SalusLook.Ocean)
        {
            // Where tools/paint-phone.mjs says each picture and its word go.
            Put(view._stem = Vines.Picture("answer_stem"), new Rect(130, 4, 106, 435));
            var painted = new[] { ("answer_yes", Theme.OnDark, new Rect(17, 117, 155, 79), 88), ("answer_no", Theme.Ink, new Rect(161, 196, 155, 79), 246), ("answer_unsure", Theme.OnDark, new Rect(19, 277, 157, 79), 90) };
            for (var i = 0; i < painted.Length; i++)
            {
                var (name, words, place, word) = painted[i];
                var leaf = view.Choice(options[i], i, Vines.Picture(name), words, 25);
                var button = leaf.Children.OfType<Button>().Single();
                (button.FontFamily, button.TranslationX) = (UI.HeadingFont, word - place.Center.X);
                (leaf.AnchorX, leaf.AnchorY) = (i % 2 == 1 ? 0 : 1, .7);
                Put(leaf, place);
            }
            return view;
        }
        Put(Art(new StalkDrawing()), new Rect(0, 0, 342, 440));
        var looks = new[] { (Theme.Leaf, Theme.OnLeaf, 2, 48), (Theme.Watch, Theme.Ink, 172, 134), (Theme.Sage, Theme.Ink, 2, 254) };
        for (var i = 0; i < looks.Length; i++)
        {
            var (color, words, x, y) = looks[i];
            var right = i % 2 == 1;
            var leaf = view.Choice(options[i], i, Art(new LeafDrawing(color, words, right)), words, 25);
            (leaf.AnchorX, leaf.AnchorY) = (right ? 0 : 1, 1); // each grows from where it meets the stem
            Put(leaf, new Rect(x, y, LeafDrawing.Width, LeafDrawing.Height));
        }
        return view;
    }

    public static ChoicesView Clouds(IReadOnlyList<string> options, Action<int> onPick)
    {
        var view = new ChoicesView(onPick);
        var sky = UI.Stack(0);
        for (var i = 0; i < options.Count; i++)
        {
            var right = i % 2 == 1;
            var cloud = view.Choice(options[i], i, CloudDrawing.Art(i), Theme.Ink, 17, CloudDrawing.Around);
            cloud.HeightRequest = CloudDrawing.Tall + CloudDrawing.Around.VerticalThickness;
            cloud.WidthRequest = 290;
            cloud.HorizontalOptions = right ? LayoutOptions.End : LayoutOptions.Start;
            sky.Add(cloud);
        }
        view.Content = sky;
        return view;
    }

    /// <summary>The same clouds, small enough to sit side by side.</summary>
    public static ChoicesView SmallClouds(IReadOnlyList<string> options, Action<int> onPick)
    {
        var view = new ChoicesView(onPick);
        var sky = UI.Wrap(options.Select((text, i) =>
        {
            var cloud = view.Choice(text, i, CloudDrawing.Art(i, small: true), Theme.Ink, 16, CloudDrawing.AroundSmall);
            cloud.HeightRequest = CloudDrawing.TallSmall + CloudDrawing.AroundSmall.VerticalThickness;
            cloud.WidthRequest = Math.Min(330, text.Length * 8.8 + 44 + CloudDrawing.AroundSmall.HorizontalThickness);
            if (cloud.WidthRequest == 330) cloud.Children.OfType<Button>().Single().LineBreakMode = LineBreakMode.TailTruncation;
            return (View)cloud;
        }));
        sky.JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Center;
        view.Content = sky;
        return view;
    }

    private static GraphicsView Art(IDrawable drawing)
    {
        var art = new GraphicsView { Drawable = drawing, BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(art, false);
        return art;
    }

    /// <summary>The shape is drawn; the button over it is clear, so it can be tapped, read aloud and reached by keyboard.</summary>
    private Grid Choice(string text, int place, View shape, Color words, double size, Thickness around = default)
    {
        var button = new Button
        {
            Text = text, FontSize = size, FontFamily = UI.Font(Weight.SemiBold), TextColor = words,
            BackgroundColor = Colors.Transparent, BorderWidth = 0, Padding = 0, Margin = around
        };
        button.Clicked += (_, _) => Pick(place);
        var choice = new Grid { Children = { shape, button } };
        _choices.Add(choice);
        return choice;
    }

    private void Arrive()
    {
        if (Motion.Reduced || _picked) return;
        if (_stem is { } stem)
        {
            stem.AnchorY = 1;
            new Animation { { 0, .4, new Animation(v => stem.Opacity = v, 0, 1) }, { 0, 1, new Animation(v => stem.ScaleY = v, .3, 1, Easing.CubicOut) } }.Commit(stem, "Grow", 16, 1000);
        }
        for (var i = 0; i < _choices.Count; i++)
        {
            var choice = _choices[i];
            var turn = _stem is not null && i % 2 == 1 ? 40 : -40;
            var wait = _stem is null ? 0 : .35; // the leaves open once the stem has reached them
            var arrive = new Animation();
            if (_leaves)
            {
                choice.Scale = 0;
                arrive.Add(wait, 1, new Animation(v => choice.Scale = v, 0, 1, Easing.CubicOut));
                arrive.Add(wait, 1, new Animation(v => choice.Rotation = v, turn, 0, Easing.CubicOut));
            }
            else
            {
                arrive.Add(0, .4, new Animation(v => choice.Opacity = v, 0, 1));
                arrive.Add(0, .4, new Animation(v => choice.TranslationX = v, -46, 0, Easing.CubicOut));
                arrive.Add(.4, .7, new Animation(v => choice.TranslationY = v, 0, -5, Easing.SinInOut)); // one slow bob
                arrive.Add(.7, 1, new Animation(v => choice.TranslationY = v, -5, 0, Easing.SinInOut));
            }
            arrive.Commit(choice, "Arrive", 16, _leaves ? (_stem is null ? 800u : 1300u) + 100 * (uint)i : 2600u + 200 * (uint)i);
        }
    }

    private async void Pick(int picked)
    {
        if (_picked) return; // a double tap counts once
        _picked = true;
        if (!Motion.Reduced)
        {
            var gone = _choices.Select(async (choice, i) =>
            {
                choice.AbortAnimation("Arrive");
                await Task.Delay(i == picked ? 200 : i * 50);
                await Task.WhenAll(choice.TranslateToAsync(210, -54, 450, Easing.CubicIn), choice.RotateToAsync(7, 450, Easing.CubicIn), choice.FadeToAsync(0, 450, Easing.CubicIn));
            });
            await Task.WhenAny(Task.WhenAll(gone), Task.Delay(900)); // decoration only: the answer counts even if it stalls
        }
        _onPick(picked);
    }
}

internal sealed class StalkDrawing : IDrawable
{
    private static readonly PathF
        Stalk = PathBuilder.Build("M160 1200C190 1000 130 760 160 560C150 480 190 420 172 372C150 320 186 290 172 254C158 220 180 190 172 168C160 120 186 80 206 34"),
        Bud = PathBuilder.Build("M0 0C8 -18 28 -18 42 0C28 16 8 14 0 0Z");

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        canvas.ClipRectangle(area);
        canvas.SaveState();
        canvas.Translate(0, 30);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeColor = Theme.Stem;
        canvas.StrokeSize = 7;
        canvas.DrawPath(Stalk);
        canvas.Translate(-1.6f, 0);
        canvas.StrokeColor = Theme.Bud.Main.WithAlpha(.6f);
        canvas.StrokeSize = 1.6f;
        canvas.DrawPath(Stalk);
        canvas.Translate(1.6f, 0);
        foreach (var (x, y, turn, color) in new[] { (206, 34, -62, Theme.Leaf2), (176, 100, 20, Theme.Leaf1) })
        {
            canvas.SaveState();
            canvas.Translate(x, y);
            canvas.Rotate(turn);
            canvas.Plain(color);
            canvas.FillPath(Bud);
            canvas.RestoreState();
        }
        canvas.RestoreState();
        // The stem fades into the page.
        var end = new RectF(0, area.Bottom - 70, area.Width, 70);
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Theme.Page.WithAlpha(0)), new PaintGradientStop(1, Theme.Page)], new Point(0, 0), new Point(0, 1)), end);
        canvas.FillRectangle(end);
        canvas.RestoreState();
    }
}

/// <summary>A leaf that points up and away from the stem, to the left unless mirrored.</summary>
internal sealed class LeafDrawing(Color color, Color veins, bool mirrored) : IDrawable
{
    public const float Width = 170, Height = 150;

    private static readonly PathF Shape = Outline(), Veins = PathBuilder.Build( // the same lines as the web app's veins.svg
        "M144 120q-33 1 -52 -2M144 120q-1 -29 -12 -45M130 106q-40 1 -63 -4M130 106q-1 -35 -14 -55M115 92q-44 1 -70 -5M115 92q-1 -39 -16 -61M101 78q-46 1 -73 -6M101 78q-1 -41 -16 -64M86 65q-45 1 -70 -5M86 65q-1 -39 -16 -62M70 52q-40 1 -64 -4M70 52q-1 -36 -14 -56M54 40q-33 1 -52 -3M54 40q-1 -29 -12 -46M38 29q-23 1 -37 0M38 29q-1 -21 -8 -32");
    private static readonly PathF Middle = PathBuilder.Build("M168 148Q100 66 10 10");

    /// <summary>Two opposite corners almost square, the other two swept round.</summary>
    private static PathF Outline()
    {
        const float k = .4477f; // how close a curve's handles sit to the corner it rounds
        float sharp = .14f, tip = .06f, round = .86f;
        var path = new PathF(sharp * Width, 0);
        path.CurveTo(Width * (1 - round * k), 0, Width, Height * round * k, Width, Height * round);
        path.LineTo(Width, Height * (1 - tip));
        path.CurveTo(Width, Height * (1 - tip * k), Width * (1 - tip * k), Height, Width * (1 - tip), Height);
        path.LineTo(Width * round, Height);
        path.CurveTo(Width * round * k, Height, 0, Height * (1 - round * k), 0, Height * sharp);
        path.CurveTo(0, Height * sharp * k, Width * sharp * k, 0, Width * sharp, 0);
        path.Close();
        return path;
    }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        if (mirrored)
        {
            canvas.Translate(Width, 0);
            canvas.Scale(-1, 1);
        }
        canvas.Plain(color);
        canvas.FillPath(Shape);
        canvas.SetFillPaint(new LinearGradientPaint(
            [new PaintGradientStop(0, Colors.White.WithAlpha(.14f)), new PaintGradientStop(.45f, Colors.White.WithAlpha(0)), new PaintGradientStop(.46f, Theme.Shade.WithAlpha(0)), new PaintGradientStop(1, Theme.Shade.WithAlpha(.2f))],
            new Point(.3, 0), new Point(.7, 1)), new RectF(0, 0, Width, Height));
        canvas.FillPath(Shape);
        canvas.ClipPath(Shape);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeColor = veins.WithAlpha(.3f);
        canvas.StrokeSize = 2.2f;
        canvas.DrawPath(Middle);
        canvas.StrokeSize = 1.1f;
        canvas.DrawPath(Veins);
        canvas.RestoreState();
    }
}

internal sealed class CloudDrawing(bool mirrored, bool small = false) : IDrawable
{
    public const float Tall = 62, TallSmall = 46;

    /// <summary>Room around the cloud's body for its puffs and shadow.</summary>
    public static readonly Thickness Around = new(10, 20, 10, 18), AroundSmall = new(6, 11, 6, 10);

    /// <summary>The cloud behind one answer: drawn in the ocean look, and painted mist in the garden, whose picture reaches 34 points past the body's sides and 30 past its top and foot.</summary>
    public static View Art(int place, bool small = false)
    {
        if (Theme.Look != SalusLook.Ocean)
        {
            var around = small ? AroundSmall : Around;
            var mist = Vines.Picture($"{(small ? "cloud_small" : "cloud")}_{place % 2}");
            mist.Margin = new Thickness(around.Left - 34, around.Top - 30, around.Right - 34, around.Bottom - 30);
            return mist;
        }
        var art = new GraphicsView { Drawable = new CloudDrawing(place % 2 == 1, small), BackgroundColor = Colors.Transparent, InputTransparent = true };
        AutomationProperties.SetIsInAccessibleTree(art, false);
        return art;
    }

    public void Draw(ICanvas canvas, RectF area)
    {
        var (tall, around, puff) = small ? (TallSmall, AroundSmall, .6f) : (Tall, Around, 1);
        var body = new RectF((float)around.Left, (float)around.Top, area.Width - (float)around.HorizontalThickness, tall);
        void Shape()
        {
            canvas.FillEllipse(body.X + body.Width * (mirrored ? .52f : .2f), body.Y - 19 * puff + (small ? 1 : 0), 64 * puff, 52 * puff);
            canvas.FillEllipse(body.X + body.Width * (mirrored ? .34f : .43f), body.Y - 12 * puff + (small ? 1 : 0), 46 * puff, 38 * puff);
            canvas.FillRoundedRectangle(body, tall / 2);
        }
        canvas.Plain(Theme.Card);
        canvas.SaveState();
        canvas.SetShadow(new SizeF(0, 7), 9, Theme.Ink.WithAlpha(.2f));
        Shape();
        canvas.RestoreState();
        canvas.Plain(Theme.Card);
        Shape(); // again without the shadow, which would show between the puffs
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Theme.Shade.WithAlpha(0)), new PaintGradientStop(.7f, Theme.Shade.WithAlpha(0)), new PaintGradientStop(1, Theme.Shade.WithAlpha(.13f))],
            new Point(0, 0), new Point(0, 1)), body);
        canvas.FillRoundedRectangle(body, tall / 2);
    }
}

/// <summary>The seedling on the last screen of a check-in, on a 220 by 220 sheet.</summary>
internal sealed class SeedlingDrawing : IDrawable
{
    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.SaveState();
        var scale = Math.Min(area.Width, area.Height) / 220;
        canvas.Translate(area.Center.X, area.Center.Y);
        canvas.Scale(scale, scale);
        canvas.StrokeLineCap = LineCap.Round;
        var light = Theme.LightAt(12);

        void Fill(string path, Color color) { canvas.Plain(color); canvas.FillPath(PathBuilder.Build(path)); }
        void Line(string path, Color color, float thickness) { canvas.StrokeColor = color; canvas.StrokeSize = thickness; canvas.DrawPath(PathBuilder.Build(path)); }
        void Leaf(string path, RectF box)
        {
            canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Theme.Leaf2), new PaintGradientStop(1, Theme.Leaf)], new Point(0, 0), new Point(1, 1)), box);
            canvas.FillPath(PathBuilder.Build(path));
        }

        Fill("M94 -4C98 34 66 90 8 95C-46 98 -92 60 -96 8C-98 -44 -58 -92 -4 -96C52 -98 90 -52 94 -4Z", Theme.Sage);
        Fill("M-88 44C-50 34 -20 38 0 36C30 34 60 42 89 36C80 72 50 96 0 96C-48 96 -76 76 -88 44Z", light.Soil);
        Line("M-84 54C-44 46 40 52 84 50M-74 68C-30 60 30 68 74 64", light.SoilLine.WithAlpha(.35f), 1);
        Line("M0 38C-2 54 4 62 0 84M0 50C-12 58 -22 58 -34 70M0 54C12 60 22 62 32 74M-14 58C-18 66 -16 72 -20 80", light.SoilLine.WithAlpha(.8f), 2);
        Line("M0 40C4 16 -4 0 0 -22", Theme.Stem, 5);
        Leaf("M0 -20C-8 -56 -38 -72 -70 -66C-64 -34 -36 -12 0 -20Z", new RectF(-70, -68, 70, 50));
        Line("M0 -20C-24 -34 -44 -52 -64 -63M-18 -31L-22 -48M-32 -42L-38 -60M-20 -32L-38 -30M-35 -44L-52 -46", Theme.Sunlit.WithAlpha(.5f), 1.2f);
        Leaf("M0 4C6 -24 30 -40 60 -36C56 -8 32 10 0 4Z", new RectF(0, -37, 60, 43));
        Line("M0 4C20 -8 38 -22 54 -33M16 -6L18 -21M30 -16L36 -30M18 -7L33 -6M33 -18L47 -18", Theme.Sunlit.WithAlpha(.5f), 1.2f);
        Line("M-88 44C-50 34 -20 38 0 36C30 34 60 42 89 36", light.Plant2, 5);
        canvas.RestoreState();
    }
}
