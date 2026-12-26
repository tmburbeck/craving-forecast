using System.Globalization;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Core.Presentation;

/// <summary>Which of the theme's colors for a time of day a shape uses.</summary>
public enum StoryPaint { FarHill, Hill, Soil, Sun, Contour, Meadow }

/// <param name="Line">How thick to draw it as a line, or 0 to fill it.</param>
public sealed record StoryShape(StoryPaint Paint, string Path, double Opacity = 1, double Line = 0);

/// <summary>
/// The picture behind one slide of the weekly story, on a 400 by 460 sheet that sits at the bottom of the screen. The web and
/// phone apps both draw it. The words on the slide say the same thing, and the plants are always there: growth isn't a reward.
/// </summary>
/// <param name="Hour">The time of day that picks the light.</param>
public sealed record StoryArt(double Hour, IReadOnlyList<StoryShape> Shapes, IReadOnlyList<(double X, double Y, double Size, Plant Plant)> Plants, IReadOnlyList<(double X, string Text)> Labels)
{
    public const double Width = 400, Height = 460;

    /// <summary>The top of the soil, and where the names under the hills go.</summary>
    public const double Ground = 340, LabelTop = 354;

    /// <summary>The hills' colors run from their high color here to their low one at the ground.</summary>
    public const double HillTop = 130;

    private static readonly double[] Hours = [8, 13, 18, 22];
    private static readonly double[] Places = [56, 152, 248, 344];
    private static readonly string[] Names = ["Morning", "Afternoon", "Evening", "Late"];

    /// <summary>The top of the near hill, left to right, and where the sun or moon is, for the painted garden to draw its own way.</summary>
    public IReadOnlyList<double> Ridge { get; private init; } = [];
    public (double X, double Y)? Light { get; private init; }

    /// <summary>The top of the hills behind.</summary>
    public double FarTop { get; private init; }

    /// <summary>The path up the last slide's hill.</summary>
    public string? Way { get; private init; }

    public static StoryArt For(StorySlide slide, SalusLook look = SalusLook.Garden) => slide.Scene switch
    {
        StoryScene.When => When(slide.Hills ?? [0, 0, 0, 0], look),
        StoryScene.Around => Picture(look, 12, null, 250, x => 300 + 16 * Math.Sin(x / 62), Meadow(look, .62)),
        StoryScene.Sleep => Picture(look, 23, (110, Low(look, 96), 24), 262, x => 312 - 160 * Bump(x, 110, 52) - 62 * Bump(x, 290, 52), labels: [(110, "After a short night"), (290, "Other days")]),
        StoryScene.Tried => Tried(slide.Hills ?? [0, 0], look),
        StoryScene.Rhythm => Picture(look, 18, (330, Low(look, 118), 24), 262, x => 306 - 36 * Bump(x, 60, 34) - 78 * Bump(x, 180, 40) - 138 * Bump(x, 330, 56), Meadow(look, .5, .4)),
        StoryScene.Working => Picture(look, 12, (200, 214, 44), 268, x => 296 + 14 * Math.Sin(x / 70 + 2), Meadow(look, .9), rays: Rays(200, 214)),
        StoryScene.Focus => Picture(look, 18, (276, Low(look, 132), 24), 236, x => 306 - 146 * Bump(x, 276, 92), Meadow(look, .6, .5), wayUp: true),
        _ => Picture(look, 7, (292, 196, 34), 236, x => 278 + 26 * Math.Sin(x / 74 + .4), Meadow(look, .86))
    };

    private static StoryArt Picture(SalusLook look, double hour, (double X, double Y, double Size)? sun, double far, Func<double, double> ridge,
        (double, double, double, Plant)[]? plants = null, IReadOnlyList<(double, string)>? labels = null, IEnumerable<StoryShape>? rays = null, bool wayUp = false) =>
        new(hour, [.. rays ?? [], .. sun is { } s ? Disc(s.X, s.Y, s.Size) : [], Far(far, look), .. Hill(look, ridge), .. wayUp ? WayUp(look) : [], .. Earth], plants ?? [], labels ?? [])
        {
            Ridge = [.. Enumerable.Range(0, 41).Select(i => ridge(i * Width / 40))],
            Light = sun is { } at ? (at.X, at.Y) : null,
            FarTop = far,
            Way = wayUp ? PathUp : null
        };

    private static StoryArt When(IReadOnlyList<double> hills, SalusLook look)
    {
        var top = hills.Max() > 0 ? hills.ToList().IndexOf(hills.Max()) : 1;
        double Y(double x) => 316 - 150 * Math.Cbrt(Enumerable.Range(0, 4).Sum(i => Math.Pow(hills[i] * Bump(x, Places[i], 40), 3))) + 4 * Math.Sin(x / 30);
        return Picture(look, Hours[top], (Places[top], Low(look, Y(Places[top])) - 38, 17), 262, Y, labels: [.. Places.Zip(Names)]);
    }

