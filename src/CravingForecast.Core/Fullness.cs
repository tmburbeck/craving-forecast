namespace CravingForecast.Core;

/// <summary>The hunger and fullness scale, in words and in order. NotSure is always offered, and Passed means the question was skipped.</summary>
public enum BodyFeeling { VeryHungry, Hungry, Neutral, ComfortablyFull, TooFull, NotSure, Passed }

/// <summary>Anytime: the person opened the question themselves. EndOfDay: the second half of the evening checkout.</summary>
public enum MealMoment { Before, After, Anytime, EndOfDay }

public sealed record FullnessAnswer(DateTimeOffset At, MealMoment Moment, BodyFeeling Feeling);

/// <summary>
/// When to ask "How does your body feel right now?". It comes up now and then around a meal, never at every one.
/// Answers are recorded only and don't change the forecast.
/// </summary>
public static class FullnessQuestion
{
    /// <summary>After any answer or skip, it stays away until this many days later.</summary>
    public const int DaysBetween = 2;

    public const int HoursBeforeMeal = 2;

    /// <summary>
    /// After: a little while after someone said they were hungry, since that leads to eating.
    /// Before: as their largest meal of the day comes up. Salus never asks when anyone ate.
    /// </summary>
    public static MealMoment? Due(OnboardingProfile p, IReadOnlyList<HungerAnswer> hunger, IReadOnlyList<FullnessAnswer> given, DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, p.TimeZone);
        if (given.Count > 0 && (local.Date - TimeZoneInfo.ConvertTime(given.Max(g => g.At), p.TimeZone).Date).Days < DaysBetween) return null;

        if (hunger.MaxBy(h => h.At) is { Answer: PhysicalHunger.Yes } hungry && now - hungry.At <= FollowUps.Until)
            return now - hungry.At >= FollowUps.Delay ? MealMoment.After : null; // they're off to eat, so leave them to it

        var meal = MealHour(p);
        return local.Hour < meal && local.Hour >= Math.Max(meal - HoursBeforeMeal, p.WakeHour) ? MealMoment.Before : null;
    }

    private static int MealHour(OnboardingProfile p) => p.LargestMeal switch
    {
        MealTime.Breakfast => p.WakeHour + 1,
        MealTime.Lunch => 12,
        MealTime.Dinner => 18,
        _ => 21
    };
}
