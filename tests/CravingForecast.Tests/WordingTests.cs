using System.Text.RegularExpressions;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

/// <summary>
/// Salus is for people who are tired of counting and tracking, so its words can't count, limit, scare or label.
/// These tests hold that line where a test can. Limits and amounts are checked in tips only, so read page text yourself. Code names such as RiskLevel.Danger are fine.
/// </summary>
public class WordingTests
{
    private static readonly DateOnly Day = new(2026, 11, 20);

    private static OnboardingProfile Profile(CravingType type, NudgeStyle style) => new(7, 23, WorkSchedule.Office, MealTime.Dinner,
        GrazeDriver.Boredom, SkippedMeal.None, [Trigger.Slump], type, style, Day, "UTC");

    private static readonly OnboardingProfile Night = Profile(CravingType.Both, NudgeStyle.Mix) with { WakeHour = 16, BedHour = 8, Schedule = WorkSchedule.Night };

    private static IEnumerable<OnboardingProfile> EveryProfile() =>
        from type in Enum.GetValues<CravingType>() from style in Enum.GetValues<NudgeStyle>() select Profile(type, style);

    private static IEnumerable<string> EveryTip() =>
        (from p in EveryProfile() from t in Enum.GetValues<Trigger>() from dark in new[] { false, true } from tip in NudgePlanner.TipsFor(p, t, dark: dark) select tip).Distinct();

    private static IEnumerable<Nudge> EveryNudge() =>
        from p in EveryProfile()
        from t in Enum.GetValues<Trigger>()
        let zone = new DangerZone(15, 16, t, 0.7, [15, 16])
        from quiet in new[] { false, true }
        from n in NudgePlanner.Plan(p, new Forecast(Day, 5, "Learning", 0.3, 0.2, [], [], [], [], [zone]), quiet)
        select n;

    [Fact]
    public void Patterns_name_a_time_of_day_never_the_person()
    {
        // "Boredom Grazer" or "Weekend Drifter" says who you are; "Quiet time at home" says when.
        foreach (var name in ArchetypeCatalog.All.Select(a => a.Name))
            Assert.DoesNotMatch(@"(?i)\b(?!hunger|later|after)\w+(er|or)\b", name);
    }

    [Fact]
    public void Someone_inside_a_craving_window_is_told_to_eat_if_hungry()
    {
        var zone = new ZoneDto(15, 16, "3–5 PM", Trigger.Slump, 0.7);
        var o = OutlookBuilder.For(new ForecastDto(Day, 5, "Learning", 0.3, 0.2, [], [], [], [zone], [], null), Day.ToDateTime(new TimeOnly(15, 0)));
        Assert.Contains("If you're hungry, eat.", o.Detail);
    }

    [Theory]
    [InlineData(14, "Next craving window at 3\u00A0PM")] // 2:30 PM: the nudge has gone out, the window hasn't started
    [InlineData(15, "No more craving windows after this one")]
    [InlineData(18, "No more craving windows today")]
    public void Today_never_says_the_windows_are_over_when_one_is_about_to_start(int hour, string title)
    {
        var f = new ForecastDto(Day, 5, "Learning", 0.3, 0.2, [], [], [], [new ZoneDto(15, 16, "3–5 PM", Trigger.Slump, 0.7)], [], null);
        Assert.Equal(title, OutlookBuilder.WithoutNudge(f, Day.ToDateTime(new TimeOnly(hour, 30))));
    }

    [Fact]
    public void Tips_never_set_a_portion_or_limit_food()
    {
        Assert.NotEmpty(EveryTip());
        foreach (var tip in EveryTip())
        {
            Assert.DoesNotMatch(@"\d", tip);
            Assert.DoesNotMatch(new Regex(@"\b(cups?|portion\w*|calorie\w*|instead|wait it out|distract\w*|limit|only|one treat|put the bag away|close the kitchen|brush your teeth|resist|avoid|guilt\w*|healthy|better)\b", RegexOptions.IgnoreCase), tip);
        }
    }

    [Fact]
    public void Every_nudge_tells_a_hungry_person_to_eat_before_it_offers_anything_else()
    {
        Assert.NotEmpty(EveryNudge());
        foreach (var n in EveryNudge())
        {
            var eat = n.Body.IndexOf("If you're hungry, eat.", StringComparison.Ordinal);
            Assert.True(eat >= 0, n.Body);
            Assert.True(eat < n.Body.IndexOf(n.Tips[0], StringComparison.Ordinal), n.Body);
        }
    }

