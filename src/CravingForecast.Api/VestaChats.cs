using CravingForecast.Core;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Api;

/// <summary>What Vesta knows when a chat opens. Nothing is stored for her: it comes from the clock and what someone already gave Salus.</summary>
/// <param name="Day">The local day.</param>
/// <param name="Hour">The local hour.</param>
/// <param name="Cold">The colder months, where the seasons are known. She never claims to know the weather.</param>
/// <param name="QuietHunger">A medicine may be turning hunger down, so "not hungry" can't be the reason to wait. See <see cref="GlpMode"/>.</param>
/// <param name="Windows">Today's craving windows.</param>
/// <param name="Earlier">Today's latest check-in, if it had some pull.</param>
/// <param name="GoTos">Foods someone said they enjoy, in their own words, that Vesta can offer back.</param>
/// <param name="Trying">The title of this week's experiment.</param>
public sealed record VestaMoment(VestaTime Time, DateOnly Day, int Hour, bool Cold = false, bool QuietHunger = false, IReadOnlyList<DangerZone>? Windows = null,
    SleepQuality? Sleep = null, CheckIn? Earlier = null, IReadOnlyList<string>? GoTos = null, string? Trying = null)
{
    public DayOfWeek Weekday => Day.DayOfWeek;

    /// <summary>"a Tuesday night"</summary>
    public string When => $"a {Weekday} {Time switch { VestaTime.Morning => "morning", VestaTime.Afternoon => "afternoon", _ => "night" }}";
}

/// <summary>
/// Vesta's everyday chats, every line written in advance. They live in the server, not in Core, so that the web app
/// doesn't carry them to people who don't have her. The rules for her lines, which VestaTests checks where it can:
/// affirm the choice first, and for the moment, never for how healthy it is; ask before sharing a nutrition idea; one idea at most,
/// and always something to add; one question at a time; never ask how food smells or feels; hunger always means eat.
/// "Longer to digest" is as far as the evidence goes on protein and fiber: they help people feel full, not have more energy.
/// </summary>
public static class VestaChats
{
    public static VestaTime TimeAt(int hour) => hour switch
    {
        >= 4 and < 12 => VestaTime.Morning,
        >= 12 and < 16 => VestaTime.Afternoon,
        >= 16 and < 20 => VestaTime.Dinner,
        _ => VestaTime.AfterDinner
    };

    /// <summary>November to February, in places far enough north to change their clocks in summer. Anywhere else, she leaves the season out.</summary>
    public static bool IsCold(DateTime local, TimeZoneInfo zone) =>
        local.Month is >= 11 or <= 2 && zone.IsDaylightSavingTime(new DateTime(local.Year, 7, 1, 12, 0, 0, DateTimeKind.Unspecified));

    public const string Start = "start";

    /// <summary>The whole chat, so nothing has to be sent back as someone taps through it. Only what they type is (see <see cref="VestaFoods"/>).</summary>
    public static VestaChatDto For(VestaMoment at)
    {
        var steps = (at.Time switch
        {
            VestaTime.Morning => Morning(at),
            VestaTime.Afternoon => Afternoon(at),
            VestaTime.Dinner => [.. Dinner(at), .. GoTos(at)],
            _ => AfterDinner(at)
        }).ToDictionary(step => step.Id, step => step.Said);
        if (at.Trying is { } title)
        {
            foreach (var step in Trying(title)) steps.Add(step.Id, step.Said);
            steps[Start] = steps[Start] with { Replies = [.. steps[Start].Replies, new("About what I'm trying", "trying")] };
        }
        return new(at.Time, Start, steps);
    }

    internal sealed record VestaStep(string Id, VestaSaid Said);

    /// <summary>In place of a next step: this reply opens a box to type in.</summary>
    internal const string TypeIt = "";

    internal static VestaStep Step(string id, string line, params (string Text, string Next)[] replies) =>
        new(id, new VestaSaid(line, [.. replies.Select(r => new VestaReply(r.Text, r.Next))]));

    /// <summary>Her first line, from whatever Salus knows that fits the moment. The plain line is for when it knows nothing.</summary>
    private static class Opening
    {
        public static string Morning(VestaMoment at) => at.Sleep switch
        {
            SleepQuality.Poor => "Morning. Last night was a short one, you said. How's the energy so far?",
            SleepQuality.Good => "Morning. You slept well, by your own account. How's the energy today?",
            _ => "Morning. How's the energy today?"
        };

