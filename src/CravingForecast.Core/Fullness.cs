namespace CravingForecast.Core;

/// <summary>The hunger and fullness scale, in words and in order. NotSure is always offered, and Passed means the question was skipped.</summary>
public enum BodyFeeling { VeryHungry, Hungry, Neutral, ComfortablyFull, TooFull, NotSure, Passed }

/// <summary>
/// Anytime: the person opened the question themselves. EndOfDay: the second half of the evening checkout.
/// Before and After, around a meal, aren't asked any more, but saved accounts hold them.
/// </summary>
public enum MealMoment { Before, After, Anytime, EndOfDay }

/// <summary>Recorded only: these don't change the forecast.</summary>
public sealed record FullnessAnswer(DateTimeOffset At, MealMoment Moment, BodyFeeling Feeling);
