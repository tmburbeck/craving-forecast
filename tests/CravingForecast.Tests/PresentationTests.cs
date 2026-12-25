using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

public class PresentationTests
{
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static ForecastDto Forecast(params ZoneDto[] zones) => new(
        Day, 5, "Learning", 0.3, 0.2, [], [], [], zones,
        Enumerable.Range(0, 24).Select(h => new HourDto(h, h is >= 15 and <= 16 ? 0.7 : h == 11 ? 0.4 : 0.1, 0.1, 0, Trigger.Slump)).ToList(),
        null);

    private static readonly ZoneDto Slump = new(15, 16, "3–5 PM", Trigger.Slump, 0.7);

    [Fact]
    public void Before_a_zone_the_headline_says_quiet_until_it_starts()
    {
        var o = OutlookBuilder.For(Forecast(Slump), Day.ToDateTime(new TimeOnly(9, 30)));
        Assert.False(o.InZone);
        Assert.Equal(RiskLevel.Calm, o.Now);
        Assert.Equal("Quiet until about 3\u00A0PM", o.Headline);
        Assert.Contains("Afternoon energy slump", o.Detail);
    }

    [Fact]
    public void A_nudge_is_promised_only_where_notifications_are_on()
    {
        var f = Forecast(Slump) with { NextNudge = new NudgeDto(DateTimeOffset.Now, "", "", [], Slump) };
        var morning = Day.ToDateTime(new TimeOnly(9, 30));
        Assert.DoesNotContain("nudge", OutlookBuilder.For(f, morning).Detail);
        Assert.Contains("A nudge is set for", OutlookBuilder.For(f, morning, nudgesOn: true).Detail);
    }

    [Fact]
    public void Inside_a_zone_the_headline_names_it_and_the_detail_says_when_it_ends()
    {
        var o = OutlookBuilder.For(Forecast(Slump), Day.ToDateTime(new TimeOnly(15, 10)));
        Assert.True(o.InZone);
        Assert.Equal(RiskLevel.Danger, o.Now);
        Assert.Equal("Your afternoon window", o.Headline);
        Assert.Contains("until about 5\u00A0PM", o.Detail);
    }

    [Fact]
    public void A_moderately_risky_hour_outside_a_zone_reads_as_watch()
    {
        var o = OutlookBuilder.For(Forecast(Slump), Day.ToDateTime(new TimeOnly(11, 0)));
        Assert.Equal(RiskLevel.Watch, o.Now);
        Assert.Equal("Right now · Watch", o.Status);
        Assert.Equal("Mostly quiet until about 3\u00A0PM", o.Headline);
    }

    [Fact]
    public void After_the_last_zone_the_rest_of_the_day_is_quiet()
    {
        var o = OutlookBuilder.For(Forecast(Slump), Day.ToDateTime(new TimeOnly(21, 0)));
        Assert.Equal("Quiet for the rest of today", o.Headline);
    }

    [Fact]
    public void Zones_that_wrap_past_midnight_cover_the_early_hours()
    {
        var late = new ZoneDto(22, 1, "10 PM–2 AM", Trigger.Late, 0.8);
        Assert.True(OutlookBuilder.Covers(late, 23));
        Assert.True(OutlookBuilder.Covers(late, 0));
        Assert.False(OutlookBuilder.Covers(late, 12));

        // The engine's own way of saying it, on the 24+ scale.
        var engine = new ZoneDto(23, 24, "11 PM–1 AM", Trigger.Late, 0.8);
        Assert.Equal([0, 23], Enumerable.Range(0, 24).Where(h => OutlookBuilder.Covers(engine, h)));
        Assert.Equal("Your late-evening window", OutlookBuilder.For(Forecast(engine), Day.ToDateTime(new TimeOnly(0, 30))).Headline);
    }

    [Theory]
    [InlineData(0.1, RiskLevel.Calm)]
    [InlineData(0.35, RiskLevel.Watch)]
    [InlineData(0.55, RiskLevel.Danger)]
    public void Risk_levels_use_the_engines_zone_threshold(double risk, RiskLevel expected) =>
        Assert.Equal(expected, Risk.Level(risk));

    [Fact]
    public void Quiz_answers_become_an_onboarding_request()
    {
        var answers = new Dictionary<string, object>
        {
            ["wake"] = 7, ["bed"] = 23, ["sched"] = WorkSchedule.Remote, ["meal"] = MealTime.Dinner,
            ["graze"] = GrazeDriver.Stress, ["skip"] = SkippedMeal.None, ["type"] = CravingType.Salty, ["style"] = NudgeStyle.Snack
        };
        var r = OnboardingQuiz.BuildRequest(answers, [Trigger.Tv], "UTC");
        Assert.Equal(9, OnboardingQuiz.Questions.Count);
        Assert.Equal(WorkSchedule.Remote, r.Schedule);
        Assert.Equal([Trigger.Tv], r.Triggers);
    }

    private static readonly ZoneDto Evening = new(20, 21, "8–10 PM", Trigger.Tv, 0.6);

    [Theory]
    [InlineData(9, "Your afternoon window is next", "Around 3 to 5\u00A0PM. Afternoon energy slump.", "Later today: evening, 8 to 10\u00A0PM.")]
    [InlineData(15, "You're in your afternoon window", "It usually eases around 5\u00A0PM.", "Later today: evening, 8 to 10\u00A0PM.")]
    [InlineData(18, "Your evening window is next", "Around 8 to 10\u00A0PM. Watching TV / scrolling.", null)]
    [InlineData(20, "You're in your evening window", "It usually eases around 10\u00A0PM.", null)]
    [InlineData(22, "No more craving windows today", "Check in any time.", null)]
    public void One_card_says_what_is_next(int hour, string title, string when, string? later)
    {
        var card = OutlookBuilder.CardFor(Forecast(Slump, Evening), Day.ToDateTime(new TimeOnly(hour, 10)));
        Assert.Equal((title, when, later), (card.Title, card.When, card.Later));
    }