        public static string Afternoon(VestaMoment at) =>
            Hungry(at.Earlier) ? "When you checked in earlier, your body was asking for food. How's it going now?"
            : at.Earlier is not null ? "You checked in earlier, so I know today's had some pull in it. How's it going now?"
            : at.Windows?.Any(w => at.Hour >= w.StartHour && at.Hour <= w.EndHour) == true ? "This is about when your afternoons get a little loud. How's it going in there?"
            : Next(at, 12, 17) is { } hour ? $"Your afternoons tend to get a little loud around {TimeText.Hour(hour)}. How's it going so far?"
            : "Just stopping by. How's the afternoon treating you?";

        public static string Dinner(VestaMoment at) =>
            Hungry(at.Earlier) ? "When you checked in earlier, your body was asking for food. Any plans for dinner?"
            : at.Earlier?.Mood is Mood.Stressed or Mood.Irritable or Mood.Restless ? "Today sounded like a lot when you checked in. Any plans for dinner?"
            : at.Earlier?.Mood is Mood.Low or Mood.Lonely ? "Today sounded a bit heavy when you checked in. Any plans for dinner?"
            : Next(at, 17, 23) is { } hour ? $"Hey, just checking in. Evenings tend to get a little loud for you around {TimeText.Hour(hour)}. Any plans for dinner?"
            : "Hey, just checking in. Any plans for dinner?";

        private static bool Hungry(CheckIn? c) => c?.Cues?.Any(WeeklyText.MayBeHunger) == true;

        private static int? Next(VestaMoment at, int from, int to) =>
            at.Windows?.Select(w => (int?)w.StartHour).Where(h => h > at.Hour && h >= from && h <= to).Min();
    }

    /// <summary>One or two of someone's own foods, a different pair each day.</summary>
    private static IEnumerable<VestaStep> GoTos(VestaMoment at)
    {
        if (at.GoTos is not { Count: > 0 } all) yield break;
        var foods = Enumerable.Range(0, Math.Min(2, all.Count)).Select(i => all[(at.Day.DayNumber + i) % all.Count]).ToList();
        yield return Step("noidea", $"You're in good company at this hour. You've told Salus you like {string.Join(" and ", foods.Select(VestaFoods.InSentence))}. {(foods.Count > 1 ? "Would either of those" : "Would that")} do tonight?",
            [.. foods.Select((f, i) => (VestaFoods.Capital(f), $"goto-{i}")), ("Something new", "ideas")]);
        for (var i = 0; i < foods.Count; i++) yield return Step($"goto-{i}", VestaFoods.Favorite(foods[i], at));
    }

    /// <summary>What someone took on from their weekly story. The answers aren't kept: the story works out what changed by itself.</summary>
    private static VestaStep[] Trying(string title) =>
    [
        Step("trying", $"You picked \u201C{title}\u201D for this week. How's that going?",
            ("It's helping", "tryyes"),
            ("Not really", "tryno"),
            ("I forgot about it", "tryforgot")),
        Step("tryyes", "I'm glad. You noticed it yourself, and that's the part that stays with you."),
        Step("tryno", "That's good to know, too. No idea fits every week, and you can let this one go any time in your weekly story."),
        Step("tryforgot", "That's allowed. It'll wait for you, and there's nothing to catch up on.")
    ];