    private static StoryArt Tried(IReadOnlyList<double> weeks, SalusLook look) =>
        Picture(look, 9, (200, Low(look, 124), 22), 262, x => 316 - 150 * (weeks[0] * Bump(x, 110, 50) + weeks[1] * Bump(x, 290, 50)) + 3 * Math.Sin(x / 30), labels: [(110, "The week before"), (290, "Last week")]);

    private static double Bump(double x, double at, double wide) => Math.Exp(-(x - at) * (x - at) / (2 * wide * wide));

    private static StoryShape Far(double y, SalusLook look) =>
        new(StoryPaint.FarHill, Closed(Line(x => look == SalusLook.Ocean ? y : y + 14 * Math.Sin(x / 52 + 1.2)))); // the sea's far edge is level

    /// <summary>On the ocean a hill is a swell, so it's lower, and so is a sun that sits on it.</summary>
    private static double Low(SalusLook look, double y) => look == SalusLook.Ocean ? Rest - (Rest - y) * .6 : y;

    private const double Rest = 316;

    private static IEnumerable<StoryShape> Hill(SalusLook look, Func<double, double> y)
    {
        if (look != SalusLook.Ocean) return Enumerable.Range(0, 6).Select(i => new StoryShape(StoryPaint.Contour, Line(x => y(x) + 10 + i * 15), .5 - i * .07, 1)).Prepend(new(StoryPaint.Hill, Closed(Line(y))));

        // Its edge breaks into small peaks. Each line under it sits half a peak along, and they flatten with depth.
        const double peak = 25;
        string Row(int row) => Line(x => Rest + row * 8 - (Rest - Low(look, y(x))) * (1 - row / 8.0) - Shore.Ripple(x + row % 2 * peak / 2, peak));
        return [new(StoryPaint.Hill, Closed(Row(0))), .. Enumerable.Range(1, 6).Select(i => new StoryShape(StoryPaint.Contour, Row(i), .6 - i * .06, 1)), new(StoryPaint.Contour, Row(0), 1, 2)];
    }

    private static readonly StoryShape[] Earth =
    [
        new(StoryPaint.Soil, Closed(Line(x => Ground + 4 * Math.Sin(x / 46)))),
        new(StoryPaint.Meadow, Line(x => Ground + 4 * Math.Sin(x / 46)), 1, 7)
    ];

    // The way up the last slide's hill, narrowing as it goes.
    private const string PathUp = "M128 342C150 300 300 306 282 268C268 240 236 238 262 206C270 194 276 182 276 164C281 184 280 196 272 210C254 238 290 240 304 268C322 312 204 306 190 342Z";

    // On the ocean it's the light on the water instead.
    private static readonly StoryShape Glint = new(StoryPaint.Sun, string.Concat(Enumerable.Range(0, 8).Select(i => $"M{N(276 - 9 - i * 5 + i % 3 * 6)} {N(236 + i * 11)}h{N(16 + i * 7)}")), .75, 3);

    private static StoryShape[] WayUp(SalusLook look) => [look == SalusLook.Ocean ? Glint : new(StoryPaint.Contour, PathUp, .8)];

    private static IEnumerable<StoryShape> Disc(double x, double y, double r)
    {
        string Circle(double size) => $"M{N(x - size)} {N(y)}A{N(size)} {N(size)} 0 1 1 {N(x + size)} {N(y)}A{N(size)} {N(size)} 0 1 1 {N(x - size)} {N(y)}Z";
        return [new(StoryPaint.Sun, Circle(r * 2.3), .14), new(StoryPaint.Sun, Circle(r * 1.5), .24), new(StoryPaint.Sun, Circle(r))];
    }

    private static IEnumerable<StoryShape> Rays(double x, double y) => Enumerable.Range(0, 13).Select(i =>
    {
        var (sin, cos) = Math.SinCos(Math.PI * (1 + i / 12.0));
        double from = 82, to = i % 2 == 0 ? 122 : 104;
        return new StoryShape(StoryPaint.Sun, $"M{N(x + from * cos)} {N(y + from * sin)}L{N(x + to * cos)} {N(y + to * sin)}", .75, 4);
    });

    private static (double, double, double, Plant)[] Meadow(SalusLook look, double size, double upTo = 1) =>
        [.. new (double X, PlantKind Kind, double Tall)[] { (26, PlantKind.Leafy, 70), (66, PlantKind.Flower, 104), (112, PlantKind.Grass, 54), (290, PlantKind.Grass, 58), (330, PlantKind.Flower, 118), (374, PlantKind.Leafy, 84) }
            .Where(p => p.X <= Width * upTo).Select((p, i) => (p.X, Ground + 6, size, Plant.Draw(p.X / Width, p.Kind, p.Tall, i % 2 + 1, look: look)))];

    private static string Line(Func<double, double> y) => "M" + string.Join("L", Enumerable.Range(0, 161).Select(i => $"{N(i * 2.5)} {N(y(i * 2.5))}"));

    private static string Closed(string line) => line + "V460H0Z";

    private static string N(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
}
