using CravingForecast.Core.Contracts;

namespace CravingForecast.Core.Presentation;

/// <summary>One thing Salus can say, and what it rests on.</summary>
public sealed record Noticed(string Title, string Detail);

/// <summary>
/// What Insights says, in sentences. A sentence about someone's days appears only when their own check-ins support it.
/// The quiz is a starting point, so it never counts as something Salus has noticed.
/// </summary>
/// <param name="FoundCravings">Whether <c>Main</c> describes a time of day when cravings show up.</param>
public sealed record Noticing(string Summary, Noticed Main, bool FoundCravings, IReadOnlyList<Noticed> More)
{
    /// <summary>
    /// How much has to be known about an hour before Salus calls it a pattern, in check-ins at that hour. One "Yes, it hit"
    /// can add up to 6 to an hour (3, plus half from each neighboring hour), so a single answer is never enough.
    /// </summary>
    public const double Enough = 7;

    /// <summary>However much someone checks in, a couple of days isn't a pattern.</summary>
    public const int FirstDay = 4;

    private const double Strong = 0.5, Quiet = 0.35;

    private sealed record Part(string Plural, string During, Func<int, bool> Covers);

    // The same times of day as OutlookBuilder.PartOfDay, in the order they happen.
    private static readonly Part[] Parts =
    [
        new("Mornings", "in the morning", h => h is >= 5 and < 12),
        new("Afternoons", "in the afternoon", h => h is >= 12 and < 17),
        new("Evenings", "in the evening", h => h is >= 17 and < 21),
        new("Late evenings", "in the late evening", h => h >= 21),
        new("Late nights", "late at night", h => h < 5)
    ];

    /// <summary>Whether someone's own check-ins say enough about this hour.</summary>
    public static bool Knows(ForecastDto f, HourDto h) => f.Day >= FirstDay && h.OwnCount >= Enough;

    /// <summary>The picture beside the words: hills only where someone's own check-ins put them, and low, even ground elsewhere.</summary>
    public static DayCurve Hills(ForecastDto f) =>
        new(f with { Hours = f.Hours.Select(h => h with { Risk = Knows(f, h) ? h.OwnLevel : 0.15 }).ToList() });

    public static Noticing From(ForecastDto f)
    {
        List<(Part Part, HourDto Peak)> strong = [];
        List<Part> some = [], quiet = [], guesses = [];
        foreach (var part in Parts)
        {
            var hours = f.Hours.Where(h => part.Covers(h.Hour)).ToList();
            var known = hours.Where(h => Knows(f, h)).ToList();
            if (known.Count == 0)
            {
                // The baseline is 0 while someone is asleep. A single waking hour isn't worth a sentence.
                if (hours.Count(h => h.Baseline > 0) >= 2) guesses.Add(part);
                continue;
            }
            var peak = known.MaxBy(h => h.OwnLevel)!;
            if (peak.OwnLevel >= Strong) strong.Add((part, peak));
            else if (peak.OwnLevel <= Quiet) quiet.Add(part);
            else some.Add(part);
        }

        var main = strong.Count > 0
            ? new Noticed(strong.Count > 2 && some.Count + quiet.Count + guesses.Count == 0
                    ? "Cravings can show up for you at any time of day."
                    : $"Cravings tend to show up for you {And(strong.Select(s => s.Part.During))}.",
                $"That comes from your own check-ins. The pull is usually strongest around {TimeText.Hour(strong.MaxBy(s => s.Peak.OwnLevel).Peak.Hour)}. If you're hungry then, eat.")
            : guesses.Count == 0 && some.Count + quiet.Count > 0
                ? new Noticed("No part of your day has a strong pull.", "That comes from your own check-ins.")
                : new Noticed("Salus is still learning your days.",
                    "It takes several check-ins around the same time of day before Salus calls something a pattern. There's no hurry.");

        var more = new List<Noticed>();
        if (some.Count > 0) more.Add(new($"{Names(some)} tend to bring a little pull.", "Your check-ins put them in the middle: there, but not strong."));
        if (quiet.Count > 0) more.Add(new($"{Names(quiet)} tend to be quiet for you.", "Your check-ins and answers show little pull then."));
        // Before anything is known, the main sentence already says so.
        if (guesses.Count > 0 && strong.Count + some.Count + quiet.Count > 0)
            more.Add(new($"{Names(guesses)} are still a guess.", "Salus doesn't have enough check-ins to say, so it goes mostly by your quiz."));

        var dropped = f.Rules.Where(r => r.PhasedOut).Select(r => r.Name).ToList();
        if (dropped.Count > 0) more.Add(new("Some early guesses didn't fit.", $"Your answers showed they were off, so Salus let them go: {string.Join("; ", dropped)}."));

        var summary = f.PersonalShare switch
        {
            < 0.1 => "Today's forecast comes mostly from your quiz. Check-ins make it yours.",
            < 0.5 => "Your check-ins are starting to shape the forecast.",
            _ => "Your check-ins now shape most of the forecast."
        };
        return new Noticing(summary, main, strong.Count > 0, more);
    }

    private static string Names(IEnumerable<Part> parts) =>
        And(parts.Select((p, i) => i == 0 ? p.Plural : p.Plural.ToLowerInvariant()));

    private static string And(IEnumerable<string> items)
    {
        var all = items.ToList();
        return all.Count < 2 ? string.Concat(all) : $"{string.Join(", ", all[..^1])} and {all[^1]}";
    }
}