    private static VestaStep[] Morning(VestaMoment at) =>
    [
        Step("start", Opening.Morning(at),
            ("Dragging", "dragging"),
            ("Pretty good", "good"),
            ("Ask me after coffee", "aftercoffee")),
        Step("dragging", at.Sleep == SleepQuality.Poor ? "No wonder, after a short night. Have you had anything yet?" : "Oh, that's a slow way to start. Have you had anything yet?",
            ("Just coffee", "coffee"),
            ("Toast", "toast"),
            ("I'm not hungry yet", "nothungry")),
        Step("good", "Love to hear it. Anything you'd thank for that?",
            ("I slept well", "slept"),
            ("I had a real breakfast", "breakfast")),
        Step("aftercoffee", "Fair enough. I'll hold my questions."),
        Step("coffee", "Coffee's good company at this hour. Want a thought on getting the rest of you going?",
            ("Sure", "fuel"),
            ("Just coffee for now", "justcoffee")),
        Step("toast", "Toast was a good call. Did it do the job, or are you still hungry?",
            ("Still hungry", "still"),
            ("It did the job", "did")),
        Step("nothungry", at.QuietHunger ? "Hunger can be quiet right now, so it may not tell you when it's time. If it's been a while since you ate, eat something, hungry or not. Is there something easy nearby?" : "That's all right. Some stomachs wake up later than the rest of us. Is there something you could take with you, in case?",
            ("Yogurt", "yogurt"),
            ("Not really", "nothing")),
        Step("slept", "Sleep does a lot of quiet work. Enjoy having a good one behind you."),
        Step("breakfast", "Well done, you. What was it?",
            ("Eggs and toast", "eggs"),
            ("Something from home", "home"),
            ("Something quick", "quick"),
            ("Something else", TypeIt)),
        Step("fuel", "Carbohydrates are your body's main fuel, so toast, fruit or cereal gives it something to run on. What's in the kitchen?",
            ("A banana", "banana"),
            ("Leftover pizza", "pizza"),
            ("Something else", TypeIt)),
        Step("justcoffee", "Coffee it is. Breakfast still counts if it turns up late."),
        Step("still", "Then have some more. Would you like it to last a bit longer this time?",
            ("Yes", "last"),
            ("Just more toast", "moretoast")),
        Step("did", "Good. Go and get your morning."),
        Step("yogurt", at.QuietHunger ? "Yogurt's a gentle way to start. Good choice." : "Yogurt's a good traveler. It'll be there when you want it."),
        Step("nothing", at.QuietHunger ? "Then something easy, as soon as you can get to it: toast, a smoothie, whatever goes down well." : "Then I hope you sit near somebody with excellent snacks."),
        Step("quick", "Quick still counts. You fed yourself on a busy morning."),
        Step("eggs", "A classic. Toast for fuel, eggs to help it last. You know what you're doing."),
        Step("home", "Oh, that's a plate of being looked after. What a good way to start the day."),
        Step("banana", "Banana and coffee. That's a very respectable morning."),
        Step("pizza", "Pizza for breakfast is an excellent decision. Crust for fuel, cheese for protein, and no cooking."),
        Step("last", "Put an egg, some cheese or peanut butter on it. The protein takes longer to digest, so it should see you further into the morning."),
        Step("moretoast", "More toast, then. Some mornings are just toast mornings.")
    ];

    private static VestaStep[] Afternoon(VestaMoment at) =>
    [
        Step("start", Opening.Afternoon(at),
            ("I want chocolate", "choc"),
            ("I want something salty", "salty"),
            ("Something else", TypeIt),
            ("I'm starving", "starving"),
            ("Fine, actually", "fine")),
        Step("choc", $"Oh, chocolate. {at.Weekday} afternoons were made for it. When did you last eat?",
            ("It's been a while", "awhile"),
            ("I just had lunch", "lunch")),
        Step("starving", at.GoTos is [var liked, ..] ? $"Then eat. That's the whole tip. You've told Salus you like {VestaFoods.InSentence(liked)}. Is that nearby, or something else good?" : "Then eat. That's the whole tip. Is there something good nearby?",
            ("Yes", "goeat"),
            ("Not really", "notreally")),
        Step("fine", "Glad to hear it. I'll leave you alone, then."),
        Step("awhile", "Then some of this could be plain hunger, and hunger means eat. Have the chocolate, and anything else that sounds good with it. What would that be?",
            ("Peanut butter", "pb"),
            ("Just the chocolate", "just")),
        Step("lunch", "So it might be a chocolate-sounds-good thing, or a need-a-break thing. Both are allowed. Which feels closer?",
            ("It just sounds good", "just2"),
            ("I need a break", "break")),
        Step("goeat", "Go. We can talk another time."),
        Step("notreally", "That's annoying. What's the closest thing you'd enjoy?",
            ("A café", "cafe"),
            ("A vending machine", "vending"),
            ("Something else", TypeIt)),
        Step("pb", "Oh, excellent pairing. Those two have been friends a long time.",
            ("Why does it work so well?", "why"),
            ("Eating it now", "now")),
        Step("just", "Then just the chocolate. A classic for a reason. Enjoy it."),
        Step("just2", "Then go for it. You know what you like, and that's a good thing to know."),
        Step("break", "Then take one, with or without the chocolate. Where would you go for a few quiet minutes?",
            ("Outside, chocolate in hand", "outside"),
            ("I can't leave my desk", "desk")),
        Step("cafe", "Good thinking. Get something that'll hold you. The rest of the afternoon can wait."),
        Step("vending", "Then the vending machine is lunch's understudy today. Pick whatever looks good and have as much as you need."),
        Step("why", "The chocolate gives you some fuel, and the peanut butter brings protein, which takes longer to digest. Together they may hold you until dinner. They're also delicious."),
        Step("now", "Good. Enjoy the quiet while it lasts."),
        Step("outside", "Oh, that's a lovely plan. Fresh air, chocolate, and nobody asking you for anything."),
        Step("desk", "Then turn your chair away from the screen while you eat it. That's a break. A small one still counts."),
        Step("salty", "Salty and crunchy is hard to argue with. When did you last eat?",
            ("It's been a while", "saltyhungry"),
            ("I just had lunch", "saltyenjoy")),
        Step("saltyhungry", "Then you're probably hungry, and hungry means eat. Have the salty thing, and whatever else sounds good beside it."),
        Step("saltyenjoy", "Then it just sounds good, and that's reason enough. Find a comfortable spot and enjoy it.")
    ];

