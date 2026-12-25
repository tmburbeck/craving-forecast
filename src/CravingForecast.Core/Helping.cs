using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Core;

/// <summary>What someone can say helped. The first four are about eating, and never about which food or how much.</summary>
public enum Help { WhatIWanted, NoRush, Company, InTime, Time, Moving, Talking, Hobby, Rest, Eating }

/// <summary>
/// "What's been helping": the person's own answers, given back to them. Salus asks only after a follow-up that went well,
/// and lists what was said without counting it. Eating is always one of the answers.
/// </summary>
public static class Helping
{
    /// <summary>Tastes and seasons change, so an answer leaves the list after this long.</summary>
    public static readonly TimeSpan Remembered = TimeSpan.FromDays(90);

    public const int Most = 4;

    /// <summary>Whether a follow-up went well enough to ask what helped. Anything else is left alone.</summary>
    public static bool Asks(FollowUpAnswer? answer) => answer is FollowUpAnswer.Better or FollowUpAnswer.Weaker;

    public static IReadOnlyList<Help> AnswersFor(LoopChoice choice) => choice == LoopChoice.Ate
        ? [Help.WhatIWanted, Help.NoRush, Help.Company, Help.InTime]
        : [Help.Time, Help.Moving, Help.Talking, Help.Hobby, Help.Rest, Help.Eating];

    /// <summary>Someone's own go-tos to offer as answers. After eating there are none, so nobody is asked which food it was.</summary>
    public static IReadOnlyList<string> OwnFor(LoopChoice choice, GoTos? goTos) => choice == LoopChoice.Ate ? [] : goTos?.Activities ?? [];

    /// <summary>What turned up on the most days comes first, then the latest. Null when there's nothing to show.</summary>
    public static HelpingDto? For(IEnumerable<CravingLoop> loops, GoTos? goTos, TimeZoneInfo zone, DateTimeOffset now)
    {
        // A go-to that was removed is gone from here too.
        var said = loops.Where(l => now - l.At <= Remembered)
            .Select(l => (l.At, Ate: l.Choice == LoopChoice.Ate, Text: l.Helped is { } help ? HelpText.Of(help)
                : OwnFor(l.Choice, goTos).FirstOrDefault(own => string.Equals(own, l.HelpedOwn, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Text is not null).ToList();
        IReadOnlyList<string> List(bool ate) => [.. said.Where(x => x.Ate == ate).GroupBy(x => x.Text!)
            .OrderByDescending(g => g.Select(x => TimeZoneInfo.ConvertTime(x.At, zone).Date).Distinct().Count()).ThenByDescending(g => g.Max(x => x.At))
            .Take(Most).Select(g => g.Key)];
        return said.Count == 0 ? null : new(List(false), List(true));
    }
}
