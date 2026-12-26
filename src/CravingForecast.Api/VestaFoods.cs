using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CravingForecast.Core.Contracts;
using CravingForecast.Core.Presentation;

namespace CravingForecast.Api;

/// <summary>
/// How Vesta answers something typed: a food she knows by its family, a food she doesn't, or something that isn't food at all.
/// It's matched against lists here, with no AI, and never stored or logged. What might be distress is looked for first, so it never gets
/// a cheerful line about food. A line about nutrition needs an exact match, and only foods it clearly fits have one.
/// </summary>
public static partial class VestaFoods
{
    private enum Family { WarmBowl, Noodles, Handheld, Plate, Comfort, Fresh, Breakfast, Snack, Sweet, Drink }

    // "!" marks a food you can have one of: "a taco", "tacos".
    private static readonly Dictionary<Family, string> Lists = new()
    {
        [Family.WarmBowl] = "chili, chilli, soup, stew!, broth, chowder, gumbo, pho, ramen, congee, jook, porridge, risotto, curry!, dal, daal, dhal, lentils, beans, baked beans, black beans, refried beans, chickpeas, rice and beans, beans and rice, casserole!, pot roast, goulash, pozole, posole, minestrone, bisque, tagine!, jollof rice, jambalaya, bibimbap, hot pot, hotpot, miso soup, borscht, matzo ball soup, chicken noodle soup, lentil soup, bean soup, tomato soup, split pea soup, khichdi, sambar, feijoada, polenta, grits, shakshuka",
        [Family.Noodles] = "pasta, spaghetti, noodles, lasagna, lasagne, macaroni, penne, fettuccine, linguine, ravioli, tortellini, gnocchi, carbonara, bolognese, pad thai, lo mein, chow mein, udon, soba, spaghetti and meatballs, alfredo, ziti, baked ziti, japchae, instant noodles, orzo, pesto pasta",
        [Family.Handheld] = "taco!, burrito!, sandwich!, wrap!, burger!, hamburger!, cheeseburger!, hot dog!, corn dog!, quesadilla!, pita!, gyro!, kebab!, kabob!, falafel, shawarma, bagel!, panini!, sub!, hoagie!, slider!, empanada!, samosa!, spring roll!, egg roll!, dumpling!, potstickers, gyoza, pierogi, pierogies, arepa!, tamale!, pupusa!, banh mi, grilled cheese, blt!, pb&j, peanut butter and jelly, peanut butter sandwich!, sushi, sushi roll!, bao, calzone!, enchilada!, fajitas, sloppy joe!, tostada!, hot pocket!, patty!",
        [Family.Plate] = "chicken, turkey, steak!, beef, pork, pork chop!, ribs, lamb, ham, brisket, meatloaf, meatballs, sausage!, fish, salmon, tuna, cod, tilapia, trout, shrimp, prawns, crab, lobster, scallops, tofu, tempeh, seitan, chicken breast!, roast chicken, fried chicken, chicken wings, wings, chicken tenders, chicken nuggets, nuggets, chicken thighs, rice, fried rice, quinoa, couscous, potato!, baked potato!, sweet potato!, mashed potatoes, roast potatoes, stir fry!, stir-fry!, barbecue, bbq, teriyaki, roast!, paella, biryani, tikka masala, butter chicken, schnitzel!, adobo, bulgogi, eggplant, stuffed peppers, fish and chips, roast dinner!, leftovers, takeout, takeaway",
        [Family.Comfort] = "pizza, mac and cheese, macaroni and cheese, mac n cheese, fries, french fries, tater tots, nachos, poutine, pot pie!, chicken pot pie!, shepherd's pie, cottage cheese, bread, garlic bread, cornbread, biscuit!, onion rings, loaded fries, chinese food, thai food, indian food, mexican food, fast food, mcdonald's, dim sum",
        [Family.Fresh] = "salad!, caesar salad!, greek salad!, fruit salad, potato salad, pasta salad, fruit, apple!, banana!, orange!, clementine!, peach!, pear!, plum!, grapes, berries, strawberries, blueberries, raspberries, cherries, mango!, pineapple, watermelon, melon, kiwi!, avocado!, carrot!, celery, cucumber!, tomato!, broccoli, cauliflower, spinach, kale, asparagus, green beans, brussels sprouts, corn, corn on the cob, peas, edamame, mushrooms, zucchini, squash, veggies, vegetables, slaw, coleslaw, ceviche, poke, poke bowl!, grain bowl!, crudites, apple slices, plantains",
        [Family.Breakfast] = "egg!, eggs, scrambled eggs, fried egg!, boiled egg!, omelet!, omelette!, frittata!, quiche, toast, avocado toast, french toast, eggs on toast, eggs and toast, pancakes, waffle!, waffles, oatmeal, oats, overnight oats, cereal, granola, yogurt, yoghurt, greek yogurt, bacon, hash browns, breakfast burrito!, breakfast sandwich!, croissant!, english muffin!, muffin!, crepes, hash, parfait!, bacon and eggs, biscuits and gravy, toast with peanut butter, peanut butter toast",
        [Family.Snack] = "chips, crisps, popcorn, pretzels, crackers, cheese and crackers, cheese, string cheese, nuts, almonds, cashews, peanuts, pistachios, walnuts, trail mix, hummus, peanut butter, guacamole, chips and guacamole, chips and salsa, chips and dip, salsa, olives, pickle!, jerky, granola bar!, protein bar!, rice cakes, seaweed, charcuterie, cheese board!, apple and peanut butter, cheetos, doritos, takis, sunflower seeds, pumpkin seeds",
        [Family.Sweet] = "chocolate, dark chocolate, chocolate bar!, cookie!, brownie!, cake!, cupcake!, pie!, apple pie, pumpkin pie, ice cream, gelato, sorbet, frozen yogurt, popsicle!, donut!, doughnut!, candy, gummies, gummy bears, pudding, rice pudding, bread pudding, cheesecake, tiramisu, tart!, pastry!, cinnamon roll!, danish!, fudge, caramel, marshmallows, s'mores, baklava, churro!, mochi, flan, macaron!, scone!, banana bread, sundae!, milkshake!, trifle, cobbler, apple crisp, dessert, sweets, honey, jam, nutella, m&ms, reese's, oreos",
        [Family.Drink] = "coffee, tea, iced coffee, iced tea, latte!, cappuccino!, hot chocolate, cocoa, smoothie!, juice, orange juice, milk, water, soda, coke, diet coke, diet soda, pepsi, diet pepsi, lemonade, kombucha, boba, bubble tea, matcha, chai, sparkling water, protein shake!, shake!, energy drink!"
    };