    [Fact]
    public void The_GLP_1_mode_sets_no_amounts_and_never_praises_eating_less()
    {
        string[] texts =
        [
            GlpText.QuietHint, GlpText.ReturningHint, GlpText.WorthACall, MealReminders.Body,
            .. Enum.GetValues<GlpStage>().SelectMany(g => GlpText.Ideas(g).Append(GlpText.Lead(g)).Append(GlpText.Forecast(g))),
            .. Enum.GetValues<Comfort>().Select(c => GlpText.Reply(c) ?? "")
        ];
        foreach (var text in texts)
        {
            Assert.DoesNotMatch(@"\d", text);
            Assert.DoesNotMatch(new Regex(@"\b(weight|weigh|kilos?|pounds?|lose|losing|loss|calorie\w*|portion\w*|eat(ing)? less|great job|well done|progress|results|inject\w*|on track|regain\w*|fail\w*)\b", RegexOptions.IgnoreCase), text);
        }
        // Coming off the medicine is when hunger returns, so that's where it has to say to eat.
        Assert.Contains("If you're hungry, eat.", GlpText.Lead(GlpStage.Stopped));
        // A notification can be read by anyone near the phone.
        Assert.DoesNotMatch(new Regex("glp|medic|prescri|dose|wegovy|zepbound", RegexOptions.IgnoreCase), MealReminders.Title + MealReminders.Body);
    }

    [Fact]
    public void No_follow_up_answer_gets_better_thanks_than_another()
    {
        foreach (var a in Enum.GetValues<FollowUpAnswer>().Where(a => a is not (FollowUpAnswer.Passed or FollowUpAnswer.Stronger)))
            Assert.Equal("Noticed. Thanks.", LoopText.Thanks(a));
        Assert.EndsWith("If you're hungry, eat.", LoopText.Thanks(FollowUpAnswer.Stronger));
    }

    [Fact]
    public void The_hunger_note_is_worded_exactly() =>
        Assert.Equal("Salus won't ask you to resist physical hunger. If you're hungry, eat.", Notes.Hunger);

    [Fact]
    public void Shared_wording_never_scares_or_labels()
    {
        var zone = new ZoneDto(15, 16, "3–5 PM", Trigger.Slump, 0.7);
        ForecastDto Dto(params ZoneDto[] zones) => new(Day, 5, "Learning", 0.3, 0.2, [], [], [], zones, [], null);
        var outlooks = new[] { 9, 15, 21 }.Select(h => OutlookBuilder.For(Dto(zone), Day.ToDateTime(new TimeOnly(h, 0))));
        var factors = from day in Enum.GetValues<DayOfWeek>()
                      from sleep in Enum.GetValues<SleepQuality>()
                      from activity in Enum.GetValues<ActivityLevel>()
                      from f in ContextSignals.For(Profile(CravingType.Both, NudgeStyle.Mix), day, new DailyContext(Day, sleep, true, activity))
                      select f.Label;

        string[] texts =
        [
            .. outlooks.SelectMany(o => new[] { o.Status, o.Headline, o.Detail }),
            .. EveryNudge().SelectMany(n => new[] { n.Title, n.Body }),
            .. factors,
            .. ArchetypeCatalog.All.SelectMany(a => a.Windows(Profile(CravingType.Both, NudgeStyle.Mix)).Select(w => w.Name).Append(a.Name).Append(a.Description)),
            .. new[] { 1, 5, 10, 20 }.Select(PersonalizationSchedule.Phase),
            TodayText.Explore, TodayText.More, TodayText.Tip, TodayText.Fullness, TodayText.HeadsUps, TodayText.HeadsUpsBody, TodayText.FromQuiz,
            CheckoutText.Question, CheckoutText.Lead, CheckoutText.None, CheckoutText.Done, CheckoutText.Skip, CheckoutText.PushTitle, CheckoutText.PushBody,
            .. Enum.GetValues<DayPart>().Select(CheckoutText.Of),
            LoopText.AskTitle, LoopText.AskBody, LoopText.AskSmall, LoopText.AskAgain,
            SleepText.Why, SleepText.Kind, .. SleepText.Answers.Select(SleepText.Of),
            FullnessText.Question, .. Enum.GetValues<MealMoment>().Select(FullnessText.Lead),
            .. Enum.GetValues<BodyFeeling>().SelectMany(b => new[] { FullnessText.Of(b), FullnessText.Reply(b) ?? "" }),
            .. DailyTips.All.SelectMany(t => new[] { t.Text, t.Try }),
            CueText.SoundsLikeHunger, CueText.LastAte,
            .. Enum.GetValues<Cue>().Select(CueText.Of),
            .. Enum.GetValues<Mood>().Select(CueText.Of),
            .. LoopText.Choices.Values,
            HelpText.Title, HelpText.Cravings, HelpText.Eating, HelpText.Small, HelpText.Optional, .. Enum.GetValues<Help>().Select(HelpText.Of),
            .. Enum.GetValues<LoopChoice>().Select(HelpText.Question),
            .. Enum.GetValues<LoopChoice>().Select(LoopText.Question),
            .. Enum.GetValues<FollowUpAnswer>().Select(LoopText.Answer),
            .. Enum.GetValues<FollowUpAnswer>().Select(a => LoopText.Thanks(a) ?? ""),
            GlpText.Question, GlpText.Change, GlpText.QuietHint, GlpText.ReturningHint, GlpText.WorthACall, MealReminders.Title, MealReminders.Body,
            .. Enum.GetValues<GlpStage>().SelectMany(g => GlpText.Ideas(g).Append(GlpText.Label(g)).Append(GlpText.Lead(g)).Append(GlpText.Forecast(g))),
            .. Enum.GetValues<Comfort>().SelectMany(c => new[] { GlpText.Answer(c), GlpText.Reply(c) ?? "" }),
            .. OnboardingQuiz.Questions.SelectMany(q => q.Options.Select(o => o.Label).Append(q.Text).Append(AnswersText.Short(q.Key))),
            AccountText.Title, AccountText.Link, AccountText.DataTitle, AccountText.DataLead, AccountText.DataCare, AccountText.PasswordTitle, AccountText.PasswordLead, AccountText.Saved,
            AnswersText.Title, AnswersText.Lead, AnswersText.Offer, AnswersText.Saved, AnswersText.SameHour, AnswersText.NewZone("Europe/Paris"),
            GoToText.Title, GoToText.Lead, GoToText.Offer, GoToText.Foods, GoToText.FoodsExample, GoToText.Activities, GoToText.ActivitiesExample, GoToText.Privacy, GoToText.Full,
            ChoicesText.Title, ChoicesText.HeadsUps, ChoicesText.Checkout, ChoicesText.Pause, ChoicesText.Resume,
            .. ArchetypeCatalog.All.SelectMany(a => { var n = NightNames.For(Night, a); return n.Windows(Night).Select(w => NightNames.For(Night, w).Name).Append(n.Name).Append(n.Description); })
        ];
        foreach (var text in texts) AssertCalm(text);
    }

