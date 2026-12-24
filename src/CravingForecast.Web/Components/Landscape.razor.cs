using System.Globalization;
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
    private DayLandscape _land = default!;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_drawn, Forecast)) return;
        _drawn = Forecast;
        _land = new DayLandscape(Forecast);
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

    private string Id(string name) => $"{name}-{_me}";
    private static string N(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Percent(double share) => N(share * 100) + "%";
}
