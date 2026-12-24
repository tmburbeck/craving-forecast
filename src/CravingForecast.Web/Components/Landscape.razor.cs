using System.Globalization;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;
using Microsoft.AspNetCore.Components;

namespace CravingForecast.Web.Components;

public partial class Landscape
{
    [Parameter, EditorRequired] public ForecastDto Forecast { get; set; } = default!;

    /// <summary>The hour being looked at, on a 24+ scale after midnight.</summary>
    [Parameter] public double Hour { get; set; }

    /// <summary>What the page says about that hour, for screen readers moving the slider.</summary>
    [Parameter] public string Words { get; set; } = "";

    /// <summary>Leave this out for a picture nobody can move.</summary>
    [Parameter] public EventCallback<double> OnLook { get; set; }

    private static int _count;
    private readonly int _me = ++_count; // two landscapes can be on the page at once, so their gradients need their own names
    private ForecastDto? _drawn;
    private DayCurve _curve = default!;
    private double _tall;
    private string _ridge = "";

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_drawn, Forecast)) return;
        _drawn = Forecast;
        _curve = new DayCurve(Forecast);
        // Quiet days keep low hills. Very strong ones stop short of the words above.
        _tall = Math.Min(165, 103 / Math.Max(.01, Enumerable.Range(0, (_curve.LastHour - DayCurve.FirstHour) * 2).Max(i => _curve.Height(DayCurve.FirstHour + i / 2.0))));
        _ridge = Line(x => Y(DayCurve.FirstHour + x * (_curve.LastHour - DayCurve.FirstHour)));
    }

    /// <summary>The color of the light at an hour, as a class from theme.css.</summary>
    public static string Light(double hour) => (hour % 24) switch
    {
        < 5 => "light-night",
        < 9 => "light-dawn",
        < 16.5 => "light-day",
        < 20 => "light-dusk",
        _ => "light-night"
    };

    private Task Look(ChangeEventArgs e) =>
        double.TryParse(e.Value?.ToString(), CultureInfo.InvariantCulture, out var hour) ? OnLook.InvokeAsync(hour) : Task.CompletedTask;

    private double Y(double hour) => 188 - _curve.Height(hour) * _tall;

    /// <summary>Each plant opens as its part of the day comes around.</summary>
    private double Opened(double x)
    {
        var t = Math.Clamp((_curve.Place(Hour) - DayCurve.FirstHour - x * 18 + 1.6) / 1.8, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Everything below is drawn on a 1000 by 300 sheet that stretches sideways to fit the screen.

    private string Id(string name) => $"{name}-{_me}";
    private static string N(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Percent(double share) => N(share * 100) + "%";
    private static double Ground(double x) => 232 + 12 * Math.Sin(x * 5.2 + 2.2);

    private static string Line(Func<double, double> y) =>
        "M" + string.Join("L", Enumerable.Range(0, 121).Select(i => $"{N(i / 120.0 * 1000)} {N(Math.Round(y(i / 120.0), 1))}"));

    private static string Closed(string line) => line + "V300H0Z";

    private static readonly string FarHill = Line(x => 118 + 20 * Math.Sin(x * 10.5 + 3.4));
    private static readonly string BackHill = Line(x => 136 + 26 * Math.Sin(x * 6.6 + 1.1));
    private static readonly string FrontHill = Line(Ground);
    private static readonly (double X, bool Roomy)[] Trees = [(.145, false), (.33, true), (.61, false), (.9, false)];

    public enum Kind { Leafy, Flower, Grass }

    public sealed record Plant(double X, int Shade, bool Roomy, double Height, string Stem, string Leaves, string Lit, string Head);

    private static readonly Plant[] Plants = new (double X, Kind Kind, double Height)[]
    {
        (.049, Kind.Leafy, 70), (.104, Kind.Grass, 50), (.174, Kind.Flower, 96), (.236, Kind.Leafy, 84), (.299, Kind.Grass, 60),
        (.375, Kind.Leafy, 110), (.444, Kind.Flower, 130), (.5, Kind.Flower, 118), (.556, Kind.Leafy, 90), (.625, Kind.Grass, 60),
        (.694, Kind.Leafy, 100), (.75, Kind.Flower, 112), (.819, Kind.Leafy, 76), (.896, Kind.Grass, 56), (.958, Kind.Leafy, 70)
    }.Select((p, i) => Draw(p.X, p.Kind, p.Height, i % 2 + 1, i is 1 or 3 or 6 or 8 or 12)).ToArray();

    /// <summary>One plant, rooted at 0,0 and growing up.</summary>
    public static Plant Draw(double x, Kind kind, double h, int shade, bool roomy = false)
    {
        if (kind == Kind.Grass)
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
        var head = kind == Kind.Flower ? string.Concat(Enumerable.Range(0, 6).Select(i => Petal(13, 7, i * 60, -h))) : "";
        return new(x, shade, roomy, h, $"M0 0C3 {N(-h * .35)} -4 {N(-h * .7)} 0 {N(-h)}", leaves, lit, head);
    }

    private static string Petal(double length, double width, double degrees, double cy)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        string At(double x, double y) => $"{N(x * cos - y * sin)} {N(cy + x * sin + y * cos)}";
        return $"M{At(0, 0)}C{At(length * .3, -width * 1.25)} {At(length * .85, -width * 1.2)} {At(length, 0)}C{At(length * .85, width * 1.2)} {At(length * .3, width * 1.25)} {At(0, 0)}Z";
    }
}