    /// <summary>Reads the web and phone apps' source, since most of their wording lives in the pages themselves.</summary>
    [Fact]
    public void Web_and_phone_pages_never_scare_or_label()
    {
        var web = Path.Combine(RepoRoot(), "src", "CravingForecast.Web");
        string[] files =
        [
            .. Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories),
            .. Directory.EnumerateFiles(Path.Combine(web, "Services"), "*.cs"),
            // The phone app's other screens join this list as they get the new wording.
            .. new[] { "SplashPage.cs", "WelcomePage.cs", "AccountPage.cs", "OnboardingPage.cs", "HomePage.cs", "TodayView.cs", "LandscapeView.cs", "CheckInPage.cs", "ChoicesView.cs", "FlowerView.cs", "SeaView.cs", "InsightsView.cs", "DeleteAccountPage.cs", "GlpPage.cs", "VestaPage.cs", "PhoneSettingsView.cs", "QuizAnswersPage.cs", "GoTosPage.cs" }.Select(f => Path.Combine(RepoRoot(), "src", "CravingForecast.Mobile", "Pages", f)),
            Path.Combine(web, "wwwroot", "index.html"),
            Path.Combine(web, "wwwroot", "manifest.webmanifest"),
            Path.Combine(RepoRoot(), "src", "CravingForecast.Api", "Program.cs"),
            Path.Combine(RepoRoot(), "src", "CravingForecast.Api", "Email.cs")
        ];
        Assert.True(files.Length > 20);
        foreach (var file in files.Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            foreach (var line in File.ReadLines(file))
            {
                var words = CodeNames.Replace(line, "");
                Assert.False(Scary.IsMatch(words), $"{Path.GetFileName(file)}: {line.Trim()}");
            }
    }

    private static readonly Regex Scary = new(@"\b(danger\w*|risk\w*|flagged|disorder\w*|symptom\w*|patients?|diagnosed|impulse control|willpower|decision fatigue|ghrelin|leptin)\b", RegexOptions.IgnoreCase);

    /// <summary>Names only the code uses (types, properties, style classes and colours), and the helpline's own name.</summary>
    private static readonly Regex CodeNames = new(@"RiskLevel\.Danger|RiskLevel|RiskChart|Risk\.\w+|\w+\.Risk\b|Theme\.Danger(Text)?|_risk\b|--danger(-text)?|""danger-text""|class=""[^""]*""|National Alliance for Eating Disorders");

    private static void AssertCalm(string text) => Assert.False(Scary.IsMatch(text), text);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CravingForecast.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repository folder.");
    }
}
