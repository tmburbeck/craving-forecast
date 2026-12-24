using System.Text.RegularExpressions;
using CravingForecast.Core;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

/// <summary>Tips add something, with a source. They never set an amount, rank a food, promise a cure or tie moving to eating.</summary>
public class DailyTipTests
{
    private static readonly Regex Never = new(
        @"\d|\b(calorie\w*|weigh\w*|pounds?|kilos?|burn\w*|earn\w*|portion\w*|servings?|spoonfuls?|handfuls?|cupfuls?|slim\w*|diet\w*|instead|avoid|limit|only|less food|swap|better|best|bad|junk|guilt\w*|clean|superfood\w*|should|must|goal|target|streak|prevents?|cures?|treats?|heals?|boosts?|detox\w*|proven|cravings?|appetite)\b",
        RegexOptions.IgnoreCase);

    [Fact]
    public void Every_tip_keeps_to_the_rules()
    {
        foreach (var tip in DailyTips.All)
            foreach (var text in new[] { tip.Text, tip.Try })
                Assert.False(Never.IsMatch(text), $"\"{Never.Match(text)}\" in: {text}");
    }

    [Fact]
    public void Every_tip_has_a_source_and_says_how_sure_it_is()
    {
        foreach (var tip in DailyTips.All)
        {
            Assert.True(Uri.TryCreate(tip.Url, UriKind.Absolute, out var url) && url.Scheme == "https", tip.Url);
            Assert.NotEmpty(tip.Source);
            // Studies that only saw a link can't be worded as a cause.
            if (tip.Evidence == Evidence.Linked) Assert.Matches("linked with|tend to report", tip.Text);
        }
    }

    [Fact]
    public void A_month_passes_before_a_tip_comes_back_and_moving_is_mixed_in()
    {
        Assert.True(DailyTips.All.Count >= 30);
        Assert.Equal(DailyTips.All.Count, DailyTips.All.Select(t => t.Text).Distinct().Count());
        var day = new DateOnly(2026, 12, 24);
        Assert.Equal(DailyTips.All.Count, Enumerable.Range(0, DailyTips.All.Count).Select(i => DailyTips.For(day.AddDays(i))).Distinct().Count());
        Assert.Equal(DailyTips.For(day), DailyTips.For(day.AddDays(DailyTips.All.Count)));
    }

    [Fact]
    public void Hunger_on_the_scale_always_means_eat_and_no_answer_is_praised()
    {
        Assert.StartsWith("Then eat.", FullnessText.Reply(BodyFeeling.VeryHungry));
        Assert.StartsWith("Then eat.", FullnessText.Reply(BodyFeeling.Hungry, GlpText.QuietHint));
        Assert.Equal(FullnessText.Reply(BodyFeeling.Neutral), FullnessText.Reply(BodyFeeling.ComfortablyFull));
        Assert.Contains("eating is a good answer", FullnessText.Reply(BodyFeeling.NotSure));
        // With a medicine that keeps hunger quiet, neutral doesn't mean there's no need to eat.
        Assert.Equal(GlpText.QuietHint, FullnessText.Reply(BodyFeeling.Neutral, GlpText.QuietHint));
        Assert.Null(FullnessText.Reply(BodyFeeling.Passed));
    }
}
