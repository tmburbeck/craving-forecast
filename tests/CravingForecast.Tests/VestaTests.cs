using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CravingForecast.Api;
using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CravingForecast.Tests;

/// <summary>Vesta: only for people with Premium, true to the moment, and safe with whatever someone types.</summary>
public class VestaTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly OnboardingRequest Quiz = new(7, 23, WorkSchedule.Office, MealTime.Dinner, GrazeDriver.Boredom,
        SkippedMeal.None, [Trigger.Slump, Trigger.Tv], CravingType.Sweet, NudgeStyle.Mix, "UTC");

    private static readonly DateOnly Tuesday = new(2026, 6, 2);
    private static readonly DangerZone Afternoon = new(15, 16, Trigger.Slump, .7, [15, 16]), Night = new(21, 22, Trigger.Tv, .7, [21, 22]);

    private static VestaMoment At(VestaTime time, int hour = 14) => new(time, Tuesday, hour);

    private static async Task<HttpClient> SignIn(WebApplicationFactory<Program> api, string email, bool register = true)
    {
        var c = api.CreateClient();
        var account = new AuthRequest(email, "correct horse battery");
        if (register) (await c.PostAsJsonAsync("/api/auth/register", account)).EnsureSuccessStatusCode();
        var tokens = await (await c.PostAsJsonAsync("/api/auth/login", account)).Content.ReadFromJsonAsync<TokenResponse>(Json);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
        if (register) (await c.PostAsJsonAsync("/api/me/profile", Quiz, Json)).EnsureSuccessStatusCode();
        return c;
    }

    private static async Task<VestaDto?> Hello(HttpClient c) => (await c.GetFromJsonAsync<AsksDto>("/api/me/asks", Json))!.Vesta;

    private static async Task Give(PushApi api, PremiumAccess? premium)
    {
        using var scope = api.Services.CreateScope();
        var id = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Single().Id;
        await scope.ServiceProvider.GetRequiredService<IUserStore>().UpdateAsync(id, u => { u.Premium = premium; return true; });
    }

    // ---------- Who has her ----------

    [Fact]
    public async Task A_free_account_never_hears_of_her()
    {
        using var api = new PushApi();
        var c = await SignIn(api, "ana@example.com");
        Assert.Null(await Hello(c));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/me/vesta")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/me/vesta/typed", new VestaTypedRequest(VestaTime.Dinner, "chili"), Json)).StatusCode);
        Assert.Null((await (await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), Json)).Content.ReadFromJsonAsync<AsksDto>(Json))!.Vesta);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/me/vesta")).StatusCode);
    }

    [Fact]
    public async Task Premium_opens_her_until_it_ends()
    {
        using var api = new PushApi();
        var c = await SignIn(api, "ana@example.com");
        await Give(api, new("tester"));
        Assert.NotNull(await Hello(c));
        await Give(api, new("tester", api.Clock.Now.AddMinutes(5)));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/me/vesta")).StatusCode);
        // Every answer that refreshes Today keeps her there.
        Assert.NotNull((await (await c.PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), Json)).Content.ReadFromJsonAsync<AsksDto>(Json))!.Vesta);

        api.Clock.Now = api.Clock.Now.AddMinutes(6);
        Assert.Null(await Hello(c));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/me/vesta")).StatusCode);
    }

    [Fact]
    public async Task The_tester_setting_opens_her_for_the_named_accounts_only()
    {
        using var api = new PushApi();
        using var testers = api.WithWebHostBuilder(b => b.UseSetting("Premium:Testers", "someone@example.com, Ana@Example.com"));
        Assert.NotNull(await Hello(await SignIn(testers, "ana@example.com")));
        Assert.Null(await Hello(await SignIn(testers, "banana@example.com")));
    }

    [Fact]
    public async Task What_someone_types_is_answered_and_not_kept()
    {
        using var api = new PushApi();
        var c = await SignIn(api, "ana@example.com");
        await Give(api, new("tester"));
        var answer = await (await c.PostAsJsonAsync("/api/me/vesta/typed", new VestaTypedRequest(VestaTime.Dinner, "Jollof rice"), Json)).Content.ReadFromJsonAsync<VestaChatDto>(Json);
        Assert.Contains("ollof rice", answer!.Hello);
        using (var scope = api.Services.CreateScope())
            Assert.All(scope.ServiceProvider.GetRequiredService<AppDbContext>().States.ToList(), s => Assert.DoesNotContain("ollof", s.Json));
        foreach (var bad in new[] { "", "  ", new string('a', 81), null })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/me/vesta/typed", new VestaTypedRequest(VestaTime.Dinner, bad), Json)).StatusCode);
    }

    // ---------- What she knows ----------

    [Theory]
    [InlineData(3, VestaTime.AfterDinner)] [InlineData(4, VestaTime.Morning)] [InlineData(11, VestaTime.Morning)] [InlineData(12, VestaTime.Afternoon)]
    [InlineData(15, VestaTime.Afternoon)] [InlineData(16, VestaTime.Dinner)] [InlineData(19, VestaTime.Dinner)] [InlineData(20, VestaTime.AfterDinner)]
    public void The_hour_picks_the_chat(int hour, VestaTime time) => Assert.Equal(time, VestaChats.TimeAt(hour));

    [Fact]
    public async Task She_greets_someone_with_what_Salus_already_knows()
    {
        using var api = new PushApi();
        await SignIn(api, "ana@example.com");
        await Give(api, new("tester"));
        async Task<VestaChatDto> Chat(int hour) { api.Clock.Now = new(2026, 6, 2, hour, 0, 0, TimeSpan.Zero); return (await (await SignIn(api, "ana@example.com", false)).GetFromJsonAsync<VestaChatDto>("/api/me/vesta", Json))!; }

        Assert.Equal("Morning. How's the energy today?", (await Chat(8)).Hello);
        var c = await SignIn(api, "ana@example.com", false);
        (await c.PutAsJsonAsync("/api/me/context/2026-06-02", new ContextRequest(SleepQuality.Poor, null, null), Json)).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync("/api/me/go-tos", new GoTosRequest(["Thukpa", "Tomato soup", "Wine", "Nothing"], []), Json)).EnsureSuccessStatusCode();
        Assert.Contains("short one, you said", (await Chat(8)).Hello);

        var dinner = await Chat(18);
        Assert.Contains("around", dinner.Hello); // tonight's craving window
        var offered = dinner.Steps["noidea"];
        Assert.Contains("hukpa", offered.Line);
        Assert.Contains("omato soup", offered.Line);
        Assert.DoesNotContain("ine", string.Join(" ", offered.Replies.Select(r => r.Text)).Replace("Something new", ""));

        (await (await SignIn(api, "ana@example.com", false)).PutAsJsonAsync("/api/me/keep-answers", new KeepAnswersRequest(true), Json)).EnsureSuccessStatusCode();
        (await (await SignIn(api, "ana@example.com", false)).PostAsJsonAsync("/api/me/checkins", new CheckInRequest(8, null, null, [Cue.LongGap]), Json)).EnsureSuccessStatusCode();
        Assert.Contains("your body was asking for food", (await Chat(18)).Hello);
    }

    [Fact]
    public void Her_lines_follow_the_day_the_season_the_windows_and_the_experiment()
    {
        var plain = At(VestaTime.Dinner, 18);
        string Chili(VestaMoment at) => VestaChats.For(at).Steps["chili"].Line;
        Assert.DoesNotContain("time of year", Chili(plain));
        Assert.Contains("time of year", Chili(plain with { Cold = true }));
        Assert.Contains("Tuesday", VestaChats.For(plain).Steps["pasta"].Line);
        Assert.Contains("around 3\u00A0PM", VestaChats.For(At(VestaTime.Afternoon, 13) with { Windows = [Afternoon] }).Hello);
        Assert.Contains("This is about when", VestaChats.For(At(VestaTime.Afternoon, 15) with { Windows = [Afternoon] }).Hello);
        Assert.DoesNotContain("loud", VestaChats.For(At(VestaTime.Afternoon, 13) with { Windows = [Night] }).Hello);
        Assert.Contains("around 9\u00A0PM", VestaChats.For(plain with { Windows = [Night] }).Hello);
        Assert.DoesNotContain("trying", VestaChats.For(plain).Steps.Keys);
        Assert.Contains("Check in before the screen", VestaChats.For(plain with { Trying = "Check in before the screen" }).Steps["trying"].Line);
    }

    [Fact]
    public void Only_places_with_a_known_winter_get_one()
    {
        TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);
        Assert.True(VestaChats.IsCold(new(2026, 12, 25), Zone("America/Chicago")));
        Assert.False(VestaChats.IsCold(new(2026, 7, 4), Zone("America/Chicago")));
        Assert.False(VestaChats.IsCold(new(2026, 12, 25), Zone("Australia/Sydney")));
        Assert.False(VestaChats.IsCold(new(2026, 12, 25), Zone("Asia/Singapore")));
    }

    [Theory] // when a medicine may be keeping hunger quiet, "not hungry" isn't a reason to wait
    [InlineData(VestaTime.Morning, "nothungry")] [InlineData(VestaTime.Dinner, "nothungry")]
    public void Quiet_hunger_still_means_eat(VestaTime time, string step) =>
        Assert.Contains("eat something, hungry or not", VestaChats.For(At(time) with { QuietHunger = true }).Steps[step].Line);

    // ---------- What she says ----------

    private static IEnumerable<VestaMoment> EveryMoment() =>
        from time in Enum.GetValues<VestaTime>()
        from cold in new[] { false, true }
        from quiet in new[] { false, true }
        from known in new[] { false, true }
        select known
            ? new VestaMoment(time, Tuesday, 13, cold, quiet, [Afternoon, Night], SleepQuality.Poor, new CheckIn(default, 7, [], Mood: Mood.Low), ["Thai curry", "Toast", "Thukpa"], "Eat before the pull gets loud")
            : new VestaMoment(time, Tuesday, 13, cold, quiet);

    [Fact]
    public void Every_chat_holds_together()
    {
        foreach (var chat in EveryMoment().Select(VestaChats.For))
        {
            HashSet<string> seen = [];
            Stack<string> next = new([chat.Start]);
            while (next.TryPop(out var step))
                if (seen.Add(step))
                    foreach (var reply in chat.Steps[step].Replies.Where(r => r.Next != "")) next.Push(reply.Next);
            Assert.Equal(chat.Steps.Keys.Order(), seen.Order());
            foreach (var said in chat.Steps.Values)
            {
                AssertKind(said.Line);
                Assert.InRange(said.Replies.Count, 0, 6);
                Assert.Equal(said.Replies.Count, said.Replies.Select(r => r.Text).Distinct().Count());
            }
            Assert.Equal(chat.Steps.Count, chat.Steps.Values.Select(s => s.Line).Distinct().Count());
        }
    }

    private static void AssertKind(string line)
    {
        Assert.DoesNotMatch(@"\d", line.Replace("3\u00A0PM", "").Replace("9\u00A0PM", "").Replace("988", "").Replace("911", "").Replace("211", ""));
        Assert.DoesNotMatch(new Regex(@"\b(calorie\w*|portion\w*|healthy|healthier|unhealthy|junk|guilt\w*|resist|avoid|treat yourself|limit|instead of|distract\w*|danger zone|risk\w*|disorder\w*|symptom\w*|smells?|texture|first bite|weather)\b", RegexOptions.IgnoreCase), line);
        Assert.DoesNotContain("{", line);
        Assert.DoesNotContain("..", line);
    }

    // ---------- What someone types ----------

    private static VestaChatDto Typed(string text, VestaMoment? at = null) => VestaFoods.Answer(text, at ?? At(VestaTime.Dinner, 18));

    [Theory]
    [InlineData("chili", "chili")] [InlineData("Taco!!", "a taco")] [InlineData("some tacos please", "tacos")] [InlineData("I think maybe a burger", "a burger")]
    [InlineData("an omelette", "an omelette")] [InlineData("leftover pizza", "leftover pizza")] [InlineData("my mom's chicken soup", "soup")] [InlineData("Thai curry", "a Thai curry")]
    [InlineData("chocolate cake", "a chocolate cake")] [InlineData("mac & cheese", "mac and cheese")] [InlineData("crème brûlée and pasta", "pasta")] [InlineData("soup with crackers", "soup")]
    [InlineData("phở", "pho")] [InlineData("spagetti", "spaghetti")] [InlineData("diet coke", "diet Coke")] [InlineData("I want tacos so bad", "tacos")] [InlineData("hot dogs", "hot dogs")]
    public void She_knows_common_foods_however_theyre_typed(string typed, string name)
    {
        var said = Typed(typed);
        Assert.Contains(name, said.Hello, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Is it something to eat", said.Hello);
        Assert.False(said.Steps[said.Start].Help);
    }

    [Theory]
    [InlineData("injera", "injera")] [InlineData("Perch", "Perch")] [InlineData("my auntie's sambusas", "sambusas")]
    public void A_food_she_doesnt_know_is_said_back_and_welcomed(string typed, string name)
    {
        var said = Typed(typed);
        Assert.Contains(name, said.Hello);
        Assert.Contains("good choice", said.Steps["typed yes"].Line);
        Assert.True(said.Steps["typed no"].Help);
    }

    [Theory] // one letter out, or a longer name, could be another food
    [InlineData("rice", true)] [InlineData("eggs", true)] [InlineData("ice", false)] [InlineData("bean bag", false)] [InlineData("mushroom soup", false)] [InlineData("eggplant", false)]
    [InlineData("salmonella", false)] [InlineData("coconut yogurt", false)] [InlineData("spagetti", false)] [InlineData("potato chips", false)] [InlineData("chili", false)]
    public void A_nutrition_fact_needs_an_exact_food(string typed, bool fact) => Assert.Equal(fact, Typed(typed).Steps.Keys.Any(k => k.EndsWith(" more")));

    [Theory]
    [InlineData("I want to die", "988")] [InlineData("i can’t do this anymore", "988")] [InlineData("pizza then kill myself", "988")]
    [InlineData("my chest hurts", "911")] [InlineData("allergic reaction to peanuts", "911")]
    [InlineData("I threw up my dinner", "Find support")] [InlineData("binged on cookies", "Find support")] [InlineData("I can't eat", "Find support")]
    [InlineData("I don't deserve pizza", "earn it")] [InlineData("ate too much cake", "earn it")] [InlineData("I'm disgusting", "earn it")]
    [InlineData("bleach", "Find support")] [InlineData("Ozempic", "Find support")]
    public void Distress_gets_care_and_a_way_to_people_never_a_food_line(string typed, string says)
    {
        var said = Typed(typed);
        Assert.Contains(says, said.Hello);
        Assert.True(said.Steps[said.Start].Help);
        Assert.Empty(said.Steps[said.Start].Replies);
    }

    [Theory]
    [InlineData("nothing", "Has it been a while")] [InlineData("idk", "Not knowing")] [InlineData("not hungry", "Hunger turns up")] [InlineData("starving", "ready for some food")]
    [InlineData("no pasta", "leave that one out")] [InlineData("I'm allergic to nuts", "leave that one out")] [InlineData("I hate broccoli", "leave that one out")]
    [InlineData("low carb wrap", "counting out of it")] [InlineData("400 calories of rice", "counting out of it")] [InlineData("fasting", "faith")] [InlineData("a beer", "food you like to go with it")]
    [InlineData("we have no food", "211")] [InlineData("are you real?", "not a person")] [InlineData("something sweet", "Something sweet")] [InlineData("hi", "Hello")]
    public void Other_answers_get_a_fitting_reply(string typed, string says) => Assert.Contains(says, Typed(typed).Hello);

    [Fact]
    public void Quiet_hunger_changes_the_answer_to_not_hungry() =>
        Assert.Contains("hungry or not", Typed("not hungry", At(VestaTime.Dinner) with { QuietHunger = true }).Hello);

    [Fact]
    public void Everything_she_can_answer_is_kind_and_leads_somewhere()
    {
        string[] typed = [.. VestaFoods.Everything, "leftover stew", "zzgrub", "???", "nothing", "idk", "not hungry", "hi", "thanks", "no eggs", "wine", "keto", "fasting", "sweet", "who are you", "broke", "vomit", "so fat", "suicide", "fainted", "pills"];
        foreach (var at in EveryMoment())
            foreach (var chat in typed.Select(t => Typed(t, at)))
                foreach (var said in chat.Steps.Values)
                {
                    AssertKind(said.Line);
                    Assert.All(said.Replies, r => Assert.True(r.Next == "" || chat.Steps.ContainsKey(r.Next)));
                }
    }
}
