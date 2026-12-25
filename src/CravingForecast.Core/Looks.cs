using System.Globalization;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Core
{
    /// <summary>What Salus is drawn as. Everyone has the garden; the ocean comes with Premium.</summary>
    public enum SalusLook { Garden, Ocean }
}

namespace CravingForecast.Core.Contracts
{
    public sealed record LookRequest(SalusLook Look);
}

namespace CravingForecast.Core.Presentation
{
    public static class LookText
    {
        public const string Title = "The look of Salus";
        public const string Lead = "Same Salus, different view.";

        public static string Of(SalusLook look) => look == SalusLook.Ocean ? "Ocean" : "Garden";
    }

    /// <summary>
    /// The parts of the ocean look that the garden has no match for, on the same sheet as <see cref="DayLandscape"/>. Cravings are swells
    /// that rise and pass, and a small boat rides them at the hour being looked at.
    /// </summary>
    public static class Shore
    {
        /// <summary>Where the sea meets the sky, on the 300-high sheet.</summary>
        public const double Horizon = 128;

        private const double Wavelet = 1000 / 26.0;

        /// <summary>How far the edge of the water lifts into small peaks, which is what makes a hill read as a wave.</summary>
        public static double Ripple(double x, double length = Wavelet) => 4 * (1 - Math.Abs(Math.Sin(Math.PI * x / length)));

        /// <summary>The top of the swells at an hour. They are lower than the garden's hills, so they never tower like cliffs.</summary>
        public static double Y(DayLandscape day, double hour) => Rest - (Rest - day.Y(hour)) * .66;

        private const double Rest = 190;

        /// <summary>One line of water, the first being the edge. Every other one sits half a peak along, like scales, and they flatten with depth.</summary>
        public static string Water(DayLandscape day, int row)
        {
            var hours = day.Curve.LastHour - DayCurve.FirstHour;
            var calm = 1 - row / 9.0;
            return Line(x => Rest + row * 7.5 - (Rest - Y(day, DayCurve.FirstHour + Math.Clamp(x / 1000, 0, 1) * hours)) * calm - Ripple(x + row % 2 * Wavelet / 2));
        }

        /// <summary>The sun crosses the sky and touches the sea at either end of the day.</summary>
        public static double SunY(double along) => Horizon - 4 - 34 * Math.Sin(Math.PI * Math.Clamp(along, 0, 1));

        /// <summary>How the boat leans on the swell, in degrees.</summary>
        public static double Lean(DayLandscape day, double hour) =>
            Math.Clamp(Math.Atan2(Y(day, hour + .4) - Y(day, hour - .4), 26) * 180 / Math.PI, -13, 13);

        /// <summary>The last of a wave on the sand: uneven tongues of foam.</summary>
        public static readonly string Foam = Line(x => DayLandscape.Ground(x / 1000) - 3 - 3.5 * Math.Sin(x / 31) - 2 * Math.Sin(x / 13 + 1));

        public static readonly string Tide = Line(x => DayLandscape.Ground(x / 1000) + 9 - 4 * Math.Sin(x / 47 + 2) - 2 * Math.Sin(x / 19));

        // A little sloop, 44 by 46, afloat at 22,40.
        public const string Hull = "M5 34H40C38 41 34 43 29 43H15C10 43 7 40 5 34Z", Mast = "M21 34V3", MainSail = "M23 5C33 14 37 23 37 31H23Z", Jib = "M19 9V31H8C11 23 15 15 19 9Z";

        // A headland with a lighthouse, 120 by 70, its shore at the bottom.
        public const string Headland = "M0 70C16 60 26 48 44 46C62 44 78 50 92 58C104 64 112 67 120 70Z", Tower = "M50 46L52.5 17H59.500L62 46Z", Lamp = "M52.5 15V8H59.500V15Z", Roof = "M51 8L56 2L61 8Z", Band = "M51.7 27H60.300L60.9 34H51.100Z";

        /// <summary>Two gulls, 40 by 14.</summary>
        public const string Gulls = "M1 7Q6 1 11 7Q16 1 21 7M25 12Q28.5 8 32 12Q35.5 8 39 12";

