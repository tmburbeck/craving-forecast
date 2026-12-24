namespace CravingForecast.Core;

public enum PhysicalHunger { Yes, No, NotSure }

/// <summary>What someone chose after the wave. Every choice, eating included, completes the loop.</summary>
public enum LoopChoice { Ate, Waited, Skipped }

/// <summary>
/// The one-tap follow-up. After eating: Better, Same, NotAsGood or NotSure than expected.
/// Otherwise, how the craving is now: Stronger, Same or Weaker. Passed means the question was skipped.
/// </summary>
public enum FollowUpAnswer { Better, Same, NotAsGood, NotSure, Stronger, Weaker, Passed }

public sealed record HungerAnswer(DateTimeOffset At, PhysicalHunger Answer);

/// <summary>One craving someone rode the wave with. Level is the pull at the start, if they gave one.</summary>
public sealed record CravingLoop(Guid Id, DateTimeOffset At, LoopChoice Choice, int? Level = null, FollowUpAnswer? After = null);

/// <summary>Whether someone lets Salus keep the answers <see cref="FollowUps"/> and the hunger question collect, and since when.</summary>
public sealed record AnswerConsent(bool Keep, DateTimeOffset At);

/// <summary>
/// The question that closes a loop. These answers are recorded only: they don't change the forecast,
/// because nobody knows yet whether they predict anything.
/// </summary>
public static class FollowUps
{
    /// <summary>Long enough for a meal or a craving to settle.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(20);

    /// <summary>After this, a memory says more about the day than about the moment, so Salus lets it go.</summary>
    public static readonly TimeSpan Until = TimeSpan.FromHours(4);

    /// <summary>The loop to ask about now, or null. Only ever the latest one, so questions never pile up.</summary>
    public static CravingLoop? Due(IReadOnlyList<CravingLoop> loops, DateTimeOffset now) =>
        loops.MaxBy(l => l.At) is { After: null } latest && now - latest.At >= Delay && now - latest.At <= Until ? latest : null;

    public static IReadOnlyList<FollowUpAnswer> AnswersFor(LoopChoice choice) => choice == LoopChoice.Ate
        ? [FollowUpAnswer.Better, FollowUpAnswer.Same, FollowUpAnswer.NotAsGood, FollowUpAnswer.NotSure]
        : [FollowUpAnswer.Stronger, FollowUpAnswer.Same, FollowUpAnswer.Weaker];

    public static bool Fits(LoopChoice choice, FollowUpAnswer answer) => answer == FollowUpAnswer.Passed || AnswersFor(choice).Contains(answer);
}
