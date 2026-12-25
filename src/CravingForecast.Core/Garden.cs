using System.Globalization;
using CravingForecast.Core.Contracts;

namespace CravingForecast.Core.Presentation;

/// <summary>
/// The shapes of the day landscape, as SVG path text that the web app and the phone app both draw.
/// Everything is laid out on a 1000 by 300 sheet that stretches sideways to fit the screen. Colors belong to each app's theme.
/// </summary>
public sealed class DayLandscape
{
    public const double Width = 1000, Height = 300;

    private readonly double _tall;

    public DayLandscape(ForecastDto forecast)
    {
        Curve = new DayCurve(forecast);
        // Quiet days keep low hills. Very strong ones stop short of the words above.
        _tall = Math.Min(165, 103 / Math.Max(.01, Enumerable.Range(0, (Curve.LastHour - DayCurve.FirstHour) * 2).Max(i => Curve.Height(DayCurve.FirstHour + i / 2.0))));
        Ridge = Line(x => Y(DayCurve.FirstHour + x * (Curve.LastHour - DayCurve.FirstHour)));
    }

    public DayCurve Curve { get; }

    /// <summary>The line of the main hills, which rise where cravings tend to show up.</summary>
    public string Ridge { get; }

    /// <summary>The ridge's height on the sheet at an hour, measured down from the top.</summary>
    public double Y(double hour) => 188 - Curve.Height(hour) * _tall;