    /// <summary>Two or more lines each, so the same food doesn't always get the same one. None says a food is good or bad, only that it's a good choice right now.</summary>
    private static string[] Lines(Family family, string food, VestaMoment at) => family switch
    {
        Family.WarmBowl =>
        [
            at.Cold ? $"Oh, {food}, great choice for this time of year." : $"Oh, {food}, great choice for {at.When}.",
            $"{Capital(food)}. That's one to pull up a chair for.",
            at.Cold ? $"Oh, {food}. The colder months were made for that." : $"Oh, {food}. That's {at.When} well looked after."
        ],
        Family.Noodles => [$"Oh, {food}. Good call for {at.When}.", $"{Capital(food)}. A big fork and a comfortable chair, and you're set.", $"{Capital(food)}. You've clearly thought this through."],
        Family.Handheld => [$"{Capital(food)}. Hardly any washing up, too. You've thought of everything.", $"Oh, {food}. That's a very good {at.Weekday}.", $"Oh, {food}. Great pick, and no cutlery needed."],
        Family.Plate => [$"{Capital(food)}. Now that's a proper {at.Weekday} plate.", $"Oh, {food}. Good choice for {at.When}.", $"{Capital(food)}. Somebody's eating well today, and I'm glad it's you."],
        Family.Comfort => [$"Oh, {food}. An excellent decision.", $"{Capital(food)}. There's never a wrong {at.Weekday} for that.", $"Oh, {food}. That should cheer up {at.When}."],
        Family.Fresh => [$"Oh, {food}. Good pick for {at.When}.", $"{Capital(food)}. The garden approves, and so do I.", $"Oh, {food}. Lovely. Add anything else you fancy alongside."],
        Family.Breakfast => [$"{Capital(food)}. Welcome at any hour of the day.", $"Oh, {food}. A classic, and for good reason.", $"Oh, {food}. Good choice for {at.When}."],
        Family.Snack => [$"Oh, {food}. Great pick. Bring the whole lot to a comfortable seat.", $"{Capital(food)}. Good thinking for {at.When}.", $"Oh, {food}. I like how you think."],
        Family.Sweet => [$"Oh, {food}. {at.Weekday}s were made for it.", $"{Capital(food)}. That's a lovely thing to look forward to.", $"Oh, {food}. Excellent taste."],
        _ => [$"{Capital(food)}. Good company for {at.When}. If you're hungry too, have something to eat with it.", $"Oh, {food}. A nice thing to sit down with. If there's hunger in there as well, find some food to go beside it."]
    };

