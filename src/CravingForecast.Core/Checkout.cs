namespace CravingForecast.Core;

/// <summary>Broad times of day, for looking back without an hour or a number. Night is after midnight.</summary>
public enum DayPart { Morning, Afternoon, Evening, LateEvening, Night }

/// <summary>
/// The one look back a day: when cravings showed up, broadly, and how the body feels. It takes the place of asking after every
/// craving window. The day runs from waking to bed, so hours past midnight count as 24 and up. Skipping it teaches Salus nothing.
/// </summary>
public static class Checkout
{
    public const int HoursBeforeBed = 2;
    public const int HoursAfterBed = 4; // for a late night, but not for an early morning

    /// <summary>
    /// However late bedtime is, the checkout is there by this hour, so its notification never has to be a late one.
    /// Someone who's up at night has only just started their day then, so theirs goes by bedtime alone.
    /// </summary>
    public const int LatestStart = 22;

    /// <summary>What the picked and unpicked times count for. A picked time with no craving window is a broad hint, so it counts once an hour.</summary>
    private const int CameLevel = 7;

    /// <summary>The day to look back on, or null outside the evening. Past midnight it's still the day that just ended.</summary>
    public static DateOnly? DayFor(OnboardingProfile p, DateTime localNow)
    {
        var day = DateOnly.FromDateTime(localNow);
        if (localNow.Hour < p.WakeHour) day = day.AddDays(-1);
        var hour = HourOf(day, localNow);
        return hour >= Start(p) && hour < p.BedHourExtended + HoursAfterBed ? day : null;
    }

    /// <summary>One quiet notification an hour before bed, and never later than half past ten.</summary>
    public static DateTimeOffset SendAt(OnboardingProfile p, DateOnly day)
    {
        var late = !p.UpAtNight && p.BedHourExtended - 1 > LatestStart;
        var local = day.ToDateTime(new TimeOnly(0, 0)).AddHours(late ? LatestStart + 0.5 : p.BedHourExtended - 1);
        return new DateTimeOffset(local, p.TimeZone.GetUtcOffset(local));
    }

    /// <summary>The parts of someone's waking day that have begun, in order.</summary>
    public static IReadOnlyList<DayPart> Parts(OnboardingProfile p, DateOnly day, DateTime localNow) =>
        [.. WakingHours(p, day, localNow).Select(PartOf).Distinct()];

    /// <summary>
    /// Turns the answer into what "Was this accurate?" used to teach. A window in a picked part of the day was right, and one that has
    /// ended in an unpicked part was not. Windows in <paramref name="rated"/> (their start hours) were answered already.
    /// </summary>
    public static CheckoutResult Apply(OnboardingProfile p, Forecast f, IReadOnlyCollection<DayPart> came, IReadOnlySet<int> rated,
        DateTime localNow, IReadOnlyDictionary<string, RuleStats> current)
    {
        var begun = Parts(p, f.Date, localNow);
        var now = HourOf(f.Date, localNow);
        var stats = current;
        var checkIns = new List<CheckIn>();
        var answered = new List<int>();
        // A window in the small hours belongs to the night before, which this answer isn't about. For someone who's up at night,
        // those hours are the second half of the day they're looking back on, so they move to the end of it.
        var today = f.Zones.Where(z => z.StartHour >= p.WakeHour)
            .Concat(p.UpAtNight ? f.Zones.Where(z => z.StartHour + 24 < p.BedHourExtended).Select(z => z with { StartHour = z.StartHour + 24, EndHour = z.EndHour + 24 }) : []).ToList();
        foreach (var z in today.Where(z => !rated.Contains(z.StartHour % 24)))
        {
            var parts = Enumerable.Range(z.StartHour, z.EndHour - z.StartHour + 1).Select(PartOf).ToHashSet();
            var right = z.StartHour <= now && parts.Overlaps(came);
            if (!right && (z.EndHour >= now || !parts.IsSubsetOf(begun))) continue; // it can still come
            var result = FeedbackProcessor.Apply(p, f, z, right ? FeedbackVerdict.Accurate : FeedbackVerdict.Missed, stats);
            stats = result.RuleStats;
            checkIns.AddRange(result.NewCheckIns);
            answered.Add(z.StartHour % 24);
        }

        foreach (var hour in WakingHours(p, f.Date, localNow))
        {
            var part = PartOf(hour);
            if (!came.Contains(part) || today.Any(z => Enumerable.Range(z.StartHour, z.EndHour - z.StartHour + 1).Any(h => PartOf(h) == part))) continue;
            var local = f.Date.ToDateTime(new TimeOnly(0, 30)).AddHours(hour);
            checkIns.Add(new CheckIn(new DateTimeOffset(local, p.TimeZone.GetUtcOffset(local)), CameLevel, [], 1, CheckInSource.Feedback));
        }
        return new CheckoutResult(stats, checkIns, answered);
    }

    private static int Start(OnboardingProfile p) => p.UpAtNight ? p.BedHourExtended - HoursBeforeBed : Math.Min(p.BedHourExtended - HoursBeforeBed, LatestStart);

    private static int HourOf(DateOnly day, DateTime localNow) => (int)Math.Floor((localNow - day.ToDateTime(TimeOnly.MinValue)).TotalHours);

    private static IEnumerable<int> WakingHours(OnboardingProfile p, DateOnly day, DateTime localNow)
    {
        var end = Math.Min(p.BedHourExtended - 1, HourOf(day, localNow));
        return end < p.WakeHour ? [] : Enumerable.Range(p.WakeHour, end - p.WakeHour + 1);
    }

    // The same times of day as Noticing, on a clock that runs past 24.
    internal static DayPart PartOf(int hour) => hour switch
    {
        < 5 or >= 24 and < 29 => DayPart.Night,
        >= 29 => PartOf(hour - 24), // the end of a night shift is morning again
        < 12 => DayPart.Morning,
        < 17 => DayPart.Afternoon,
        < 21 => DayPart.Evening,
        _ => DayPart.LateEvening
    };
}

/// <param name="Answered">The start hours of the craving windows this settled.</param>
public sealed record CheckoutResult(IReadOnlyDictionary<string, RuleStats> RuleStats, IReadOnlyList<CheckIn> NewCheckIns, IReadOnlyList<int> Answered);