        /// <summary>What the tide left, each around 0,6: a scallop, a starfish and a small whelk.</summary>
        public static readonly IReadOnlyList<string> Finds =
        [
            "M0 12L-8 3A8.5 8.5 0 0 1 8 3ZM0 12L-4.5 -.5M0 12V-3M0 12L4.5 -.5",
            "M0 -3L2.2 3.200L8.6 3.400L3.5 7.300L5.3 13.500L0 9.800L-5.3 13.500L-3.5 7.300L-8.6 3.400L-2.2 3.200Z",
            "M-9 10C-7 2 0 -1 5 2C9 5 7 10 2 10ZM-1 1.500C1 4 1 7 -1 10M-4.5 3.500C-3.5 6 -3.5 8 -4.5 10"
        ];

        internal static string Line(Func<double, double> y) =>
            "M" + string.Join("L", Enumerable.Range(0, 261).Select(i => i * 1000 / 260.0).Select(x => FormattableString.Invariant($"{x:0.#} {y(x):0.#}")));

        /// <summary>The plants of the dunes: marram grass, sea oats and sea holly, in place of the garden's grass, leaves and flowers.</summary>
        internal static (string Stem, string Leaves, string Lit, string Head) Draw(PlantKind kind, double h)
        {
            // Everything leans the way the sea breeze blows.
            string Blade(double foot, double lean, double tall, double wide = 1.6) =>
                $"M{N(foot - wide)} 0Q{N(foot + lean * .1)} {N(-tall * .72)} {N(foot + lean)} {N(-tall)}Q{N(foot + lean * .32 + wide)} {N(-tall * .55)} {N(foot + wide)} 0Z";

            if (kind == PlantKind.Grass)
                return ("", string.Concat(new[] { (-6, -12, .62), (-3, 6, .95), (-1, 20, .86), (1, 34, .7), (3, 13, 1), (5, 46, .48) }.Select(b => Blade(b.Item1, b.Item2, h * b.Item3))), Blade(1, 34, h * .7), "");

            if (kind == PlantKind.Leafy)
            {
                // A tall stem, bowed at the top by its seeds.
                var pods = string.Concat(Enumerable.Range(0, 7).Select(i =>
                {
                    double t = i / 6.0, x = 3 + 17 * t * t, y = -h * (.68 + .3 * Math.Sin(t * 1.7)), side = i % 2 == 0 ? 1 : -1;
                    return Pod(x, y, 13 - 4 * t, side * 30 + 58 + 24 * t);
                }));
                return ($"M0 0C1 {N(-h * .4)} 0 {N(-h * .72)} 8 {N(-h * .95)}Q12 {N(-h * 1.01)} 20 {N(-h * .98)}", pods + Blade(-2, -20, h * .46) + Blade(0, 24, h * .5) + Blade(2, 36, h * .3), Blade(0, 24, h * .5), "");
            }

            var spines = string.Concat(Enumerable.Range(0, 3).Select(i =>
            {
                double y = -h * (.2 + .2 * i), z = 1 - .2 * i;
                return $"M0 {N(y)}L{N(-9 * z)} {N(y - 11 * z)}L{N(-11 * z)} {N(y - 3 * z)}L{N(-20 * z)} {N(y - 5 * z)}L{N(-10 * z)} {N(y + 4 * z)}ZM0 {N(y)}L{N(9 * z)} {N(y - 11 * z)}L{N(11 * z)} {N(y - 3 * z)}L{N(20 * z)} {N(y - 5 * z)}L{N(10 * z)} {N(y + 4 * z)}Z";
            }));
            var burst = "M" + string.Join("L", Enumerable.Range(0, 20).Select(i =>
            {
                var (sin, cos) = Math.SinCos(i * Math.PI / 10);
                var r = i % 2 == 0 ? 15 : 6.5;
                return $"{N(r * sin)} {N(-h - r * cos)}";
            })) + "Z";
            return ($"M0 0C3 {N(-h * .35)} -4 {N(-h * .7)} 0 {N(-h)}", spines, "", burst);
        }

        private static string Pod(double x, double y, double length, double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
            string At(double a, double b) => $"{N(x + a * cos - b * sin)} {N(y + a * sin + b * cos)}";
            return $"M{At(0, 0)}Q{At(length * .5, -length * .42)} {At(length, 0)}Q{At(length * .5, length * .42)} {At(0, 0)}Z";
        }

        private static string N(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