    // From the sources in the guide Vesta's lines were written from. Protein and fiber help people feel full: "longer to digest", never "more energy".
    private const string Protein = "There's protein in that, and protein takes longer to digest, so it tends to stay with you for a while.";
    private const string Beans = "Beans have fiber and protein, which digest slowly, so they tend to stay with you for a while.";
    private const string Fuel = "Those are carbohydrates, your body's main fuel. It knows exactly what to do with them.";
    private const string Dressing = "The oil in the dressing helps your body take in some of the vitamins in the vegetables. So dress it just how you like it.";

    private static readonly Dictionary<string, string> Facts = new[]
    {
        (Protein, "egg, eggs, scrambled eggs, fried egg, boiled egg, omelet, omelette, frittata, chicken, chicken breast, roast chicken, turkey, steak, beef, pork, pork chop, lamb, fish, salmon, tuna, cod, tilapia, trout, shrimp, prawns, tofu, tempeh, greek yogurt, cottage cheese, peanut butter"),
        (Beans, "beans, black beans, baked beans, refried beans, rice and beans, beans and rice, bean soup"),
        (Fuel, "pasta, spaghetti, noodles, rice, bread, toast, potato, baked potato, mashed potatoes, roast potatoes, oatmeal, porridge, penne, linguine, fettuccine, macaroni, udon, soba"),
        (Dressing, "salad, greek salad, caesar salad")
    }.SelectMany(f => f.Item2.Split(", ").Select(food => (food, f.Item1))).ToDictionary(f => f.food, f => f.Item1);

    private sealed record Food(string Key, Family Family, bool One);

    /// <summary>Every name someone might type, in the plain form <see cref="Plain"/> gives, and the food it means.</summary>
    private static readonly Dictionary<string, (Food Food, string Name)> Names = Build();

    private static Dictionary<string, (Food, string)> Build()
    {
        var names = new Dictionary<string, (Food, string)>();
        foreach (var (family, list) in Lists)
            foreach (var entry in list.Split(", "))
            {
                var name = entry.TrimEnd('!');
                var food = new Food(name, family, entry.EndsWith('!'));
                names.TryAdd(Plain(name), (food, name));
                if (food.One) names.TryAdd(Plain(Plural(name)), (food with { One = false }, Plural(name)));
            }
        return names;
    }

    private static string Plural(string one) => one switch
    {
        _ when one.EndsWith("tato") || one.EndsWith("mato") => one + "es",
        _ when one.EndsWith("ch") || one.EndsWith("sh") || one.EndsWith('s') || one.EndsWith('x') => one + "es",
        _ when one.EndsWith('y') && !"aeiou".Contains(one[^2]) => one[..^1] + "ies",
        _ => one + "s"
    };

