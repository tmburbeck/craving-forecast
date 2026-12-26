using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Tests;

/// <summary>The weekly look back says only what someone's own answers from the last full week support.</summary>
public class WeeklyTests
{
    private static readonly DateOnly Monday = new(2026, 6, 1);   // the week looked back on
    private static readonly DateOnly Today = Monday.AddDays(9);  // the Wednesday after it

    private static CheckIn At(int day, int hour, int level = 7, Cue[]? cues = null, Mood? mood = null, CheckInSource source = CheckInSource.User) =>
        new(new DateTimeOffset(Monday.AddDays(day).ToDateTime(new TimeOnly(hour, 15)), TimeSpan.Zero), level, [], 1, source, cues, mood);

    private static StoryDto Story(IEnumerable<CheckIn> checkIns, params DailyContext[] days) =>
        WeeklyStory.For(new([.. checkIns], days, [], [], [], []), TimeZoneInfo.Utc, Today);

    private static StorySlide Slide(StoryDto story, StoryScene scene) => story.Slides.Single(s => s.Scene == scene);

    private static DailyContext Slept(int day, SleepQuality sleep) => new(Monday.AddDays(day), sleep);

    [Theory]
    [InlineData(7)] // the Monday right after
    [InlineData(13)] // that Sunday
    public void The_week_runs_Monday_to_Sunday_and_changes_on_Monday(int today) =>
        Assert.Equal((Monday, Monday.AddDays(6)), WeeklyStory.Week(Monday.AddDays(today)));

    [Fact]
    public void Too_few_days_make_no_story_however_many_answers_they_hold() =>
        Assert.Empty(Story([At(0, 15), At(0, 16), At(0, 20), At(1, 15), At(1, 16)]).Slides);

