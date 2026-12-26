using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Mobile.Pages;

/// <summary>
/// The day's cravings as one line under the painted hills, with a bead on the hour being looked at. It's the drawn landscape's ridge, pressed flatter, as in
/// the web app's Landscape.razor.
/// </summary>
internal sealed class DayRail(ForecastDto forecast)
{
    /// <summary>How far in from the sides it runs, and how far up from the bottom its lowest point is, above the names of the times.</summary>
    public const double Side = 24, Foot = 46;

    private readonly DayLandscape _land = new(forecast);
    private PointF[] _line = [];
    private SizeF _for;

    /// <summary>How far above <see cref="Foot"/> the line is at an hour.</summary>
    public double Up(double hour) => (188 - _land.Y(hour)) * .4;

    /// <summary>The hour at a share of the way across, 0 to 1.</summary>
    public double Hour(double along) => DayCurve.FirstHour + along * (_land.Curve.LastHour - DayCurve.FirstHour);

    private PointF At(double along, RectF area) =>
        new((float)(Side + along * (area.Width - 2 * Side)), (float)(area.Height - Foot - Up(Hour(along))));

    public void Draw(ICanvas canvas, RectF area, GardenSight sight)
    {
        if (_for != area.Size) (_for, _line) = (area.Size, [.. Enumerable.Range(0, 121).Select(i => At(i / 120.0, area))]);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.StrokeSize = 2.5f;
        for (var i = 1; i < _line.Length; i++) // brighter as it climbs
        {
            canvas.StrokeColor = Theme.Mix(Theme.Stone, Theme.RailHigh, Math.Clamp((float)Up(Hour(i / 120.0)) / 40, 0, 1));
            canvas.DrawLine(_line[i - 1], _line[i]);
        }

        var bead = At(sight.X, area);
        Fill(33, new PaintGradientStop(0, Theme.RailHigh.WithAlpha(.55f)), new PaintGradientStop(.4f, Theme.RailHigh.WithAlpha(.4f)), new PaintGradientStop(1, Theme.RailHigh.WithAlpha(0)));
        Fill(13, new PaintGradientStop(0, Theme.BeadLight), new PaintGradientStop(.62f, Theme.BloomHeart), new PaintGradientStop(1, Theme.BeadEdge));

        void Fill(float size, params PaintGradientStop[] stops)
        {
            canvas.SetFillPaint(new RadialGradientPaint(stops, size > 20 ? new Point(.5, .5) : new Point(.38, .34), size > 20 ? .5 : .7), new RectF(bead.X - size, bead.Y - size, size * 2, size * 2));
            canvas.FillCircle(bead.X, bead.Y, size);
        }
    }
}