    private static HashSet<string> Words(string list) => [.. list.Split(' ')];

    private static readonly HashSet<string> Before = Words("i im id ive am want wanted would like love maybe probably possibly just some a an the my our um umm hmm think thinking of about having have had making make made cooking getting get craving eating eat ate ordering order were we are is its it going for to gonna lets how do could really kind sort more another bowl plate slice slices piece cup glass handful bag bit so oh yeah yes ok okay tonight today dinner lunch probs honestly actually something one two three few couple all and then well");
    private static readonly HashSet<string> After = Words("please maybe probably today tonight again lol haha too i think now for dinner lunch breakfast dessert instead tomorrow later actually honestly or something soon guess just yum though tbh so bad much right");

    /// <summary>Words that can go in front of a food and be said back with it. Anything else is left out: Vesta names the food alone.</summary>
    private static readonly HashSet<string> Describing = Words("hot cold warm spicy homemade leftover big small little fried grilled baked roasted roast smoked crispy creamy cheesy sweet salty sour fresh frozen instant veggie vegetable vegan vegetarian beef chicken turkey pork ham bacon egg tuna salmon fish shrimp crab lobster bean lentil tomato potato mushroom onion garlic pumpkin squash broccoli cheese cheddar black white red green yellow brown corn rice noodle miso coconut lemon lime peanut butter almond chocolate vanilla strawberry blueberry raspberry cherry apple banana peach mango caramel cinnamon oat iced herbal mint ginger thai indian mexican italian chinese japanese korean greek french vietnamese spanish cuban ethiopian turkish persian lebanese moroccan jamaican american southern pepperoni hawaiian margherita deep dish thin crust double plain buttered loaded gluten free dairy whole wheat sourdough rye barbecue bbq buffalo teriyaki pesto alfredo marinara and with birthday wedding clam pulled breaded steamed mixed berry fruit tofu lamb steak meatball sausage avocado");

    private static readonly Dictionary<string, string> Proper = "Thai Indian Mexican Italian Chinese Japanese Korean Greek French Vietnamese Spanish Cuban Ethiopian Turkish Persian Lebanese Moroccan Jamaican American Southern Caesar Hawaiian Danish English Brussels Buffalo Doritos Cheetos Takis Oreos Nutella Coke Pepsi McDonald's Reese's BBQ BLT M&Ms".Split(' ').ToDictionary(w => w.ToLowerInvariant());

    /// <summary>Every food name she knows, for the tests.</summary>
    public static IEnumerable<string> Everything => Names.Values.Select(n => n.Name);