    [Theory]
    [InlineData("Asia/Tokyo")]
    [InlineData("Europe/Paris")]
    [InlineData("Pacific/Honolulu")]
    public void A_trip_leaves_last_week_as_it_was(string to)
    {
        // Afternoons and one late evening at home in New York, so the days have to hold too.
        var home = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        CheckIn There(int day, int hour) => new(new DateTimeOffset(Monday.AddDays(day).ToDateTime(new TimeOnly(hour, 15)), TimeSpan.FromHours(-4)), 7, []);
        CheckIn[] checkIns = [There(0, 0), There(1, 15), There(2, 15), There(3, 15), There(6, 23)];
        var before = WeeklyStory.For(new(checkIns, [], [], [], [], []), home, Today);
        var after = WeeklyStory.For(new(Moved.Freeze(checkIns, home), [], [], [], [], []), TimeZoneInfo.FindSystemTimeZoneById(to), Today);

        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon])], Slide(before, StoryScene.When).Lines);
        Assert.Equal(Slide(before, StoryScene.When).Lines, Slide(after, StoryScene.When).Lines);
        Assert.Equal(Slide(before, StoryScene.When).Hills!, Slide(after, StoryScene.When).Hills!);
        Assert.All(Moved.Freeze(checkIns, home), c => Assert.Equal(TimeZoneInfo.ConvertTime(c.At, home).DateTime, c.LocalIn(TimeZoneInfo.Utc)));
    }

    [Fact]
    public void Answers_outside_the_week_do_not_count() =>
        Assert.Empty(Story([At(-1, 15), At(0, 15), At(1, 15), At(7, 15), At(8, 15)]).Slides);

    [Fact]
    public void Every_story_opens_shows_when_praises_something_and_ends_on_one_focus()
    {
        Assert.Equal([StoryScene.Opening, StoryScene.When, StoryScene.Working, StoryScene.Focus], Story([At(0, 15), At(1, 15), At(2, 15)]).Slides.Select(s => s.Scene));
        Assert.Equal([StoryScene.Opening, StoryScene.When, StoryScene.Working, StoryScene.Focus], Story([At(0, 15, 1), At(1, 15, 1), At(2, 15, 1)]).Slides.Select(s => s.Scene));
    }

    [Fact]
    public void It_names_the_time_of_day_cravings_came_on_the_most_days_and_draws_it_highest()
    {
        // One busy morning doesn't outweigh three afternoons.
        var when = Slide(Story([At(0, 8), At(0, 9), At(0, 10), At(0, 11), At(0, 15), At(1, 15), At(3, 14)]), StoryScene.When);
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon])], when.Lines);
        Assert.Equal([1 / 3.0, 1, 0, 0], when.Hills!);
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon, DayPart.Evening])], Slide(Story([At(0, 15), At(1, 15), At(2, 18), At(3, 18)]), StoryScene.When).Lines);
        Assert.Equal([WeeklyText.AnyTime], Slide(Story([At(0, 8), At(1, 15), At(2, 18)]), StoryScene.When).Lines);
    }

    [Fact]
    public void The_evening_checkout_counts_too()
    {
        var story = Story(new[] { 0, 2, 4 }.Select(d => At(d, 18, source: CheckInSource.Feedback)));
        Assert.Equal([WeeklyText.Mostly([DayPart.Evening])], Slide(story, StoryScene.When).Lines);
        Assert.Equal([WeeklyText.LookedBack], Slide(story, StoryScene.Working).Lines);
    }

    [Fact]
    public void The_small_hours_belong_to_the_night_before() =>
        Assert.Equal([WeeklyText.Mostly([DayPart.Night])], Slide(Story([At(5, 1), At(6, 1), At(7, 1)]), StoryScene.When).Lines); // the last is early on the next Monday

    [Fact]
    public void Times_are_read_in_the_persons_own_time_zone()
    {
        // 1 AM UTC is the evening before in Chicago.
        var story = WeeklyStory.For(new([At(1, 1), At(2, 1), At(3, 1)], [], [], [], [], []), TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"), Today);
        Assert.Equal([WeeklyText.Mostly([DayPart.Evening])], Slide(story, StoryScene.When).Lines);
    }

    [Fact]
    public void A_quiet_week_is_said_plainly_and_changes_nothing()
    {
        var story = Story([At(0, 15, 2), At(1, 15, 1), At(2, 15, 3)]);
        Assert.Equal([WeeklyText.Quiet], Slide(story, StoryScene.When).Lines);
        Assert.Equal([WeeklyText.Noticed], Slide(story, StoryScene.Working).Lines);
        Assert.Equal(WeeklyText.Of(new(FocusKind.Quiet)).Title, Slide(story, StoryScene.Focus).Title);
        Assert.False(story.Offer);
    }

    [Fact]
    public void What_was_often_there_gets_clouds_and_hunger_comes_first()
    {
        var story = Story([At(0, 20, cues: [Cue.Tv, Cue.LongGap]), At(1, 20, cues: [Cue.Tv, Cue.LongGap]), At(2, 20, cues: [Cue.Tv], mood: Mood.Stressed)]);
        var around = Slide(story, StoryScene.Around);
        Assert.Equal([WeeklyText.CloudSizes], around.Lines); // the next slide explains the hunger
        Assert.Equal([WeeklyText.AfterLongGaps], Slide(story, StoryScene.Rhythm).Lines);
        Assert.Equal([new(CueText.Of(Cue.Tv), 2), new(CueText.Of(Cue.LongGap), 2), new("Stressed", 1)], around.Clouds!);
        Assert.Equal(WeeklyText.Of(new(FocusKind.EatEarlier, DayPart.Evening)), (Slide(story, StoryScene.Focus).Title, Slide(story, StoryScene.Focus).Lines[0]));

        Assert.Equal([WeeklyText.Around(Mood.Stressed)], Slide(Story([At(0, 20, mood: Mood.Stressed), At(1, 20, mood: Mood.Stressed), At(2, 20)]), StoryScene.Around).Lines);
        // On one day only, or calm, isn't worth a slide.
        Assert.DoesNotContain(Story([At(0, 19, cues: [Cue.Tv]), At(0, 20, cues: [Cue.Tv]), At(1, 20, mood: Mood.Calm), At(2, 20, mood: Mood.Calm)]).Slides, s => s.Scene == StoryScene.Around);
    }

    [Fact]
    public void Sleep_gets_a_slide_only_when_the_pull_was_clearly_stronger_after_short_nights()
    {
        var sleep = new[] { Slept(0, SleepQuality.Poor), Slept(1, SleepQuality.Poor), Slept(2, SleepQuality.Good) };
        bool Said(params CheckIn[] checkIns) => Story(checkIns, sleep).Slides.Any(s => s.Scene == StoryScene.Sleep);
        Assert.True(Said(At(0, 15, 8), At(1, 15, 9), At(2, 15, 5), At(3, 15, 5)));
        Assert.False(Said(At(0, 15, 6), At(1, 15, 6), At(2, 15, 5), At(3, 15, 6)));
        Assert.False(Said(At(0, 15, 9), At(2, 15, 5), At(3, 15, 5))); // one such day
        // The checkout doesn't say how strong a craving was.
        Assert.False(Said(At(0, 15), At(1, 15), At(2, 15, 2, source: CheckInSource.Feedback), At(3, 15, 2, source: CheckInSource.Feedback)));
    }

    [Fact]
    public void A_clear_change_from_the_week_before_is_mentioned_but_never_praised()
    {
        CheckIn[] Weeks(int before, int now) => [At(-7, 15, before), At(-6, 15, before), At(-5, 15, before), At(0, 15, now), At(1, 15, now), At(2, 15, now)];
        Assert.Contains(WeeklyText.Lighter, Slide(Story(Weeks(8, 5)), StoryScene.When).Lines);
        Assert.Contains(WeeklyText.Louder, Slide(Story(Weeks(5, 8)), StoryScene.When).Lines);
        Assert.Single(Slide(Story(Weeks(6, 7)), StoryScene.When).Lines);
        Assert.Equal(Slide(Story(Weeks(5, 5)), StoryScene.Working).Lines, Slide(Story(Weeks(8, 5)), StoryScene.Working).Lines);
        // A medicine that quiets hunger can make a week look lighter, so that's left alone and the focus is on eating.
        var quieted = WeeklyStory.For(new(Weeks(8, 5), [], [], [], [], [], QuietHunger: true), TimeZoneInfo.Utc, Today);
        Assert.Single(Slide(quieted, StoryScene.When).Lines);
        Assert.Equal([GlpText.QuietHint], Slide(quieted, StoryScene.Focus).Lines);
    }

    [Fact]
    public void Praise_is_for_hearing_hunger_eating_with_pleasure_and_pausing()
    {
        CheckIn[] week = [At(0, 15), At(1, 15), At(2, 15)];
        DateTimeOffset On(int day) => week[0].At.AddDays(day);
        CravingLoop Loop(int day, LoopChoice choice, FollowUpAnswer? after = null) => new(Guid.NewGuid(), On(day), choice, 6, after);
        IReadOnlyList<string> Praise(HungerAnswer[] hunger, params CravingLoop[] loops) =>
            Slide(WeeklyStory.For(new(week, [], hunger, loops, [], []), TimeZoneInfo.Utc, Today), StoryScene.Working).Lines;

        Assert.Equal([WeeklyText.Noticed], Praise([]));
        Assert.Equal([WeeklyText.HeardHunger, WeeklyText.Noticed], Praise([new(On(0), PhysicalHunger.Yes), new(On(1), PhysicalHunger.Yes), new(On(1), PhysicalHunger.No)]));
        Assert.Equal([WeeklyText.EatingFeltGood, WeeklyText.Paused, WeeklyText.Noticed], Praise([], Loop(0, LoopChoice.Ate, FollowUpAnswer.Better), Loop(1, LoopChoice.Ate, FollowUpAnswer.Better)));
        Assert.Equal([WeeklyText.CravingEased, WeeklyText.Paused, WeeklyText.Noticed], Praise([], Loop(0, LoopChoice.Waited, FollowUpAnswer.Weaker), Loop(1, LoopChoice.Skipped, FollowUpAnswer.Weaker)));
        // Every choice counts the same as pausing, and last week's don't count.
        Assert.Equal(Praise([], Loop(0, LoopChoice.Ate), Loop(1, LoopChoice.Ate)), Praise([], Loop(0, LoopChoice.Skipped), Loop(1, LoopChoice.Skipped)));
        Assert.Equal([WeeklyText.Noticed], Praise([new(On(-3), PhysicalHunger.Yes), new(On(-4), PhysicalHunger.Yes)], Loop(-3, LoopChoice.Ate), Loop(-4, LoopChoice.Ate)));
    }

    [Fact]
    public void The_words_never_count_score_or_scold()
    {
        Focus[] every = [.. from kind in Enum.GetValues<FocusKind>() from part in Enum.GetValues<DayPart>().Cast<DayPart?>().Append(null) from mood in Enum.GetValues<Mood>() select new Focus(kind, part, mood)];
        (string Title, string How)[] focuses = [.. every.Select(WeeklyText.Of).Distinct()];
        string[] rhythms = [WeeklyText.AfterLongGaps, WeeklyText.HungryEvenings, WeeklyText.HungerSigns, WeeklyText.VeryFullEvenings];
        string[] all =
        [
            WeeklyText.CardTitle, WeeklyText.CardLine, WeeklyText.Open, WeeklyText.OpeningTitle, WeeklyText.OpeningLine, WeeklyText.WhenTitle, WeeklyText.Quiet, WeeklyText.Lighter, WeeklyText.Louder,
            WeeklyText.AroundTitle, WeeklyText.SleepTitle, WeeklyText.ShortNights, WeeklyText.WorkingTitle, WeeklyText.HeardHunger, WeeklyText.EatingFeltGood, WeeklyText.CravingEased,
            WeeklyText.Paused, WeeklyText.Noticed, WeeklyText.LookedBack, WeeklyText.Try, WeeklyText.Trying, WeeklyText.StopTrying, WeeklyText.TriedTitle, WeeklyText.CameTheSame, WeeklyText.CameMore,
            .. every.Select(WeeklyText.Chose), .. every.Select(f => WeeklyText.CameLess(f.Part)), .. rhythms, WeeklyText.RhythmTitle, WeeklyText.CloudSizes, .. Enum.GetValues<DayPart>().Select(p => WeeklyText.Mostly([p])),
            .. Enum.GetValues<Cue>().Select(WeeklyText.Around), .. Enum.GetValues<Mood>().Select(WeeklyText.Around), .. focuses.SelectMany(f => new[] { f.Title, f.How })
        ];
        foreach (var text in all)
        {
            Assert.DoesNotMatch(@"\d", text);
            Assert.DoesNotMatch(new Regex(@"\b(times|only|good job|well done|worse|progress|streak\w*|fail\w*|resist\w*|gave in|bad|too much|binge\w*|risk|danger|limit|avoid|instead|less|distract\w*)\b", RegexOptions.IgnoreCase), text);
        }
        foreach (var how in rhythms.Append(WeeklyText.CameMore).Concat(focuses.Select(f => f.How)).Where(h => h != GlpText.QuietHint)) Assert.Matches("(If|Any time) you're hungry, eat\\.$", how);
        foreach (var cue in Enum.GetValues<Cue>().Where(WeeklyText.MayBeHunger)) Assert.EndsWith("If you're hungry, eat.", WeeklyText.Around(cue));
        foreach (var mood in Enum.GetValues<Mood>().Where(m => Cues.Unclear(m))) Assert.EndsWith("If you're hungry, eat.", WeeklyText.Around(mood));
    }

    [Fact]
    public void The_hunger_rhythm_explains_hunger_kindly_and_only_from_what_was_there()
    {
        CheckIn[] week = [At(0, 19), At(1, 19), At(2, 19)];
        IEnumerable<string> Rhythm(CheckIn[] checkIns, params BodyFeeling[] evenings) =>
            WeeklyStory.For(new(checkIns, [], [], [], [.. evenings.Select((f, day) => new FullnessAnswer(At(day, 22).At, MealMoment.EndOfDay, f))], []), TimeZoneInfo.Utc, Today)
                .Slides.Where(s => s.Scene == StoryScene.Rhythm).SelectMany(s => s.Lines);

        Assert.Empty(Rhythm(week, BodyFeeling.ComfortablyFull, BodyFeeling.Neutral, BodyFeeling.Hungry));
        Assert.Equal([WeeklyText.HungryEvenings], Rhythm(week, BodyFeeling.Hungry, BodyFeeling.VeryHungry));
        Assert.Equal([WeeklyText.VeryFullEvenings], Rhythm(week, BodyFeeling.TooFull, BodyFeeling.TooFull));
        Assert.Equal([WeeklyText.HungerSigns], Rhythm([At(0, 19, cues: [Cue.Growling]), At(1, 19, cues: [Cue.Growling]), At(2, 19)], BodyFeeling.TooFull, BodyFeeling.TooFull));
    }

    [Fact]
    public void An_experiment_is_for_this_week_or_when_chosen_late_for_the_next()
    {
        var focus = new Focus(FocusKind.AskFirst);
        Assert.Equal(Monday, Experiment.Start(Monday, focus).Week);
        Assert.Equal(Monday, Experiment.Start(Monday.AddDays(3), focus).Week);
        Assert.Equal(Monday.AddDays(7), Experiment.Start(Monday.AddDays(4), focus).Week);
        Assert.Equal(Monday.AddDays(7), Experiment.Start(Monday.AddDays(6), focus).Week);
    }

    [Fact]
    public void The_story_after_an_experiment_says_what_changed_and_blames_nobody()
    {
        StoryDto After(FocusKind kind, int[] afternoonsBefore, int[] afternoonsNow) =>
            WeeklyStory.For(new([.. Enumerable.Range(0, 4).SelectMany(day => new[] { At(day - 7, 9, 2), At(day, 9, 2) }), .. afternoonsBefore.Select(d => At(d - 7, 15)), .. afternoonsNow.Select(d => At(d, 15))],
                [], [], [], [], [new(Monday, new(kind, DayPart.Afternoon))]), TimeZoneInfo.Utc, Today);
        string Said(StoryDto story) => Slide(story, StoryScene.Tried).Lines[1];

        var less = After(FocusKind.AskFirst, [0, 1, 2, 3], [0, 1]);
        Assert.Equal(WeeklyText.CameLess(DayPart.Afternoon), Said(less));
        Assert.Equal([1, .5], Slide(less, StoryScene.Tried).Hills!);
        Assert.Equal(WeeklyText.CameMore, Said(After(FocusKind.AskFirst, [0], [0, 1, 2])));

        // No real change: said plainly, and the next idea is a different one.
        var same = After(FocusKind.AskFirst, [0, 1, 2], [0, 1, 2]);
        Assert.Equal(WeeklyText.CameTheSame, Said(same));
        Assert.NotEqual(WeeklyText.Of(new(FocusKind.AskFirst, DayPart.Afternoon)).Title, Slide(same, StoryScene.Focus).Title);
        Assert.Equal(WeeklyText.Of(new(FocusKind.AskFirst, DayPart.Afternoon)).Title, Slide(less, StoryScene.Focus).Title);

        // Too little the week before to compare with, or an experiment from longer ago.
        CheckIn[] now = [At(0, 15), At(1, 15), At(2, 15)];
        foreach (var week in new[] { Monday, Monday.AddDays(-7) })
            Assert.DoesNotContain(WeeklyStory.For(new(now, [], [], [], [], [new(week, new(FocusKind.AskFirst))]), TimeZoneInfo.Utc, Today).Slides, s => s.Scene == StoryScene.Tried);
    }

    [Fact]
    public void Taking_an_idea_on_keeps_last_weeks_result_and_can_be_undone()
    {
        CheckIn[] checkIns = [.. new[] { -7, -6, -5, 0, 1, 2 }.Select(d => At(d, 15))];
        WeekAnswers With(List<Experiment> experiments) => new(checkIns, [], [], [], [], experiments);
        var last = new Experiment(Monday, new(FocusKind.Screen));
        var chosen = WeeklyStory.Choose(With([new(Monday.AddDays(-7), new(FocusKind.Company)), last]), TimeZoneInfo.Utc, Today, yes: true);
        Assert.Equal([last, new(Monday.AddDays(7), new(FocusKind.AskFirst, DayPart.Afternoon))], chosen);
        Assert.Equal(chosen, WeeklyStory.Choose(With(chosen), TimeZoneInfo.Utc, Today, yes: true)); // a double tap

        var story = WeeklyStory.For(With(chosen), TimeZoneInfo.Utc, Today);
        Assert.Equal((true, "Ask about hunger first"), (story.Offer, story.Trying));
        Assert.Contains(story.Slides, s => s.Scene == StoryScene.Tried);
        Assert.Equal([last], WeeklyStory.Choose(With(chosen), TimeZoneInfo.Utc, Today, yes: false));
    }

    [Fact]
    public void Every_slide_has_a_picture()
    {
        foreach (var scene in Enum.GetValues<StoryScene>())
        {
            var art = StoryArt.For(new(scene, "", []));
            Assert.NotEmpty(art.Shapes);
            Assert.Equal(41, art.Ridge.Count); // js/painted.js takes exactly this many
        }
        var ridge = StoryArt.For(new(StoryScene.When, "", [], Hills: [.2, 1, .4, .2])).Ridge;
        Assert.InRange(ridge.ToList().IndexOf(ridge.Min()), 14, 16); // the afternoon's hill stands tallest, over its own name
        Assert.Equal("June 1–7", TimeText.Days(Monday, Monday.AddDays(6)));
        Assert.Equal("June 29 – July 5", TimeText.Days(new(2026, 6, 29), new(2026, 7, 5)));
    }

    [Fact]
    public async Task The_server_tells_last_weeks_story_and_forgets_a_feeling_once_answers_are_erased()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        using var api = new PushApi(); // its clock starts at midnight UTC on that Monday
        async Task<HttpClient> SignInOn(int day, bool register = false)
        {
            api.Clock.Now = new DateTimeOffset(Monday.AddDays(day).ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);
            var c = api.CreateClient();
            var account = new AuthRequest("ana@example.com", "correct horse battery");
            if (register) (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
            var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(json);
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
            return c;
        }
        async Task<IEnumerable<string>> Said(HttpClient c) => (await c.GetFromJsonAsync<StoryDto>("/api/me/week", json))!.Slides.SelectMany(s => s.Lines);

        var c = await SignInOn(0, register: true);
        (await c.PostAsJsonAsync("/api/me/profile", new OnboardingRequest(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
            SkippedMeal.None, [Trigger.Slump], CravingType.Sweet, NudgeStyle.Mix, "UTC"), json)).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), json)).EnsureSuccessStatusCode();
        for (var day = 0; day < 3; day++)
        {
            c = await SignInOn(day);
            (await c.PostAsJsonAsync("/api/me/checkins", new CheckInRequest(7, [], null, [], Mood.Lonely), json)).EnsureSuccessStatusCode();
        }
        Assert.Empty(await Said(c)); // that week isn't over yet

        c = await SignInOn(7);
        Assert.Contains(WeeklyText.Around(Mood.Lonely), await Said(c));
        async Task<StoryDto> Try(bool yes) => (await (await c.PutAsJsonAsync("/api/me/week/experiment", new TryRequest(yes), json)).Content.ReadFromJsonAsync<StoryDto>(json))!;
        Assert.Equal("Give the feeling a name", (await Try(true)).Trying);
        Assert.Null((await Try(false)).Trying);
        Assert.NotNull((await Try(true)).Trying);
        (await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(false), json)).EnsureSuccessStatusCode();
        Assert.Null((await c.GetFromJsonAsync<StoryDto>("/api/me/week", json))!.Trying);
        Assert.DoesNotContain(WeeklyText.Around(Mood.Lonely), await Said(c));
        Assert.Contains(WeeklyText.Mostly([DayPart.Afternoon]), await Said(c));
    }
}
