using System.Globalization;

namespace CravingForecast.Web.Components;

/// <summary>What a painted check-in screen needs to know about the time of day.</summary>
public static class Clock
{
    public static double Hour => DateTime.Now.Hour + DateTime.Now.Minute / 60.0;

    public static string Text => Say(Hour);

    /// <summary>How far the sun has come, 0 at 6 AM and 1 at midnight.</summary>
    public static string Along => Say(Math.Clamp((Hour - 6) / 18, 0, 1));

    /// <summary>The water is always in late light: gold until the evening, then whatever the evening is.</summary>
    public static string Golden => Say(Hour is >= 5 and < 16.2 ? 16.2 : Hour);

    private static string Say(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
}