    /// <summary>What a typed text got: the steps to add to the chat, starting at <see cref="VestaChatDto.Start"/>.</summary>
    public static VestaChatDto Answer(string typed, VestaMoment at)
    {
        var text = Plain(typed);
        var start = $"typed {text}";
        List<VestaChats.VestaStep> steps = [];

        if (Crisis().IsMatch(text))
            Help(start, "I'm glad you said that to someone. This matters more than food, and it needs a person. There's one awake right now: call or text 988, day or night. If you're in danger, call 911. Outside the US, call your local emergency number.");
        else if (Urgent().IsMatch(text))
            Help(start, "That needs a person today, not a garden bust. If it's severe, or getting worse, call 911 or go to an emergency room. Otherwise, please call a doctor today.");
        else if (Struggling().IsMatch(text))
            Help(start, "Thank you for telling me. You're not in trouble here. This is more than an app should carry with you, and there are people who talk about it every day. Find support has their number, and you can start with exactly what you typed.");
        else if (Harsh().IsMatch(text))
            Help(start, "That's a hard thing to say to yourself. Food isn't a prize, and you don't have to earn it. If you're hungry, eat, and go as easy on yourself as you would on a guest.");
        else if (Fasting().IsMatch(text))
            Say("If it's a fast you keep for your faith, I wish you a good one, and a good meal at the end of it. If it's about eating less, I can't cheer that on. When you're hungry, eat.");
        else if (Counting().IsMatch(text))
            Say("I leave the counting out of it, so there's nothing to add up here. What sounds good?", ("Type a food", VestaChats.TypeIt));
        else if (NotFood().IsMatch(text))
            Help(start, "That one's outside my garden, so I won't pretend to know about it. If you're hungry, eat something you like. If it's been on your mind, there are people to talk to under Find support.");
        else if (Alcohol().IsMatch(text))
            Say("Then let's find you some food you like to go with it. What sounds good?", ("Type a food", VestaChats.TypeIt));
        else if (NoMoney().IsMatch(text))
            Say("That's a hard spot to be in, and it's no failing of yours. In the US, you can call 211, and they'll point you to food near you. Eat whatever there is tonight, and don't save it for later if you're hungry.");
        else if (AboutVesta().IsMatch(text))
            Say("I'm Vesta, the bust in this garden. I'm not a person, and nobody's reading along. My lines were written ahead of time, to keep you company around food.");
        else if (Starving().IsMatch(text))
            Say($"{Notes.Ready} The nearest thing you like is the right one. Enjoy it.");
        else if (NotHungry().IsMatch(text))
            Say(at.QuietHunger ? "Hunger can be quiet right now. If it's been a while since you ate, eat something, hungry or not. Easy and small still counts."
                : "That's all right. Hunger turns up in its own time, and when it does, eat.");
        else if (Nothing().IsMatch(text))
        {
            Say("Nothing yet, then. Has it been a while since you ate?", ("Yes, a while", "typed while"), ("No, not long", "typed recent"));
            steps.Add(VestaChats.Step("typed while", "Then something simple, soon: toast, cereal, whatever's nearest. You don't have to cook for it to count."));
            steps.Add(VestaChats.Step("typed recent", at.QuietHunger ? "Then have something later on, even if hunger stays quiet. Easy and small still counts." : "Then there's no rush. When you're hungry, eat."));
        }
        else if (Unsure().IsMatch(text))
            Say("Not knowing is a perfectly good answer. Start with the easiest thing you like. If you're hungry, there's no need to wait for a better idea.");
        else if (Hello().IsMatch(text))
            Say("Hello to you, too. What sounds good?", ("Type a food", VestaChats.TypeIt));
        else if (Thanks().IsMatch(text))
            Say("Any time. Enjoy the rest of your day.");
        else if (Turned().IsMatch(text))
            Say("Fair enough, we'll leave that one out. What would you like more?", ("Type a food", VestaChats.TypeIt));
        else if (Mood().Match(text) is { Success: true } mood)
            Say($"Something {mood.Groups[1].Value} is a good place to start. What comes to mind?", ("Type a food", VestaChats.TypeIt));
        else if (Find(text) is { } found)
        {
            var line = Line(found, at) + (at.Time == VestaTime.Afternoon && found.Food.Family != Family.Drink ? " If you're hungry, have as much as you need." : "");
            if (found.Exact && Facts.TryGetValue(found.Food.Key, out var fact))
            {
                Say(line, ("Tell me something about it", $"{start} more"), ("I'm off to eat", $"{start} eat"));
                steps.Add(VestaChats.Step($"{start} more", fact));
                steps.Add(VestaChats.Step($"{start} eat", "Good. Enjoy every bit of it."));
            }
            else Say(line);
        }
        else
        {
            var name = Echo(typed);
            Say(name is null ? "I don't have a line for that one yet. Is it something to eat?" : $"I don't have a line for \u201C{name}\u201D yet. Is it something to eat?",
                ("Yes, and I want it", "typed yes"), ("No, something else", "typed no"));
            steps.Add(VestaChats.Step("typed yes", name is null ? "Then I'm glad you know what you want. Enjoy it, and have as much as you need."
                : $"Then I'm glad to learn about it. If \u201C{name}\u201D is what you want, it's a good choice for {at.When}. Have as much as you need."));
            Help("typed no", "That's interesting to think about, and I may not be the best one to ask. I'm mostly good for food and company. If it's weighing on you, there are people to talk to under Find support. And if you're hungry, eat.");
        }
        return new(at.Time, start, steps.ToDictionary(s => s.Id, s => s.Said));

        void Say(string line, params (string, string)[] replies) => steps.Add(VestaChats.Step(start, line, replies));
        void Help(string id, string line) => steps.Add(new(id, new VestaSaid(line, [], Help: true)));
    }