    /// <summary>How far a plant has opened, 0 to 1, as its part of the day comes around.</summary>
    public double Opened(double hour, double x)
    {
        var t = Math.Clamp((Curve.Place(hour) - DayCurve.FirstHour - x * 18 + 1.6) / 1.8, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The light at an hour, on a 24+ scale after midnight.</summary>
    public static DayLight LightAt(double hour) => (hour % 24) switch
    {
        < 5 => DayLight.Night,
        < 9 => DayLight.Dawn,
        < 16.5 => DayLight.Day,
        < 20 => DayLight.Dusk,
        _ => DayLight.Night
    };

    /// <summary>The top of the soil, <paramref name="x"/> being 0 to 1 across the sheet.</summary>
    public static double Ground(double x) => 232 + 12 * Math.Sin(x * 5.2 + 2.2);

    /// <summary>A hill's line, filled down to the bottom of the sheet.</summary>
    public static string Closed(string line) => line + "V300H0Z";

    public static readonly string FarHill = Line(x => 118 + 20 * Math.Sin(x * 10.5 + 3.4));
    public static readonly string BackHill = Line(x => 136 + 26 * Math.Sin(x * 6.6 + 1.1));
    public static readonly string FrontHill = Line(Ground);

    /// <summary>A clump of far trees, 60 by 40.</summary>
    public const string TreeShape = "M14 38C5 31 8 14 14 6C20 14 23 31 14 38ZM28 39C17 31 20 11 28 0C36 11 39 31 28 39ZM42 39C35 34 37 21 42 14C47 21 49 34 42 39ZM52 40C47 36 48 28 52 23C56 28 57 36 52 40Z";

    /// <summary>A plant's roots, growing down from 0,0.</summary>
    public const string RootShape = "M0 0Q-4 5 3 14M0 5Q9 12 17 14M0 8Q-10 14 -15 15";

    /// <summary>Where the trees stand. The roomy ones only fit on wide screens.</summary>
    public static readonly IReadOnlyList<(double X, bool Roomy)> Trees = [(.145, false), (.33, true), (.61, false), (.9, false)];

    public static IReadOnlyList<Plant> PlantsOf(SalusLook look) => look == SalusLook.Ocean ? DunePlants : Plants;

    public static readonly IReadOnlyList<Plant> Plants = Planted(SalusLook.Garden);
    private static readonly IReadOnlyList<Plant> DunePlants = Planted(SalusLook.Ocean);

    private static Plant[] Planted(SalusLook look) => new (double X, PlantKind Kind, double Height)[]
    {
        (.049, PlantKind.Leafy, 70), (.104, PlantKind.Grass, 50), (.174, PlantKind.Flower, 96), (.236, PlantKind.Leafy, 84), (.299, PlantKind.Grass, 60),
        (.375, PlantKind.Leafy, 110), (.444, PlantKind.Flower, 130), (.5, PlantKind.Flower, 118), (.556, PlantKind.Leafy, 90), (.625, PlantKind.Grass, 60),
        (.694, PlantKind.Leafy, 100), (.75, PlantKind.Flower, 112), (.819, PlantKind.Leafy, 76), (.896, PlantKind.Grass, 56), (.958, PlantKind.Leafy, 70)
    }.Select((p, i) => Plant.Draw(p.X, p.Kind, p.Height, i % 2 + 1, i is 1 or 3 or 6 or 8 or 12, look)).ToArray();

    /// <summary>An example day for the welcome screen: quiet, then an afternoon and an evening rise.</summary>
    public static readonly ForecastDto Example = new(default, 1, "", 0, 0, [], [], [], [],
        [.. new[] { .1, .12, .15, .2, .25, .28, .3, .35, .6, .85, .8, .45, .4, .6, .7, .4, .2, .1 }.Select((pull, i) => new HourDto(DayCurve.FirstHour + i, pull, pull, 0, Trigger.Slump))], null);

    private static string N(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Line(Func<double, double> y) =>
        "M" + string.Join("L", Enumerable.Range(0, 121).Select(i => $"{N(i / 120.0 * 1000)} {N(Math.Round(y(i / 120.0), 1))}"));
}

/// <summary>
/// The hills on Insights, on a 1000 by 200 sheet that stretches sideways. They rise only at hours someone's own check-ins describe,
/// so a new account sees low, even ground.
/// </summary>
public static class PatternLand
{
    public const double Height = 200;

    public const string BackHill = "M0 120C180 70 300 70 420 96S760 60 1000 104";

    /// <summary>The names under the hills, and the hour each one sits at.</summary>
    public static readonly IReadOnlyList<(string Name, double Hour)> Times = [("Morning", 9), ("Afternoon", 14.5), ("Evening", 19), ("Late", 22.6)];

    public static string Ridge(DayCurve hills)
    {
        var heights = Enumerable.Range(0, 101).Select(i => hills.Height(DayCurve.FirstHour + i / 100.0 * (hills.LastHour - DayCurve.FirstHour))).ToList();
        // Very strong days stop at the top of the picture. The small ripple is only there so even ground doesn't look like a stripe.
        var tall = Math.Min(260, 165 / heights.Max());
        return "M" + string.Join("L", heights.Select((h, i) => FormattableString.Invariant($"{i * 10} {186 - tall * h + 5 * Math.Sin(i * .11 + 1):0.##}")));
    }

    public static string Closed(string line) => line + "V200H0Z";
}

/// <summary>
/// One wave of the breathing sea. It repeats exactly after its own <paramref name="length"/>, so sliding it by that much loops without a seam.
/// <paramref name="top"/> is where it starts, as a share of the screen's height. <paramref name="pace"/> is the seconds it takes to
/// slide its length, <paramref name="rise"/> how far it lifts on each breath, and <paramref name="lines"/> how many lines run under its edge.
/// </summary>
public sealed class Swell(double length, double tall, double from, int lines, double top, double pace, double rise)
{
    /// <summary>The web app's garden.css repeats their tops, paces and rises.</summary>
    public static readonly Swell Back = new(380, 20, 1.1, 5, .46, 13, 34), Middle = new(460, 18, 2.6, 6, .54, -17, 27), Front = new(550, 14, 4, 9, .64, 21, 17);

    /// <summary>Seconds to breathe in, and the same again to breathe out.</summary>
    public const double Breath = 4;

    public double Length => length;
    public int Lines => lines;
    public double Top => top;

    /// <summary>How strongly each line under the edge shows.</summary>
    public double Fade(int line) => .46 * (1 - (double)line / lines);

    /// <summary>The water's edge, <paramref name="width"/> long.</summary>
    public string Crest(double width = 3200) => "M" + string.Join("L", Enumerable.Range(0, (int)Math.Ceiling(width / 10) + 1).Select(i => i * 10).Select(x =>
    {
        var turn = x / length * Math.Tau;
        return FormattableString.Invariant($"{x} {40 + tall * Math.Sin(turn + from) + tall * .35 * Math.Sin(2 * turn + from * 1.6):0.#}");
    }));

    /// <summary>How far it has moved left and up after some seconds. A negative pace slides the other way.</summary>
    public (double Left, double Up) At(double seconds)
    {
        var along = seconds / pace % 1;
        return ((along < 0 ? along + 1 : along) * length, rise * Breathed(seconds));
    }

    /// <summary>0 with empty lungs, 1 with full ones, moving gently between.</summary>
    public static double Breathed(double seconds) => (1 - Math.Cos(seconds / Breath * Math.PI)) / 2;

    public static bool BreathingIn(double seconds) => seconds % (Breath * 2) < Breath;
}

/// <summary>Four lights through the day. Each app's theme gives them colors.</summary>
public enum DayLight { Dawn, Day, Dusk, Night }

public enum PlantKind { Leafy, Flower, Grass }

/// <summary>One plant, rooted at 0,0 and growing up. <paramref name="Lit"/> is the sunny side of its leaves.</summary>
public sealed record Plant(double X, int Shade, bool Roomy, double Height, string Stem, string Leaves, string Lit, string Head)
{
    public static Plant Draw(double x, PlantKind kind, double h, int shade, bool roomy = false, SalusLook look = SalusLook.Garden)
    {
        if (look == SalusLook.Ocean)
        {
            var (stem, blades, sunny, bloom) = Shore.Draw(kind, h);
            return new(x, shade, roomy, h, stem, blades, sunny, bloom);
        }

        if (kind == PlantKind.Grass)
        {
            var blades = string.Concat(new[] { -20, -9, 4, 15, 24 }.Select(a =>
                $"M-2 0Q{N(a * .2)} {N(-h * .6)} {a} {N(-h * (1 - Math.Abs(a) / 60.0))}Q{N(a * .5 + 3)} {N(-h * .5)} 3 0Z"));
            return new(x, shade, roomy, h, "", blades, "", "");
        }

        string leaves = "", lit = "";
        var pairs = Math.Max(2, (int)Math.Round(h / 20));
        for (var i = 0; i < pairs; i++)
        {
            double y = -h * (.18 + .62 * i / pairs), z = 1 - .5 * i / pairs;
            string Leaf(int side) => $"M0 {N(y)}Q{N(side * 8 * z)} {N(y - 13 * z)} {N(side * 21 * z)} {N(y - 12 * z)}Q{N(side * 14 * z)} {N(y + 3 * z)} 0 {N(y)}Z";
            leaves += Leaf(-1) + Leaf(1);
            lit += Leaf(1);
        }
        var head = kind == PlantKind.Flower ? string.Concat(Enumerable.Range(0, 6).Select(i => Petal(13, 7, i * 60, -h))) : "";
        return new(x, shade, roomy, h, $"M0 0C3 {N(-h * .35)} -4 {N(-h * .7)} 0 {N(-h)}", leaves, lit, head);
    }

    private static string Petal(double length, double width, double degrees, double cy)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        string At(double x, double y) => $"{N(x * cos - y * sin)} {N(cy + x * sin + y * cos)}";
        return $"M{At(0, 0)}C{At(length * .3, -width * 1.25)} {At(length * .85, -width * 1.2)} {At(length, 0)}C{At(length * .85, width * 1.2)} {At(length * .3, width * 1.25)} {At(0, 0)}Z";
    }

    private static string N(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
}