    private static VestaStep[] Dinner(VestaMoment at) =>
    [
        Step("start", Opening.Dinner(at),
            ("Pasta, I think", "pasta"),
            ("Something else", TypeIt),
            ("No idea yet", "noidea"),
            ("Probably skipping it", "skip"),
            ("Not now", "notnow")),
        Step("pasta", $"Oh, pasta. Good call for a {at.Weekday} night. What made you pick it?",
            ("I've been craving it", "sauce"),
            ("I just want to sit down", "sit"),
            ("It's easy", "easy"),
            ("My kids will eat it", "kids")),
        Step(at.GoTos is { Count: > 0 } ? "ideas" : "noidea", "You're in good company at this hour. Leave \"should\" out of it for a second. What sounds good: something cozy, something quick, or something you don't have to cook?",
            ("Cozy", "warm"),
            ("Quick", "quick"),
            ("No cooking", "nocook")),
        Step("skip", "Okay. Is that not being hungry, or more of a day-got-away-from-you thing?",
            ("I'm not hungry", "nothungry"),
            ("Too tired to deal with it", "tired"),
            ("I ate too much earlier", "earlier")),
        Step("notnow", "No problem. Enjoy your evening."),
        Step("sauce", "Then tonight's the night. It's nice when dinner is the thing you've wanted all day.",
            ("It's a family recipe", "sauceyes"),
            ("I'll eat it over the sink", "sink")),
        Step("sit", "Long one, then. Pasta and a comfortable chair sounds just right after a day like that.",
            ("It really does", "sitend"),
            ("The TV will be on", "tv")),
        Step("easy", "Easy is a perfectly good reason. Want one idea for helping it last the evening?",
            ("Sure", "idea"),
            ("Just pasta tonight", "justpasta")),
        Step("kids", "A dinner nobody argues with. That's worth something. Do you get to sit down with them?",
            ("For about a minute", "minute"),
            ("Yes, actually", "kidsyes")),
        Step("warm", "Good night for it. Soup, chili, eggs on toast. Is any of that calling you?",
            ("Chili", "chili"),
            ("Soup", "soup"),
            ("Eggs, actually", "eggs"),
            ("Something else", TypeIt)),
        Step("quick", "Tacos, a big salad, toast and whatever's in the fridge. Did one of those jump out?",
            ("Tacos", "tacos"),
            ("A big salad", "salad"),
            ("Toast and whatever", "odds"),
            ("Something else", TypeIt)),
        Step("nocook", "Takeout, leftovers, a sandwich, a plate of odds and ends. All of them are dinner. Which one would feel like a relief?",
            ("Takeout", "takeout"),
            ("Odds and ends", "odds")),
        Step("nothungry", at.QuietHunger ? "Hunger can be quiet right now. If it's been a while since you ate, eat something, hungry or not. Easy and small still counts." : "Fair enough. Hunger sometimes turns up late. If it does, I hope there's something you like in the kitchen."),
        Step("tired", "Tired and hungry at once is rough. Then dinner gets to be very little work. What's the easiest thing in the house?",
            ("Cereal", "cereal"),
            ("Something else", TypeIt),
            ("Honestly, nothing", "nothing")),
        Step("earlier", "Earlier doesn't have to be paid back. What do you notice in your body right now?",
            ("A bit hungry, honestly", "hungry"),
            ("Still full", "full")),
        Step("sauceyes", $"A family recipe, and on a {at.Weekday}. What a lovely thing to do for yourself. Enjoy it while it's hot."),
        Step("sink", "Sink pasta counts. You still made yourself dinner on a busy night."),
        Step("sitend", "Go get your chair. I'll keep the fire going."),
        Step("tv", $"Dinner and a show. That's a very good {at.Weekday}."),
        Step("idea", "Add something with protein: beans, an egg, leftover chicken. It takes longer to digest, so dinner tends to hold you. Only if it sounds good.",
            ("I've got white beans", "beans"),
            ("Nah, just pasta", "justpasta")),
        Step("justpasta", "Then just pasta. That's real fuel, and your body knows exactly what to do with it."),
        Step("minute", "Then have your minute. And if you're still hungry once they've scattered, the pot's still there for you."),
        Step("kidsyes", "That's the best seat in the house. I hope somebody tells a good story."),
        Step("chili", $"Oh, chili, great choice{(at.Cold ? " for this time of year" : "")}. Want to know why it keeps you going for a while?",
            ("Tell me", "fills"),
            ("No, just hungry", "justchili"),
            ("It's a family recipe", "dad")),
        Step("soup", at.Cold ? "Oh, soup. Just right for this time of year." : "Oh, soup. That's an evening taken care of."),
        Step("eggs", "Eggs for dinner is always a good idea. You'll be sitting down before you know it."),
        Step("tacos", $"{at.Weekday} tacos. You've just made everybody's evening, including mine."),
        Step("salad", "A big salad sounds great. Pile on everything you like. Want to know a good thing about the dressing?",
            ("Go on", "dressing"),
            ("I just like it", "likeit")),
        Step("odds", "A very underrated dinner. Put a few things you like on a real plate and sit down with it, if you can."),
        Step("takeout", "Smart. Let somebody else stand at the stove tonight. Order the thing you really want."),
        Step("cereal", "Cereal's a fine dinner after a day like that. Favorite bowl, feet up."),
        Step("nothing", "Then the kitchen's closed and dinner comes to you. Delivery, a neighbor, the place on the corner. Something warm, and then rest."),
        Step("hungry", "Then dinner's on. Something you like, and no making up for lunch."),
        Step("full", at.QuietHunger ? "Then take your time. Fullness can hang around right now, so something small later on still counts as dinner." : "Then there's no rush. Dinner will keep until you want it."),
        Step("beans", "Oh, lovely. Pasta and beans have been keeping people going for centuries."),
        Step("fills", "Beans have fiber and protein, which digest slowly, so a bowl tends to stay with you. Avocado on top would be lovely, if you have one.",
            ("I do, actually", "avocado"),
            ("No avocado", "noavocado")),
        Step("justchili", "Then go and eat. The why can wait, the chili can't."),
        Step("dad", "Then it's dinner and a bit of family in the same pot. Enjoy every spoonful."),
        Step("dressing", "The oil helps your body take in some of the vitamins in the vegetables. So dress it just how you like it."),
        Step("likeit", "That's the best reason there is."),
        Step("avocado", $"Oh, perfect. That's a proper {at.Weekday} supper."),
        Step("noavocado", "Then it's already complete. Find a big spoon and a warm corner.")
    ];