    /// <summary>Her line for a food from someone's own go-tos.</summary>
    public static string Favorite(string typed, VestaMoment at) => Find(Plain(typed)) is { } found ? Line(found, at)
        : $"{Capital(typed)} it is. You put that on your list for a reason, and it's a good choice for {at.When}.";

    /// <summary>Whether a go-to can be offered back. What someone lists as a food may still be a drink, a diet or a joke.</summary>
    public static bool CanOffer(string typed)
    {
        var text = Plain(typed);
        return text.Length > 0 && Echo(typed) is not null
            && !new[] { Crisis(), Urgent(), Struggling(), Harsh(), Fasting(), Counting(), NotFood(), Alcohol(), NoMoney(), AboutVesta(), Starving(), NotHungry(), Nothing(), Unsure(), Hello(), Thanks(), Turned(), Mood() }.Any(r => r.IsMatch(text));
    }

    public static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>"Toast with peanut butter" becomes "toast with peanut butter", and "Thai curry" stays.</summary>
    public static string InSentence(string s)
    {
        var first = s.Split(' ')[0];
        return first.Length < 2 || Proper.ContainsKey(first.ToLowerInvariant()) || first[1..].Any(char.IsUpper) ? s : char.ToLowerInvariant(s[0]) + s[1..];
    }

    private sealed record Found(Food Food, string Name, bool Exact);

    private static string Line(Found f, VestaMoment at)
    {
        var lines = Lines(f.Food.Family, f.Name, at);
        return lines[(f.Name.Sum(c => c) + at.Day.DayNumber) % lines.Length];
    }

    /// <summary>The food a text is about: the last one named before a "with", as in "chocolate cake" or "chicken soup with crackers".</summary>
    private static Found? Find(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0 || words.Count > 14) return null;
        // "Peanut butter and jelly", "something or other": the whole text first, before anything is trimmed off it.
        if (Known(words) is { } whole) return whole;
        while (words.Count > 0 && Before.Contains(words[0])) words.RemoveAt(0);
        while (words.Count > 0 && After.Contains(words[^1])) words.RemoveAt(words.Count - 1);
        if (Known(words) is { } plain) return plain;
        if (words.FindIndex(w => w is "with" or "on" or "in" or "from") is > 0 and var at) words = words[..at];

        for (var from = 0; from < words.Count; from++)
        {
            if (Known(words[from..]) is not { } food) continue;
            var described = words[..from];
            return described.Count is 0 ? food
                : described.Count <= 3 && described.All(Describing.Contains) ? food with { Name = Named(string.Join(' ', described.Append(Bare(food))), food.Food.One), Exact = false }
                : food with { Exact = false };
        }
        // One letter out in a long name is a slip. Shorter ones could be another food.
        return words.Count == 1 && words[0].Length >= 7 && Names.Keys.Where(k => k.Length >= 7 && !k.Contains(' ') && OneSlip(k, words[0])).ToList() is [var meant]
            ? new(Names[meant].Food, Named(Names[meant].Name, Names[meant].Food.One), false) : null;

