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

    /// <summary>Draws this look whatever Salus is wearing, for choosing between them.</summary>
    [Parameter] public SalusLook? As { get; set; }

    private bool Ocean => (As ?? State.Look) == SalusLook.Ocean;

    private static int _count;
    private readonly int _me = ++_count; // two landscapes can be on the page at once, so their gradients need their own names
    private ForecastDto? _drawn;
    private DayLandscape _land = default!;
    private string[] _water = [];

    // The garden's line under the hills: the ridge, pressed flatter.
    private const int RailHeight = 56;
    private string _rail = "";
    private double Rail(double hour) => RailHeight - 6 - (188 - _land.Y(hour)) * .4;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_drawn, Forecast)) return;
        _drawn = Forecast;
        _land = new DayLandscape(Forecast);
        var hours = _land.Curve.LastHour - DayCurve.FirstHour;
        _rail = "M" + string.Join("L", Enumerable.Range(0, 121).Select(i => $"{N(i / .12)} {N(Rail(DayCurve.FirstHour + i / 120.0 * hours))}"));
        _water = [.. Enumerable.Range(0, 8).Select(i => Shore.Water(_land, i))];
    }

    /// <summary>The color of the light at an hour, as a class from theme.css.</summary>
    public static string Light(double hour) => $"light-{DayLandscape.LightAt(hour).ToString().ToLowerInvariant()}";

    private Task Look(ChangeEventArgs e) =>
        double.TryParse(e.Value?.ToString(), CultureInfo.InvariantCulture, out var hour) ? OnLook.InvokeAsync(hour) : Task.CompletedTask;

    private string Id(string name) => $"{name}-{_me}";
    private static string N(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Percent(double share) => N(share * 100) + "%";
}