    private static VestaStep[] AfterDinner(VestaMoment at) =>
    [
        Step("start", "How did dinner leave you feeling? Whatever comes to mind first.",
            ("Comfortable", "comfy"),
            ("Uncomfortably full", "full"),
            ("Still hungry", "hungry"),
            ("I haven't eaten yet", "notyet")),
        Step("notyet", "Then dinner comes first, and I can wait. Something easy, something you like, and as much as you need."),
        Step("comfy", "I'm so glad. What made it a good one?",
            ("The food", "settled"),
            ("The company", "never")),
        Step("full", "That happens, and it passes. Comfy clothes, soft seat. Do you remember how dinner started?",
            ("I was ravenous by then", "ravenous"),
            ("It was just delicious", "delicious"),
            ("I wasn't paying attention", "attention")),
        Step("hungry", "Then dinner isn't finished. What would round it off?",
            ("Something sweet", "sweet"),
            ("More of the same", "more"),
            ("Something else", TypeIt)),
        Step("settled", "Then hats off to whoever cooked, and if that was you, take a bow."),
        Step("never", "A full table is hard to beat. I'm happy you had that tonight."),
        Step("ravenous", "That makes sense. A body that's been waiting that long wants dinner in a hurry. Would an idea for tomorrow be any use?",
            ("Yes, please", "idea"),
            ("Not tonight", "later")),
        Step("delicious", "A perfectly good reason. What was the best part?",
            ("One dish in particular", "dish"),
            ("Having everyone here", "everyone")),
        Step("attention", "Easily done, with a long day still going round your head. You got yourself fed, and there's another dinner tomorrow."),
        Step("sweet", "Dessert's a lovely way to close the day. Find the good spoon."),
        Step("more", "Good thing there's more. Go back for it."),
        Step("idea", "Something in the afternoon with protein or fiber in it: nuts, yogurt, an apple and some cheese. They're slower to digest, so you may come to dinner hungry but not desperate."),
        Step("later", "Then it'll keep. Put your feet up."),
        Step("dish", "Then that's the one to remember. If somebody else made it, ask for the recipe."),
        Step("everyone", "That's the part people remember. I hope the kitchen isn't too much of a wreck.")
    ];
}