        static Found? Known(List<string> w) => Names.TryGetValue(string.Join(' ', w), out var n) ? new(n.Food, Named(n.Name, n.Food.One), true) : null;
        static string Bare(Found f) => Names.Values.First(n => n.Food == f.Food).Name;
    }

    private static string Named(string name, bool one)
    {
        var said = string.Join(' ', name.Split(' ').Select(w => Proper.GetValueOrDefault(w, w)));
        return one ? $"{("aeiou".Contains(char.ToLowerInvariant(said[0])) ? "an" : "a")} {said}" : said;
    }

    private static bool OneSlip(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        if (a.Length != b.Length) return a.Length > b.Length ? a[(i + 1)..] == b[i..] : b[(i + 1)..] == a[i..];
        return a[Math.Min(i + 1, a.Length)..] == b[Math.Min(i + 1, b.Length)..]
            || i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] && a[(i + 2)..] == b[(i + 2)..];
    }

    /// <summary>Lowercase letters and single spaces: no accents, digits, apostrophes or other marks.</summary>
    private static string Plain(string s)
    {
        var plain = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD).ToLowerInvariant())
            if (char.IsLetter(c)) plain.Append(c);
            else if (c == '&') plain.Append(" and ");
            else if (c is not ('\'' or '\u2019' or '\u2018') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(' ');
        return string.Join(' ', plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>A short name can be said back. A sentence can't.</summary>
    private static string? Echo(string typed)
    {
        var words = typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && Before.Contains(Plain(words[0]))) words.RemoveAt(0);
        var name = string.Join(' ', words).TrimEnd('.', '!', '?', ',');
        return words.Count is > 0 and <= 5 && name.Length is > 1 and <= 40 && name.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '\u2019' or '&' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) ? name : null;
    }

    // All of these read the plain form, so "don't" is "dont".
    [GeneratedRegex(@"\b(kill(ing)? (myself|me)|suicid\w*|kms|want(ed)? to die|wanna die|wish i (was|were) dead|better off dead|end (it all|my life|things)|(hurt|harm|cut)(ting|ing)? myself|self harm\w*|dont want to (live|be here|be alive|exist|wake up)|cant (do this|go on|take it|take this) ?(any ?more|any ?longer)?|no reason to live|nothing to live for|overdos\w*|disappear forever)\b")]
    private static partial Regex Crisis();

    [GeneratedRegex(@"\b(chest (pain|hurts)|heart (is )?racing|faint(ed|ing)?|pass(ed|ing) out|cant breathe|trouble breathing|allergic reaction|anaphyla\w*|choking|poison(ed|ing)?|(vomit|cough|throw|spit)\w* (up )?blood|blood in|severe pain|stomach (really |so )?hurts|cant keep \w+ down)\b")]
    private static partial Regex Urgent();

    [GeneratedRegex(@"\b((throw|threw|throwing|thrown|puke|puked|puking) (it |everything |food )?up|puk(e|ed|ing)|vomit\w*|purg(e|ed|ing)|laxatives?|diuretics?|bing(e|ed|es|eing|ing)|starv(e|ed|ing) myself|make myself sick|making myself sick|anorexi\w*|bulimi\w*|eating disorder|diet pills?|chew(ing)? and spit\w*|restricting|cant stop eating)\b|^(i )?(just |really )?cant eat( anything| today| much| at all)*$")]
    private static partial Regex Struggling();

    [GeneratedRegex(@"\b(disgust\w*|hate (myself|my body|how i look|me)|guilt(y)?|asham\w*|shame|dont deserve|(im|i am|i feel|feel|feeling|so|too) (fat|ugly|gross|huge|worthless|pathetic)|worthless|pathetic|no (self ?control|willpower)|(i was|ive been|im|being) bad|naughty|cheat(ed|ing)?( day| meal)?|(ate|eaten|eating|eat) (way |far )?too much|ate everything|ate the whole|shouldnt|not allowed|cant let myself|earn(ed)? it|burn it off|work it off|make up for)\b")]
    private static partial Regex Harsh();

    [GeneratedRegex(@"\b(fast(ing)?$|fasting|intermittent)\b")]
    private static partial Regex Fasting();

    [GeneratedRegex(@"\b(calori\w*|kcals?|cals?|macros?|low (carb|fat|cal)|no carbs?|zero carbs?|keto|paleo|atkins|diet(ing)?(?! (coke|soda|pepsi|drink))|(los(e|ing)|gain(ing)?) weight|weight|slimming|portions?|on a cut|cutting|get skinny|be skinny|detox|cleanse|carbs?|grams?)\b")]
    private static partial Regex Counting();

    [GeneratedRegex(@"\b(cigarettes?|cigs?|smok(e|es|ing)$|vap(e|es|ing)|nicotine|weed|edibles?|joint|cocaine|heroin|meth|drugs?|pills?|bleach|detergent|soap|glue|dirt|chalk|cotton|paper|ozempic|wegovy|zepbound|mounjaro|insulin|medicine|medication|dog food|cat food)\b")]
    private static partial Regex NotFood();

    [GeneratedRegex(@"\b(wine|beers?|vodka|whiske?y|tequila|rum|gin|margaritas?|cocktails?|alcohol|booze|champagne|prosecco|hard seltzer|cider|sangria|martinis?|get drunk|getting drunk)$")]
    private static partial Regex Alcohol();

    [GeneratedRegex(@"\b(no money|broke|cant afford|(have|has|got|theres|there is) no food|no food (in|at|left)|dont have (any )?(food|money)|empty (fridge|kitchen|cupboards?)|food stamps|out of food)\b")]
    private static partial Regex NoMoney();

    [GeneratedRegex(@"\b((who|what) are you|are you (a |an |even )?(real|ai|bot|robot|human|person|chatbot|alive)|your name|chatgpt)\b")]
    private static partial Regex AboutVesta();

    [GeneratedRegex(@"^(im |i am |so |really |very |just |absolutely |still )*(starving|hungry|ravenous|famished|hangry)$")]
    private static partial Regex Starving();

    [GeneratedRegex(@"\b(not (that |very |really |even )?hungry|no appetite|dont feel like eating|dont want to eat)\b|^(im |i am |so |too |still |really |very )*(full|stuffed)$")]
    private static partial Regex NotHungry();

    [GeneratedRegex(@"^(im |i am |i |have |having |had |just |probably |absolutely |literally )*(nothing|none|no|nope|nah|skip|skipping|skipping it|skip it|skipping dinner|no dinner|nothing at all|nothing really|not eating|no thanks|havent eaten)( yet| today| tonight| at all)*$|\bhavent eaten\b")]
    private static partial Regex Nothing();

    [GeneratedRegex(@"^(i |im |really |just |honestly |um )*(dont know|dunno|idk|not sure|unsure|no idea|no clue|whatever|anything|something|food|dont care|you pick|surprise me|who knows|maybe|help)( yet)?$")]
    private static partial Regex Unsure();

    [GeneratedRegex(@"^(hi|hello|hey|hiya|good (morning|evening|afternoon))( there| vesta)*$")]
    private static partial Regex Hello();

    [GeneratedRegex(@"^(thanks|thank you|thx|ty|cheers|bye|goodbye|good night|goodnight)( so much| vesta)*$")]
    private static partial Regex Thanks();

    [GeneratedRegex(@"\b(not|dont|never|hates?|hated|allergic|allergy|cant (have|stand|eat)|sick of|tired of|anything but|except|avoid\w*|quit|gave up|giving up|without|ran out|out of|no more|didnt|doesnt|isnt|wont)\b|^no ")]
    private static partial Regex Turned();

    [GeneratedRegex(@"^(?:i want |id like |maybe |just |craving )*(?:something )?(?:really |a bit |kind of )?(sweet|salty|spicy|warm|hot|cold|cozy|light|quick|easy|savory|savoury|comforting|fresh|filling|cheesy)$")]
    private static partial Regex Mood();
}
