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

    private static IReadOnlyList<string> Say(IEnumerable<CheckIn> checkIns, params DailyContext[] days) =>
        WeeklyReflection.For(checkIns, days, TimeZoneInfo.Utc, Today);

    private static DailyContext Slept(int day, SleepQuality sleep) => new(Monday.AddDays(day), sleep);

    [Theory]
    [InlineData(7)] // the Monday right after
    [InlineData(13)] // that Sunday
    public void The_week_runs_Monday_to_Sunday_and_changes_on_Monday(int today) =>
        Assert.Equal((Monday, Monday.AddDays(6)), WeeklyReflection.Week(Monday.AddDays(today)));

    [Fact]
    public void Too_few_days_say_nothing_however_many_answers_they_hold() =>
        Assert.Empty(Say([At(0, 15), At(0, 16), At(0, 20), At(1, 15), At(1, 16)]));

    [Fact]
    public void Answers_outside_the_week_do_not_count() =>
        Assert.Empty(Say([At(-1, 15), At(0, 15), At(1, 15), At(7, 15), At(8, 15)]));

    [Fact]
    public void It_names_the_time_of_day_cravings_came_on_the_most_days()
    {
        // One busy morning doesn't outweigh three afternoons.
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon])], Say([At(0, 8), At(0, 9), At(0, 10), At(0, 11), At(0, 15), At(1, 15), At(3, 14)]));
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon, DayPart.Evening])], Say([At(0, 15), At(1, 15), At(2, 18), At(3, 18)]));
        Assert.Equal([WeeklyText.AnyTime], Say([At(0, 8), At(1, 15), At(2, 18)]));
    }

    [Fact]
    public void The_evening_checkout_counts_too() =>
        Assert.Equal([WeeklyText.Mostly([DayPart.Evening])], Say(new[] { 0, 2, 4 }.Select(d => At(d, 18, source: CheckInSource.Feedback))));

    [Fact]
    public void The_small_hours_belong_to_the_night_before() =>
        Assert.Equal([WeeklyText.Mostly([DayPart.Night])], Say([At(5, 1), At(6, 1), At(7, 1)])); // the last is early on the next Monday

    [Fact]
    public void Times_are_read_in_the_persons_own_time_zone()
    {
        // 1 AM UTC is the evening before in Chicago.
        var said = WeeklyReflection.For([At(1, 1), At(2, 1), At(3, 1)], [], TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"), Today);
        Assert.Equal([WeeklyText.Mostly([DayPart.Evening])], said);
    }

    [Fact]
    public void A_quiet_week_gets_one_plain_sentence() =>
        Assert.Equal([WeeklyText.Quiet], Say([At(0, 15, 2), At(1, 15, 1), At(2, 15, 3)]));

    [Fact]
    public void What_was_often_there_is_mentioned_and_hunger_comes_first()
    {
        Assert.Equal(WeeklyText.Around(Cue.Tv), Say([At(0, 20, cues: [Cue.Tv]), At(1, 20, cues: [Cue.Tv]), At(2, 20)])[1]);
        Assert.Equal(WeeklyText.Around(Mood.Stressed), Say([At(0, 20, mood: Mood.Stressed), At(1, 20, mood: Mood.Stressed), At(2, 20)])[1]);
        Assert.Equal(WeeklyText.Around(Cue.LongGap),
            Say([At(0, 20, cues: [Cue.Tv, Cue.LongGap]), At(1, 20, cues: [Cue.Tv, Cue.LongGap]), At(2, 20, cues: [Cue.Tv])])[1]);
    }

    [Fact]
    public void Something_there_on_one_day_only_is_left_out() =>
        Assert.Single(Say([At(0, 19, cues: [Cue.Tv]), At(0, 20, cues: [Cue.Tv]), At(1, 20, mood: Mood.Calm), At(2, 20, mood: Mood.Calm)]));

    [Fact]
    public void Poor_sleep_is_mentioned_only_when_the_pull_was_clearly_stronger_after_it()
    {
        var sleep = new[] { Slept(0, SleepQuality.Poor), Slept(1, SleepQuality.Poor), Slept(2, SleepQuality.Good) };
        Assert.Contains(WeeklyText.PoorSleep, Say([At(0, 15, 8), At(1, 15, 9), At(2, 15, 5), At(3, 15, 5)], sleep));
        Assert.DoesNotContain(WeeklyText.PoorSleep, Say([At(0, 15, 6), At(1, 15, 6), At(2, 15, 5), At(3, 15, 6)], sleep));
        Assert.DoesNotContain(WeeklyText.PoorSleep, Say([At(0, 15, 9), At(2, 15, 5), At(3, 15, 5)], sleep)); // one such day
        // The checkout doesn't say how strong a craving was.
        Assert.DoesNotContain(WeeklyText.PoorSleep, Say([At(0, 15), At(1, 15), At(2, 15, 2, source: CheckInSource.Feedback), At(3, 15, 2, source: CheckInSource.Feedback)], sleep));
        // Never twice in one week's words.
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon]), WeeklyText.PoorSleep],
            Say([At(0, 15, 8, [Cue.PoorSleep]), At(1, 15, 9, [Cue.PoorSleep]), At(2, 15, 5), At(3, 15, 5)], sleep));
    }

    [Fact]
    public void The_words_never_count_score_or_praise()
    {
        string[] all = [WeeklyText.Title, WeeklyText.Quiet, WeeklyText.AnyTime, WeeklyText.PoorSleep,
            .. Enum.GetValues<DayPart>().Select(p => WeeklyText.Mostly([p])),
            .. Enum.GetValues<Cue>().Select(WeeklyText.Around), .. Enum.GetValues<Mood>().Select(WeeklyText.Around)];
        foreach (var text in all)
        {
            Assert.DoesNotMatch(@"\d", text);
            Assert.DoesNotMatch(new Regex(@"\b(times|only|good|great|well done|better|worse|progress|streak|fail\w*|resist\w*|gave in|bad|too much|binge\w*|risk|danger)\b", RegexOptions.IgnoreCase), text.Replace("different times of day", ""));
        }
        foreach (var cue in Enum.GetValues<Cue>().Where(WeeklyText.MayBeHunger)) Assert.EndsWith("If you're hungry, eat.", WeeklyText.Around(cue));
        foreach (var mood in Enum.GetValues<Mood>().Where(m => Cues.Unclear(m))) Assert.EndsWith("If you're hungry, eat.", WeeklyText.Around(mood));
    }

    [Fact]
    public async Task The_server_sums_up_last_week_and_forgets_a_feeling_once_answers_are_erased()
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
        async Task<IReadOnlyList<string>> Said(HttpClient c) => (await c.GetFromJsonAsync<ReflectionDto>("/api/me/reflection", json))!.Sentences;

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
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon]), WeeklyText.Around(Mood.Lonely)], await Said(c));
        (await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(false), json)).EnsureSuccessStatusCode();
        Assert.Equal([WeeklyText.Mostly([DayPart.Afternoon])], await Said(c));
    }
}
