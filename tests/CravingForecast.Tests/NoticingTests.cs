using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

/// <summary>Insights may only say what someone's own check-ins support, and never as a score.</summary>
public class NoticingTests
{
    private static readonly DateOnly Start = new(2026, 11, 2);

    private static readonly OnboardingProfile Profile = new(7, 23, WorkSchedule.Office, MealTime.Lunch,
        GrazeDriver.Fatigue, SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, Start, "UTC");

    private static ForecastDto On(int day, IEnumerable<CheckIn>? checkIns = null, Dictionary<string, RuleStats>? stats = null) =>
        CravingForecast.Api.Map.Forecast(ForecastEngine.Build(Profile, Start.AddDays(day - 1), null, [.. checkIns ?? []], stats ?? []), null);

    /// <summary>The same rating at the same hour on each of the first few days.</summary>
    private static IEnumerable<CheckIn> Daily(int hour, int level, int days) =>
        Enumerable.Range(0, days).Select(d => new CheckIn(new DateTimeOffset(Start.AddDays(d).ToDateTime(new TimeOnly(hour, 30)), TimeSpan.Zero), level, []));

    private static IEnumerable<string> Words(Noticing n) =>
        new[] { n.Summary, n.Main.Title, n.Main.Detail }.Concat(n.More.SelectMany(m => new[] { m.Title, m.Detail }));

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void Without_check_ins_Salus_says_it_is_still_learning(int day)
    {
        // The quiz alone already predicts craving windows. That isn't something Salus noticed.
        var f = On(day);
        Assert.NotEmpty(f.Zones);
        var n = Noticing.From(f);
        Assert.Equal("Salus is still learning your days.", n.Main.Title);
        Assert.False(n.FoundCravings);
        Assert.Empty(n.More);
        Assert.Contains("mostly from your quiz", n.Summary);
    }

    [Fact]
    public void A_time_of_day_is_named_once_check_ins_support_it()
    {
        var n = Noticing.From(On(14, Daily(15, 8, 8)));
        Assert.True(n.FoundCravings);
        Assert.Equal("Cravings tend to show up for you in the afternoon.", n.Main.Title);
        Assert.Contains("around 3\u00A0PM", n.Main.Detail);
        Assert.Contains("If you're hungry then, eat.", n.Main.Detail);
        Assert.Contains(n.More, m => m.Title == "Mornings, evenings and late evenings are still a guess.");
    }

    [Fact]
    public void The_hills_rise_only_where_check_ins_put_them()
    {
        var flat = Noticing.Hills(On(14));
        Assert.All(Enumerable.Range(6, 17), h => Assert.Equal(0.15, flat.Height(h + 0.5), 3));

        var afternoon = Noticing.Hills(On(14, Daily(15, 8, 8)));
        Assert.Equal(15, Enumerable.Range(6, 17).MaxBy(h => afternoon.Height(h + 0.5)));
        Assert.Equal(0.15, afternoon.Height(9.5), 3);
    }

    [Fact]
    public void A_few_check_ins_are_not_a_pattern() => Assert.False(Noticing.From(On(14, Daily(15, 9, 5))).FoundCravings);

    [Fact]
    public void Many_check_ins_in_the_first_days_are_not_a_pattern() =>
        Assert.False(Noticing.From(On(3, Daily(15, 9, 3).SelectMany(c => Enumerable.Repeat(c, 5)))).FoundCravings);

    [Theory]
    [InlineData(15, 15)]
    [InlineData(15, 16)]
    [InlineData(13, 16)]
    public void One_accurate_answer_is_not_a_pattern(int from, int to)
    {
        var f = ForecastEngine.Build(Profile, Start, null, [], new Dictionary<string, RuleStats>());
        var zone = new DangerZone(from, to, Trigger.Slump, 0.7, Hours.Range(from, to));
        var learned = FeedbackProcessor.Apply(Profile, f, zone, FeedbackVerdict.Accurate, null, new Dictionary<string, RuleStats>()).NewCheckIns;
        Assert.False(Noticing.From(On(14, learned)).FoundCravings);
    }

    [Fact]
    public void Several_times_of_day_share_one_sentence()
    {
        var n = Noticing.From(On(20, [.. Daily(15, 6, 8), .. Daily(21, 8, 8)]));
        Assert.Equal("Cravings tend to show up for you in the afternoon and in the late evening.", n.Main.Title);
        Assert.Contains("around 9\u00A0PM", n.Main.Detail);
    }

    [Fact]
    public void Cravings_all_day_are_not_a_long_list()
    {
        var n = Noticing.From(On(20, new[] { 9, 14, 18, 21 }.SelectMany(h => Daily(h, 7, 9))));
        Assert.Equal("Cravings can show up for you at any time of day.", n.Main.Title);
    }

    [Fact]
    public void Quiet_and_in_between_times_get_their_own_sentences()
    {
        var n = Noticing.From(On(20, [.. Daily(9, 2, 8), .. Daily(18, 4, 8)]));
        Assert.Equal("Salus is still learning your days.", n.Main.Title);
        Assert.Contains(n.More, m => m.Title == "Mornings tend to be quiet for you.");
        Assert.Contains(n.More, m => m.Title == "Evenings tend to bring a little pull.");
    }

    [Fact]
    public void When_every_time_of_day_is_known_and_none_is_strong_it_says_so()
    {
        var n = Noticing.From(On(20, new[] { 9, 14, 18, 21 }.SelectMany(h => Daily(h, 2, 9))));
        Assert.Equal("No part of your day has a strong pull.", n.Main.Title);
        Assert.DoesNotContain(n.More, m => m.Title.Contains("guess"));
    }

    [Fact]
    public void A_guess_that_kept_missing_is_said_to_be_gone()
    {
        var n = Noticing.From(On(5, null, new() { ["slump"] = new RuleStats(0, 8) }));
        var gone = Assert.Single(n.More);
        Assert.Equal("Some early guesses didn't fit.", gone.Title);
        Assert.EndsWith("let them go: Afternoon dip.", gone.Detail);
    }

    [Fact]
    public void A_server_from_before_these_fields_reads_as_still_learning()
    {
        var f = On(20, Daily(15, 9, 12));
        Assert.False(Noticing.From(f with { Hours = f.Hours.Select(h => h with { OwnLevel = 0, OwnCount = 0 }).ToList() }).FoundCravings);
    }

    [Fact]
    public void No_sentence_carries_a_score_or_a_scare()
    {
        var all = from day in new[] { 1, 5, 14, 40 }
                  from level in new[] { 1, 4, 9 }
                  from hour in new[] { 2, 9, 15, 19, 22 }
                  from words in Words(Noticing.From(On(day, Daily(hour, level, Math.Min(day, 12)), new() { ["slump"] = new RuleStats(0, 8) })))
                  select words;
        foreach (var w in all.Distinct())
        {
            Assert.DoesNotContain("%", w);
            // The only number allowed is a clock time.
            Assert.DoesNotMatch(@"\d+(?![\d\u00A0])", w);
            Assert.DoesNotMatch(@"(?i)\b(danger|risk|trust|score|rule|you are an?|good|bad|streak)\b", w);
        }
    }
}