    [Theory]
    [InlineData(15, 17, "3 to 5\u00A0PM")]
    [InlineData(11, 13, "11\u00A0AM to 1\u00A0PM")]
    [InlineData(22, 26, "10\u00A0PM to 2\u00A0AM")]
    public void Spans_read_like_speech(int from, int to, string text) => Assert.Equal(text, TimeText.Span(from, to));

    [Fact]
    public void The_card_offers_ideas_only_for_the_window_they_were_made_for()
    {
        var morning = Day.ToDateTime(new TimeOnly(9, 0));
        var f = Forecast(Slump, Evening) with { NextNudge = new NudgeDto(DateTimeOffset.Now, "", "", ["An idea"], Slump) };
        Assert.Equal(["An idea"], OutlookBuilder.CardFor(f, morning).Ideas);
        Assert.Empty(OutlookBuilder.CardFor(f with { NextNudge = f.NextNudge! with { Zone = Evening } }, morning).Ideas);
    }

    [Theory]
    [InlineData(8, "An easy stretch", "8\u00A0in the morning")]
    [InlineData(11, "A little pull", "11\u00A0in the morning")]
    [InlineData(16, "Your afternoon window", "If you're hungry, eat.")]
    [InlineData(24, "An easy stretch", "midnight")]
    public void Looking_along_the_day_describes_that_hour_in_words(int hour, string headline, string detail)
    {
        var at = OutlookBuilder.At(Forecast(Slump), hour);
        Assert.Equal(headline, at.Headline);
        Assert.Contains(detail, at.Detail);
        Assert.DoesNotContain("%", at.Detail);
    }

    [Fact]
    public void The_day_curve_peaks_with_the_forecast_and_stays_between_its_hours()
    {
        var curve = new DayCurve(Forecast(Slump));
        Assert.Equal(24, curve.LastHour);
        var peak = Enumerable.Range(0, 181).Select(i => 6 + i / 10.0).MaxBy(curve.Height);
        Assert.InRange(peak, 15, 17);
        for (var h = 6.0; h <= 24; h += 0.05) Assert.InRange(curve.Height(h), 0.1 - 1e-9, 0.7 + 1e-9);
        Assert.Equal(0, curve.Along(3));
        Assert.Equal(1, curve.Along(24));
    }

    [Fact]
    public void The_day_curve_runs_past_midnight_only_when_cravings_do()
    {
        var f = Forecast(Slump);
        var late = f with { Hours = f.Hours.Select(h => h.Hour == 1 ? h with { Risk = 0.5 } : h).ToList() };
        Assert.Equal(26, new DayCurve(late).LastHour);
    }

    [Theory]
    [InlineData(1, "Barely there")]
    [InlineData(4, "Just noticeable")]
    [InlineData(5, "A steady pull")]
    [InlineData(8, "Strong")]
    [InlineData(10, "Hard to ignore")]
    public void A_craving_is_described_in_words_not_numbers(int level, string words)
    {
        Assert.Equal(words, CheckInScale.Word(level));
        Assert.False(CheckInScale.ShowNumbers);
    }

    [Fact]
    public void Each_pair_of_levels_shares_one_word_so_nobody_has_to_pick_between_two_numbers()
    {
        var words = Enumerable.Range(1, 10).Select(CheckInScale.Word).ToList();
        Assert.Equal(5, words.Distinct().Count());
        for (var level = 1; level < 10; level += 2) Assert.Equal(CheckInScale.Word(level), CheckInScale.Word(level + 1));
        Assert.All(words, w => Assert.DoesNotMatch(@"\d", w));
    }

    [Fact]
    public void The_sea_breathes_for_four_seconds_each_way_and_never_jumps()
    {
        foreach (var swell in new[] { Swell.Back, Swell.Middle, Swell.Front })
        {
            var edge = swell.Crest(swell.Length * 2)[1..].Split('L').Select(p => p.Split(' ')[1]).ToArray();
            var repeat = (int)swell.Length / 10;
            Assert.Equal(edge[..repeat], edge[repeat..(repeat * 2)]);

            Assert.Equal(0, swell.At(0).Up, 6);
            Assert.True(swell.At(Swell.Breath).Up > swell.At(Swell.Breath / 2).Up);
            Assert.Equal(0, swell.At(Swell.Breath * 2).Up, 6);
            Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(swell.At(i * .37).Left, 0, swell.Length));
        }
        Assert.True(Swell.BreathingIn(1));
        Assert.False(Swell.BreathingIn(5));
        Assert.True(Swell.BreathingIn(9));
    }

    [Fact]
    public void The_hills_on_Insights_stay_inside_their_picture()
    {
        foreach (var pull in new[] { 0, .15, 1 })
        {
            var day = DayLandscape.Example with { Hours = [.. DayLandscape.Example.Hours.Select(h => h with { Risk = pull })] };
            var heights = PatternLand.Ridge(new DayCurve(day))[1..].Split('L').Select(p => double.Parse(p.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture));
            Assert.All(heights, y => Assert.InRange(y, 0, PatternLand.Height));
        }
    }
}
