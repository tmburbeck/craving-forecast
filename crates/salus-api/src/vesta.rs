//! Vesta companion chats and rule-based food/safety responder (no AI service, nothing stored).

use std::collections::{BTreeMap, HashMap};
use std::sync::OnceLock;

use chrono::{Datelike, NaiveDate, NaiveDateTime, NaiveTime, TimeZone};
use chrono_tz::Tz;
use regex::Regex;
use unicode_normalization::UnicodeNormalization;

use salus_core::contracts::{VestaChatDto, VestaReply, VestaSaid, VestaTime};
use salus_core::forecasting::CravingWindow;
use salus_core::loop_state::Mood;
use salus_core::models::{CheckIn, SleepQuality};
use salus_core::presentation::{Notes, TimeText, WeeklyText};

pub struct VestaMoment {
    pub time: VestaTime,
    pub day: NaiveDate,
    pub hour: i32,
    pub cold: bool,
    pub quiet_hunger: bool,
    pub windows: Vec<CravingWindow>,
    pub sleep: Option<SleepQuality>,
    pub earlier: Option<CheckIn>,
    pub go_tos: Vec<String>,
    pub trying: Option<String>,
}

impl VestaMoment {
    pub fn weekday_name(&self) -> &'static str {
        match self.day.weekday() {
            chrono::Weekday::Mon => "Monday",
            chrono::Weekday::Tue => "Tuesday",
            chrono::Weekday::Wed => "Wednesday",
            chrono::Weekday::Thu => "Thursday",
            chrono::Weekday::Fri => "Friday",
            chrono::Weekday::Sat => "Saturday",
            chrono::Weekday::Sun => "Sunday",
        }
    }

    pub fn when(&self) -> String {
        let part = match self.time {
            VestaTime::Morning => "morning",
            VestaTime::Afternoon => "afternoon",
            _ => "night",
        };
        format!("a {} {part}", self.weekday_name())
    }
}

const START: &str = "start";
const TYPE_IT: &str = "";

fn step(id: &str, line: impl Into<String>, replies: &[(&str, &str)]) -> (String, VestaSaid) {
    (
        id.to_string(),
        VestaSaid {
            line: line.into(),
            replies: replies
                .iter()
                .map(|(t, n)| VestaReply {
                    text: (*t).to_string(),
                    next: (*n).to_string(),
                })
                .collect(),
            help: false,
        },
    )
}

fn help_step(id: &str, line: impl Into<String>) -> (String, VestaSaid) {
    (
        id.to_string(),
        VestaSaid {
            line: line.into(),
            replies: Vec::new(),
            help: true,
        },
    )
}

pub struct VestaChats;

impl VestaChats {
    pub fn time_at(hour: i32) -> VestaTime {
        match hour {
            4..=11 => VestaTime::Morning,
            12..=15 => VestaTime::Afternoon,
            16..=19 => VestaTime::Dinner,
            _ => VestaTime::AfterDinner,
        }
    }

    pub fn is_cold(local: NaiveDateTime, tz: Tz) -> bool {
        let month = local.month();
        if !(month >= 11 || month <= 2) {
            return false;
        }
        // Heuristic matching .NET IsDaylightSavingTime in July (northern hemisphere summer DST).
        let july = NaiveDate::from_ymd_opt(local.year(), 7, 1)
            .unwrap()
            .and_time(NaiveTime::from_hms_opt(12, 0, 0).unwrap());
        let jan = NaiveDate::from_ymd_opt(local.year(), 1, 1)
            .unwrap()
            .and_time(NaiveTime::from_hms_opt(12, 0, 0).unwrap());
        use chrono::Offset;
        let july_off = tz
            .from_local_datetime(&july)
            .earliest()
            .map(|d| d.offset().fix().local_minus_utc());
        let jan_off = tz
            .from_local_datetime(&jan)
            .earliest()
            .map(|d| d.offset().fix().local_minus_utc());
        match (july_off, jan_off) {
            (Some(j), Some(w)) => j > w,
            _ => false,
        }
    }

    pub fn for_moment(at: &VestaMoment) -> VestaChatDto {
        let mut steps: BTreeMap<String, VestaSaid> = match at.time {
            VestaTime::Morning => Self::morning(at),
            VestaTime::Afternoon => Self::afternoon(at),
            VestaTime::Dinner => {
                let mut v = Self::dinner(at);
                v.extend(Self::go_tos(at));
                v
            }
            VestaTime::AfterDinner => Self::after_dinner(at),
        }
        .into_iter()
        .collect();

        if let Some(title) = &at.trying {
            steps.insert(
                "trying".into(),
                step(
                    "trying",
                    format!("You picked \u{201C}{title}\u{201D} for this week. How's that going?"),
                    &[
                        ("It's helping", "tryyes"),
                        ("Not really", "tryno"),
                        ("I forgot about it", "tryforgot"),
                    ],
                )
                .1,
            );
            steps.insert(
                "tryyes".into(),
                step("tryyes", "I'm glad. You noticed it yourself, and that's the part that stays with you.", &[]).1,
            );
            steps.insert(
                "tryno".into(),
                step("tryno", "That's good to know, too. No idea fits every week, and you can let this one go any time in your weekly story.", &[]).1,
            );
            steps.insert(
                "tryforgot".into(),
                step("tryforgot", "That's allowed. It'll wait for you, and there's nothing to catch up on.", &[]).1,
            );
            if let Some(start) = steps.get_mut(START) {
                start.replies.push(VestaReply {
                    text: "About what I'm trying".into(),
                    next: "trying".into(),
                });
            }
        }

        VestaChatDto {
            time: at.time,
            start: START.into(),
            steps,
        }
    }

    fn hungry(c: Option<&CheckIn>) -> bool {
        c.and_then(|x| x.cues.as_ref())
            .is_some_and(|cues| cues.iter().any(|q| WeeklyText::may_be_hunger(*q)))
    }

    fn next_window(at: &VestaMoment, from: i32, to: i32) -> Option<i32> {
        at.windows
            .iter()
            .map(|w| w.start_hour)
            .filter(|&h| h > at.hour && h >= from && h <= to)
            .min()
    }

    fn morning(at: &VestaMoment) -> Vec<(String, VestaSaid)> {
        let open = match at.sleep {
            Some(SleepQuality::Poor) => "Morning. Last night was a short one, you said. How's the energy so far?",
            Some(SleepQuality::Good) => "Morning. You slept well, by your own account. How's the energy today?",
            _ => "Morning. How's the energy today?",
        };
        let dragging = if at.sleep == Some(SleepQuality::Poor) {
            "No wonder, after a short night. Have you had anything yet?"
        } else {
            "Oh, that's a slow way to start. Have you had anything yet?"
        };
        let not_hungry = if at.quiet_hunger {
            "Hunger can be quiet right now, so it may not tell you when it's time. If it's been a while since you ate, eat something, hungry or not. Is there something easy nearby?"
        } else {
            "That's all right. Some stomachs wake up later than the rest of us. Is there something you could take with you, in case?"
        };
        vec![
            step("start", open, &[("Dragging", "dragging"), ("Pretty good", "good"), ("Ask me after coffee", "aftercoffee")]),
            step("dragging", dragging, &[("Just coffee", "coffee"), ("Toast", "toast"), ("I'm not hungry yet", "nothungry")]),
            step("good", "Love to hear it. Anything you'd thank for that?", &[("I slept well", "slept"), ("I had a real breakfast", "breakfast")]),
            step("aftercoffee", "Fair enough. I'll hold my questions.", &[]),
            step("coffee", "Coffee's good company at this hour. Want a thought on getting the rest of you going?", &[("Sure", "fuel"), ("Just coffee for now", "justcoffee")]),
            step("toast", "Toast was a good call. Did it do the job, or are you still hungry?", &[("Still hungry", "still"), ("It did the job", "did")]),
            step("nothungry", not_hungry, &[("Yogurt", "yogurt"), ("Not really", "nothing")]),
            step("slept", "Sleep does a lot of quiet work. Enjoy having a good one behind you.", &[]),
            step("breakfast", "Well done, you. What was it?", &[("Eggs and toast", "eggs"), ("Something from home", "home"), ("Something quick", "quick"), ("Something else", TYPE_IT)]),
            step("fuel", "Carbohydrates are your body's main fuel, so toast, fruit or cereal gives it something to run on. What's in the kitchen?", &[("A banana", "banana"), ("Leftover pizza", "pizza"), ("Something else", TYPE_IT)]),
            step("justcoffee", "Coffee it is. Breakfast still counts if it turns up late.", &[]),
            step("still", "Then have some more. Would you like it to last a bit longer this time?", &[("Yes", "last"), ("Just more toast", "moretoast")]),
            step("did", "Good. Go and get your morning.", &[]),
            step("yogurt", if at.quiet_hunger { "Yogurt's a gentle way to start. Good choice." } else { "Yogurt's a good traveler. It'll be there when you want it." }, &[]),
            step("nothing", if at.quiet_hunger { "Then something easy, as soon as you can get to it: toast, a smoothie, whatever goes down well." } else { "Then I hope you sit near somebody with excellent snacks." }, &[]),
            step("quick", "Quick still counts. You fed yourself on a busy morning.", &[]),
            step("eggs", "A classic. Toast for fuel, eggs to help it last. You know what you're doing.", &[]),
            step("home", "Oh, that's a plate of being looked after. What a good way to start the day.", &[]),
            step("banana", "Banana and coffee. That's a very respectable morning.", &[]),
            step("pizza", "Pizza for breakfast is an excellent decision. Crust for fuel, cheese for protein, and no cooking.", &[]),
            step("last", "Put an egg, some cheese or peanut butter on it. The protein takes longer to digest, so it should see you further into the morning.", &[]),
            step("moretoast", "More toast, then. Some mornings are just toast mornings.", &[]),
        ]
    }

    fn afternoon(at: &VestaMoment) -> Vec<(String, VestaSaid)> {
        let open = if Self::hungry(at.earlier.as_ref()) {
            "When you checked in earlier, your body was asking for food. How's it going now?".into()
        } else if at.earlier.is_some() {
            "You checked in earlier, so I know today's had some pull in it. How's it going now?".into()
        } else if at.windows.iter().any(|w| at.hour >= w.start_hour && at.hour <= w.end_hour) {
            "This is about when your afternoons get a little loud. How's it going in there?".into()
        } else if let Some(h) = Self::next_window(at, 12, 17) {
            format!("Your afternoons tend to get a little loud around {}. How's it going so far?", TimeText::hour(h))
        } else {
            "Just stopping by. How's the afternoon treating you?".into()
        };
        let starving = if let Some(liked) = at.go_tos.first() {
            format!("{} You've told Salus you like {}. Is that nearby, or something else good?", Notes::READY, VestaFoods::in_sentence(liked))
        } else {
            format!("{} Is there something good nearby?", Notes::READY)
        };
        vec![
            step("start", open, &[("I want chocolate", "choc"), ("I want something salty", "salty"), ("Something else", TYPE_IT), ("I'm starving", "starving"), ("Fine, actually", "fine")]),
            step("choc", format!("Oh, chocolate. {} afternoons were made for it. When did you last eat?", at.weekday_name()), &[("It's been a while", "awhile"), ("I just had lunch", "lunch")]),
            step("starving", starving, &[("Yes", "goeat"), ("Not really", "notreally")]),
            step("fine", "Glad to hear it. I'll leave you alone, then.", &[]),
            step("awhile", "Then some of this could be plain hunger, and hunger means eat. Have the chocolate, and anything else that sounds good with it. What would that be?", &[("Peanut butter", "pb"), ("Just the chocolate", "just")]),
            step("lunch", "So it might be a chocolate-sounds-good thing, or a need-a-break thing. Both are allowed. Which feels closer?", &[("It just sounds good", "just2"), ("I need a break", "break")]),
            step("goeat", "Go. We can talk another time.", &[]),
            step("notreally", "That's annoying. What's the closest thing you'd enjoy?", &[("A café", "cafe"), ("A vending machine", "vending"), ("Something else", TYPE_IT)]),
            step("pb", "Oh, excellent pairing. Those two have been friends a long time.", &[("Why does it work so well?", "why"), ("Eating it now", "now")]),
            step("just", "Then just the chocolate. A classic for a reason. Enjoy it.", &[]),
            step("just2", "Then go for it. You know what you like, and that's a good thing to know.", &[]),
            step("break", "Then take one, with or without the chocolate. Where would you go for a few quiet minutes?", &[("Outside, chocolate in hand", "outside"), ("I can't leave my desk", "desk")]),
            step("cafe", "Good thinking. Get something that'll hold you. The rest of the afternoon can wait.", &[]),
            step("vending", "Then the vending machine is lunch's understudy today. Pick whatever looks good and have as much as you need.", &[]),
            step("why", "The chocolate gives you some fuel, and the peanut butter brings protein, which takes longer to digest. Together they may hold you until dinner. They're also delicious.", &[]),
            step("now", "Good. Enjoy the quiet while it lasts.", &[]),
            step("outside", "Oh, that's a lovely plan. Fresh air, chocolate, and nobody asking you for anything.", &[]),
            step("desk", "Then turn your chair away from the screen while you eat it. That's a break. A small one still counts.", &[]),
            step("salty", "Salty and crunchy is hard to argue with. When did you last eat?", &[("It's been a while", "saltyhungry"), ("I just had lunch", "saltyenjoy")]),
            step("saltyhungry", "Then you're probably hungry, and hungry means eat. Have the salty thing, and whatever else sounds good beside it.", &[]),
            step("saltyenjoy", "Then it just sounds good, and that's reason enough. Find a comfortable spot and enjoy it.", &[]),
        ]
    }

    fn go_tos(at: &VestaMoment) -> Vec<(String, VestaSaid)> {
        if at.go_tos.is_empty() {
            return Vec::new();
        }
        let n = at.go_tos.len().min(2);
        let d = at.day.num_days_from_ce() as usize;
        let foods: Vec<&str> = (0..n)
            .map(|i| at.go_tos[(d + i) % at.go_tos.len()].as_str())
            .collect();
        let joined = foods
            .iter()
            .map(|f| VestaFoods::in_sentence(f))
            .collect::<Vec<_>>()
            .join(" and ");
        let question = if foods.len() > 1 {
            "Would either of those"
        } else {
            "Would that"
        };
        let mut replies: Vec<VestaReply> = foods
            .iter()
            .enumerate()
            .map(|(i, f)| VestaReply {
                text: VestaFoods::capital(f),
                next: format!("goto-{i}"),
            })
            .collect();
        replies.push(VestaReply {
            text: "Something new".into(),
            next: "ideas".into(),
        });
        let mut out = vec![(
            "noidea".into(),
            VestaSaid {
                line: format!("You're in good company at this hour. You've told Salus you like {joined}. {question} do tonight?"),
                replies,
                help: false,
            },
        )];
        for (i, f) in foods.iter().enumerate() {
            out.push(step(&format!("goto-{i}"), VestaFoods::favorite(f, at), &[]));
        }
        out
    }

    fn dinner(at: &VestaMoment) -> Vec<(String, VestaSaid)> {
        let open = if Self::hungry(at.earlier.as_ref()) {
            "When you checked in earlier, your body was asking for food. Any plans for dinner?".into()
        } else if matches!(at.earlier.as_ref().and_then(|c| c.mood), Some(Mood::Stressed | Mood::Irritable | Mood::Restless)) {
            "Today sounded like a lot when you checked in. Any plans for dinner?".into()
        } else if matches!(at.earlier.as_ref().and_then(|c| c.mood), Some(Mood::Low | Mood::Lonely)) {
            "Today sounded a bit heavy when you checked in. Any plans for dinner?".into()
        } else if let Some(h) = Self::next_window(at, 17, 23) {
            format!("Hey, just checking in. Evenings tend to get a little loud for you around {}. Any plans for dinner?", TimeText::hour(h))
        } else {
            "Hey, just checking in. Any plans for dinner?".into()
        };
        let idea_key = if at.go_tos.is_empty() { "noidea" } else { "ideas" };
        let w = at.weekday_name();
        vec![
            step("start", open, &[("Pasta, I think", "pasta"), ("Something else", TYPE_IT), ("No idea yet", "noidea"), ("Probably skipping it", "skip"), ("Not now", "notnow")]),
            step("pasta", format!("Oh, pasta. Good call for a {w} night. What made you pick it?"), &[("I've been craving it", "sauce"), ("I just want to sit down", "sit"), ("It's easy", "easy"), ("My kids will eat it", "kids")]),
            step(idea_key, "You're in good company at this hour. Leave \"should\" out of it for a second. What sounds good: something cozy, something quick, or something you don't have to cook?", &[("Cozy", "warm"), ("Quick", "quick"), ("No cooking", "nocook")]),
            step("skip", "Okay. Is that not being hungry, or more of a day-got-away-from-you thing?", &[("I'm not hungry", "nothungry"), ("Too tired to deal with it", "tired"), ("I ate too much earlier", "earlier")]),
            step("notnow", "No problem. Enjoy your evening.", &[]),
            step("sauce", "Then tonight's the night. It's nice when dinner is the thing you've wanted all day.", &[("It's a family recipe", "sauceyes"), ("I'll eat it over the sink", "sink")]),
            step("sit", "Long one, then. Pasta and a comfortable chair sounds just right after a day like that.", &[("It really does", "sitend"), ("The TV will be on", "tv")]),
            step("easy", "Easy is a perfectly good reason. Want one idea for helping it last the evening?", &[("Sure", "idea"), ("Just pasta tonight", "justpasta")]),
            step("kids", "A dinner nobody argues with. That's worth something. Do you get to sit down with them?", &[("For about a minute", "minute"), ("Yes, actually", "kidsyes")]),
            step("warm", "Good night for it. Soup, chili, eggs on toast. Is any of that calling you?", &[("Chili", "chili"), ("Soup", "soup"), ("Eggs, actually", "eggs"), ("Something else", TYPE_IT)]),
            step("quick", "Tacos, a big salad, toast and whatever's in the fridge. Did one of those jump out?", &[("Tacos", "tacos"), ("A big salad", "salad"), ("Toast and whatever", "odds"), ("Something else", TYPE_IT)]),
            step("nocook", "Takeout, leftovers, a sandwich, a plate of odds and ends. All of them are dinner. Which one would feel like a relief?", &[("Takeout", "takeout"), ("Odds and ends", "odds")]),
            step("nothungry", if at.quiet_hunger { "Hunger can be quiet right now. If it's been a while since you ate, eat something, hungry or not. Easy and small still counts." } else { "Fair enough. Hunger sometimes turns up late. If it does, I hope there's something you like in the kitchen." }, &[]),
            step("tired", "Tired and hungry at once is rough. Then dinner gets to be very little work. What's the easiest thing in the house?", &[("Cereal", "cereal"), ("Something else", TYPE_IT), ("Honestly, nothing", "nothing")]),
            step("earlier", "Earlier doesn't have to be paid back. What do you notice in your body right now?", &[("A bit hungry, honestly", "hungry"), ("Still full", "full")]),
            step("sauceyes", format!("A family recipe, and on a {w}. What a lovely thing to do for yourself. Enjoy it while it's hot."), &[]),
            step("sink", "Sink pasta counts. You still made yourself dinner on a busy night.", &[]),
            step("sitend", "Go get your chair. I'll keep the fire going.", &[]),
            step("tv", format!("Dinner and a show. That's a very good {w}."), &[]),
            step("idea", "Add something with protein: beans, an egg, leftover chicken. It takes longer to digest, so dinner tends to hold you. Only if it sounds good.", &[("I've got white beans", "beans"), ("Nah, just pasta", "justpasta")]),
            step("justpasta", "Then just pasta. That's real fuel, and your body knows exactly what to do with it.", &[]),
            step("minute", "Then have your minute. And if you're still hungry once they've scattered, the pot's still there for you.", &[]),
            step("kidsyes", "That's the best seat in the house. I hope somebody tells a good story.", &[]),
            step("chili", format!("Oh, chili, great choice{}. Want to know why it keeps you going for a while?", if at.cold { " for this time of year" } else { "" }), &[("Tell me", "fills"), ("No, just hungry", "justchili"), ("It's a family recipe", "dad")]),
            step("soup", if at.cold { "Oh, soup. Just right for this time of year." } else { "Oh, soup. That's an evening taken care of." }, &[]),
            step("eggs", "Eggs for dinner is always a good idea. You'll be sitting down before you know it.", &[]),
            step("tacos", format!("{w} tacos. You've just made everybody's evening, including mine."), &[]),
            step("salad", "A big salad sounds great. Pile on everything you like. Want to know a good thing about the dressing?", &[("Go on", "dressing"), ("I just like it", "likeit")]),
            step("odds", "A very underrated dinner. Put a few things you like on a real plate and sit down with it, if you can.", &[]),
            step("takeout", "Smart. Let somebody else stand at the stove tonight. Order the thing you really want.", &[]),
            step("cereal", "Cereal's a fine dinner after a day like that. Favorite bowl, feet up.", &[]),
            step("nothing", "Then the kitchen's closed and dinner comes to you. Delivery, a neighbor, the place on the corner. Something warm, and then rest.", &[]),
            step("hungry", "Then dinner's on. Something you like, and no making up for lunch.", &[]),
            step("full", if at.quiet_hunger { "Then take your time. Fullness can hang around right now, so something small later on still counts as dinner." } else { "Then there's no rush. Dinner will keep until you want it." }, &[]),
            step("beans", "Oh, lovely. Pasta and beans have been keeping people going for centuries.", &[]),
            step("fills", "Beans have fiber and protein, which digest slowly, so a bowl tends to stay with you. Avocado on top would be lovely, if you have one.", &[("I do, actually", "avocado"), ("No avocado", "noavocado")]),
            step("justchili", "Then go and eat. The why can wait, the chili can't.", &[]),
            step("dad", "Then it's dinner and a bit of family in the same pot. Enjoy every spoonful.", &[]),
            step("dressing", "The oil helps your body take in some of the vitamins in the vegetables. So dress it just how you like it.", &[]),
            step("likeit", "That's the best reason there is.", &[]),
            step("avocado", format!("Oh, perfect. That's a proper {w} supper."), &[]),
            step("noavocado", "Then it's already complete. Find a big spoon and a warm corner.", &[]),
        ]
    }

    fn after_dinner(_at: &VestaMoment) -> Vec<(String, VestaSaid)> {
        vec![
            step("start", "How did dinner leave you feeling? Whatever comes to mind first.", &[("Comfortable", "comfy"), ("Uncomfortably full", "full"), ("Still hungry", "hungry"), ("I haven't eaten yet", "notyet")]),
            step("notyet", "Then dinner comes first, and I can wait. Something easy, something you like, and as much as you need.", &[]),
            step("comfy", "I'm so glad. What made it a good one?", &[("The food", "settled"), ("The company", "never")]),
            step("full", "That happens, and it passes. Comfy clothes, soft seat. Do you remember how dinner started?", &[("I was ravenous by then", "ravenous"), ("It was just delicious", "delicious"), ("I wasn't paying attention", "attention")]),
            step("hungry", "Then dinner isn't finished. What would round it off?", &[("Something sweet", "sweet"), ("More of the same", "more"), ("Something else", TYPE_IT)]),
            step("settled", "Then hats off to whoever cooked, and if that was you, take a bow.", &[]),
            step("never", "A full table is hard to beat. I'm happy you had that tonight.", &[]),
            step("ravenous", "That makes sense. A body that's been waiting that long wants dinner in a hurry. Would an idea for tomorrow be any use?", &[("Yes, please", "idea"), ("Not tonight", "later")]),
            step("delicious", "A perfectly good reason. What was the best part?", &[("One dish in particular", "dish"), ("Having everyone here", "everyone")]),
            step("attention", "Easily done, with a long day still going round your head. You got yourself fed, and there's another dinner tomorrow.", &[]),
            step("sweet", "Dessert's a lovely way to close the day. Find the good spoon.", &[]),
            step("more", "Good thing there's more. Go back for it.", &[]),
            step("idea", "Something in the afternoon with protein or fiber in it: nuts, yogurt, an apple and some cheese. They're slower to digest, so you may come to dinner hungry but not desperate.", &[]),
            step("later", "Then it'll keep. Put your feet up.", &[]),
            step("dish", "Then that's the one to remember. If somebody else made it, ask for the recipe.", &[]),
            step("everyone", "That's the part people remember. I hope the kitchen isn't too much of a wreck.", &[]),
        ]
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Family {
    WarmBowl,
    Noodles,
    Handheld,
    Plate,
    Comfort,
    Fresh,
    Breakfast,
    Snack,
    Sweet,
    Drink,
}

#[derive(Clone)]
struct Food {
    key: String,
    family: Family,
    one: bool,
}

struct FoodIndex {
    names: HashMap<String, (Food, String)>,
    facts: HashMap<&'static str, &'static str>,
}

fn food_index() -> &'static FoodIndex {
    static IDX: OnceLock<FoodIndex> = OnceLock::new();
    IDX.get_or_init(|| {
        let lists: &[(Family, &str)] = &[
            (Family::WarmBowl, "chili, chilli, soup, stew!, broth, chowder, gumbo, pho, ramen, congee, jook, porridge, risotto, curry!, dal, daal, dhal, lentils, beans, baked beans, black beans, refried beans, chickpeas, rice and beans, beans and rice, casserole!, pot roast, goulash, pozole, posole, minestrone, bisque, tagine!, jollof rice, jambalaya, bibimbap, hot pot, hotpot, miso soup, borscht, matzo ball soup, chicken noodle soup, lentil soup, bean soup, tomato soup, split pea soup, khichdi, sambar, feijoada, polenta, grits, shakshuka"),
            (Family::Noodles, "pasta, spaghetti, noodles, lasagna, lasagne, macaroni, penne, fettuccine, linguine, ravioli, tortellini, gnocchi, carbonara, bolognese, pad thai, lo mein, chow mein, udon, soba, spaghetti and meatballs, alfredo, ziti, baked ziti, japchae, instant noodles, orzo, pesto pasta"),
            (Family::Handheld, "taco!, burrito!, sandwich!, wrap!, burger!, hamburger!, cheeseburger!, hot dog!, corn dog!, quesadilla!, pita!, gyro!, kebab!, kabob!, falafel, shawarma, bagel!, panini!, sub!, hoagie!, slider!, empanada!, samosa!, spring roll!, egg roll!, dumpling!, potstickers, gyoza, pierogi, pierogies, arepa!, tamale!, pupusa!, banh mi, grilled cheese, blt!, pb&j, peanut butter and jelly, peanut butter sandwich!, sushi, sushi roll!, bao, calzone!, enchilada!, fajitas, sloppy joe!, tostada!, hot pocket!, patty!"),
            (Family::Plate, "chicken, turkey, steak!, beef, pork, pork chop!, ribs, lamb, ham, brisket, meatloaf, meatballs, sausage!, fish, salmon, tuna, cod, tilapia, trout, shrimp, prawns, crab, lobster, scallops, tofu, tempeh, seitan, chicken breast!, roast chicken, fried chicken, chicken wings, wings, chicken tenders, chicken nuggets, nuggets, chicken thighs, rice, fried rice, quinoa, couscous, potato!, baked potato!, sweet potato!, mashed potatoes, roast potatoes, stir fry!, stir-fry!, barbecue, bbq, teriyaki, roast!, paella, biryani, tikka masala, butter chicken, schnitzel!, adobo, bulgogi, eggplant, stuffed peppers, fish and chips, roast dinner!, leftovers, takeout, takeaway"),
            (Family::Comfort, "pizza, mac and cheese, macaroni and cheese, mac n cheese, fries, french fries, tater tots, nachos, poutine, pot pie!, chicken pot pie!, shepherd's pie, cottage cheese, bread, garlic bread, cornbread, biscuit!, onion rings, loaded fries, chinese food, thai food, indian food, mexican food, fast food, mcdonald's, dim sum"),
            (Family::Fresh, "salad!, caesar salad!, greek salad!, fruit salad, potato salad, pasta salad, fruit, apple!, banana!, orange!, clementine!, peach!, pear!, plum!, grapes, berries, strawberries, blueberries, raspberries, cherries, mango!, pineapple, watermelon, melon, kiwi!, avocado!, carrot!, celery, cucumber!, tomato!, broccoli, cauliflower, spinach, kale, asparagus, green beans, brussels sprouts, corn, corn on the cob, peas, edamame, mushrooms, zucchini, squash, veggies, vegetables, slaw, coleslaw, ceviche, poke, poke bowl!, grain bowl!, crudites, apple slices, plantains"),
            (Family::Breakfast, "egg!, eggs, scrambled eggs, fried egg!, boiled egg!, omelet!, omelette!, frittata!, quiche, toast, avocado toast, french toast, eggs on toast, eggs and toast, pancakes, waffle!, waffles, oatmeal, oats, overnight oats, cereal, granola, yogurt, yoghurt, greek yogurt, bacon, hash browns, breakfast burrito!, breakfast sandwich!, croissant!, english muffin!, muffin!, crepes, hash, parfait!, bacon and eggs, biscuits and gravy, toast with peanut butter, peanut butter toast"),
            (Family::Snack, "chips, crisps, popcorn, pretzels, crackers, cheese and crackers, cheese, string cheese, nuts, almonds, cashews, peanuts, pistachios, walnuts, trail mix, hummus, peanut butter, guacamole, chips and guacamole, chips and salsa, chips and dip, salsa, olives, pickle!, jerky, granola bar!, protein bar!, rice cakes, seaweed, charcuterie, cheese board!, apple and peanut butter, cheetos, doritos, takis, sunflower seeds, pumpkin seeds"),
            (Family::Sweet, "chocolate, dark chocolate, chocolate bar!, cookie!, brownie!, cake!, cupcake!, pie!, apple pie, pumpkin pie, ice cream, gelato, sorbet, frozen yogurt, popsicle!, donut!, doughnut!, candy, gummies, gummy bears, pudding, rice pudding, bread pudding, cheesecake, tiramisu, tart!, pastry!, cinnamon roll!, danish!, fudge, caramel, marshmallows, s'mores, baklava, churro!, mochi, flan, macaron!, scone!, banana bread, sundae!, milkshake!, trifle, cobbler, apple crisp, dessert, sweets, honey, jam, nutella, m&ms, reese's, oreos"),
            (Family::Drink, "coffee, tea, iced coffee, iced tea, latte!, cappuccino!, hot chocolate, cocoa, smoothie!, juice, orange juice, milk, water, soda, coke, diet coke, diet soda, pepsi, diet pepsi, lemonade, kombucha, boba, bubble tea, matcha, chai, sparkling water, protein shake!, shake!, energy drink!"),
        ];
        let mut names = HashMap::new();
        for &(family, raw_list) in lists {
            for entry in raw_list.split(", ") {
                let one = entry.ends_with('!');
                let name = entry.trim_end_matches('!');
                let food = Food {
                    key: name.to_string(),
                    family,
                    one,
                };
                names.entry(plain(name)).or_insert((food.clone(), name.to_string()));
                if one {
                    let pl = plural(name);
                    names
                        .entry(plain(&pl))
                        .or_insert((Food { one: false, ..food }, pl));
                }
            }
        }
        let protein = "There's protein in that, and protein takes longer to digest, so it tends to stay with you for a while.";
        let beans = "Beans have fiber and protein, which digest slowly, so they tend to stay with you for a while.";
        let fuel = "Those are carbohydrates, your body's main fuel. It knows exactly what to do with them.";
        let dressing = "The oil in the dressing helps your body take in some of the vitamins in the vegetables. So dress it just how you like it.";
        let mut facts = HashMap::new();
        for (fact, list) in [
            (protein, "egg, eggs, scrambled eggs, fried egg, boiled egg, omelet, omelette, frittata, chicken, chicken breast, roast chicken, turkey, steak, beef, pork, pork chop, lamb, fish, salmon, tuna, cod, tilapia, trout, shrimp, prawns, tofu, tempeh, greek yogurt, cottage cheese, peanut butter"),
            (beans, "beans, black beans, baked beans, refried beans, rice and beans, beans and rice, bean soup"),
            (fuel, "pasta, spaghetti, noodles, rice, bread, toast, potato, baked potato, mashed potatoes, roast potatoes, oatmeal, porridge, penne, linguine, fettuccine, macaroni, udon, soba"),
            (dressing, "salad, greek salad, caesar salad"),
        ] {
            for food in list.split(", ") {
                facts.insert(food, fact);
            }
        }
        FoodIndex { names, facts }
    })
}

fn plural(one: &str) -> String {
    if one.ends_with("tato") || one.ends_with("mato") || one.ends_with("ch") || one.ends_with("sh") || one.ends_with('s') || one.ends_with('x') {
        format!("{one}es")
    } else if one.ends_with('y') && !matches!(one.as_bytes().get(one.len().saturating_sub(2)), Some(b'a' | b'e' | b'i' | b'o' | b'u')) {
        format!("{}ies", &one[..one.len() - 1])
    } else {
        format!("{one}s")
    }
}

fn plain(s: &str) -> String {
    let mut out = String::new();
    for c in s.nfd().flat_map(char::to_lowercase) {
        if c.is_alphabetic() {
            out.push(c);
        } else if c == '&' {
            out.push_str(" and ");
        } else if !matches!(c, '\'' | '\u{2019}' | '\u{2018}') && !unicode_combining_mark(c) {
            out.push(' ');
        }
    }
    out.split_whitespace().collect::<Vec<_>>().join(" ")
}

fn unicode_combining_mark(c: char) -> bool {
    matches!(c as u32, 0x0300..=0x036F | 0x1AB0..=0x1AFF | 0x1DC0..=0x1DFF | 0x20D0..=0x20FF | 0xFE20..=0xFE2F)
}

fn rx(pattern: &str) -> Regex {
    Regex::new(pattern).expect("valid regex")
}

struct Patterns {
    crisis: Regex,
    urgent: Regex,
    struggling: Regex,
    harsh: Regex,
    fasting: Regex,
    counting: Regex,
    not_food: Regex,
    alcohol: Regex,
    no_money: Regex,
    about_vesta: Regex,
    starving: Regex,
    not_hungry: Regex,
    nothing: Regex,
    unsure: Regex,
    hello: Regex,
    thanks: Regex,
    turned: Regex,
    mood: Regex,
}

fn patterns() -> &'static Patterns {
    static P: OnceLock<Patterns> = OnceLock::new();
    P.get_or_init(|| Patterns {
        crisis: rx(r"\b(kill(ing)? (myself|me)|suicid\w*|kms|want(ed)? to die|wanna die|wish i (was|were) dead|better off dead|end (it all|my life|things)|(hurt|harm|cut)(ting|ing)? myself|self harm\w*|dont want to (live|be here|be alive|exist|wake up)|cant (do this|go on|take it|take this) ?(any ?more|any ?longer)?|no reason to live|nothing to live for|overdos\w*|disappear forever)\b"),
        urgent: rx(r"\b(chest (pain|hurts)|heart (is )?racing|faint(ed|ing)?|pass(ed|ing) out|cant breathe|trouble breathing|allergic reaction|anaphyla\w*|choking|poison(ed|ing)?|(vomit|cough|throw|spit)\w* (up )?blood|blood in|severe pain|stomach (really |so )?hurts|cant keep \w+ down)\b"),
        struggling: rx(r"\b((throw|threw|throwing|thrown|puke|puked|puking) (it |everything |food )?up|puk(e|ed|ing)|vomit\w*|purg(e|ed|ing)|laxatives?|diuretics?|bing(e|ed|es|eing|ing)|starv(e|ed|ing) myself|make myself sick|making myself sick|anorexi\w*|bulimi\w*|eating disorder|diet pills?|chew(ing)? and spit\w*|restricting|cant stop eating)\b|^(i )?(just |really )?cant eat( anything| today| much| at all)*$"),
        harsh: rx(r"\b(disgust\w*|hate (myself|my body|how i look|me)|guilt(y)?|asham\w*|shame|dont deserve|(im|i am|i feel|feel|feeling|so|too) (fat|ugly|gross|huge|worthless|pathetic)|worthless|pathetic|no (self ?control|willpower)|(i was|ive been|im|being) bad|naughty|cheat(ed|ing)?( day| meal)?|(ate|eaten|eating|eat) (way |far )?too much|ate everything|ate the whole|shouldnt|not allowed|cant let myself|earn(ed)? it|burn it off|work it off|make up for)\b"),
        fasting: rx(r"\b(fast(ing)?$|fasting|intermittent)\b"),
        // Rust regex has no negative lookahead; "diet (coke|soda|pepsi|drink)" is excluded in helper below.
        counting: rx(r"\b(calori\w*|kcals?|cals?|macros?|low (carb|fat|cal)|no carbs?|zero carbs?|keto|paleo|atkins|diet(ing)?|(los(e|ing)|gain(ing)?) weight|weight|slimming|portions?|on a cut|cutting|get skinny|be skinny|detox|cleanse|carbs?|grams?)\b"),
        not_food: rx(r"\b(cigarettes?|cigs?|smok(e|es|ing)$|vap(e|es|ing)|nicotine|weed|edibles?|joint|cocaine|heroin|meth|drugs?|pills?|bleach|detergent|soap|glue|dirt|chalk|cotton|paper|ozempic|wegovy|zepbound|mounjaro|insulin|medicine|medication|dog food|cat food)\b"),
        alcohol: rx(r"\b(wine|beers?|vodka|whiske?y|tequila|rum|gin|margaritas?|cocktails?|alcohol|booze|champagne|prosecco|hard seltzer|cider|sangria|martinis?|get drunk|getting drunk)$"),
        no_money: rx(r"\b(no money|broke|cant afford|(have|has|got|theres|there is) no food|no food (in|at|left)|dont have (any )?(food|money)|empty (fridge|kitchen|cupboards?)|food stamps|out of food)\b"),
        about_vesta: rx(r"\b((who|what) are you|are you (a |an |even )?(real|ai|bot|robot|human|person|chatbot|alive)|your name|chatgpt)\b"),
        starving: rx(r"^(im |i am |so |really |very |just |absolutely |still )*(starving|hungry|ravenous|famished|hangry)$"),
        not_hungry: rx(r"\b(not (that |very |really |even )?hungry|no appetite|dont feel like eating|dont want to eat)\b|^(im |i am |so |too |still |really |very )*(full|stuffed)$"),
        nothing: rx(r"^(im |i am |i |have |having |had |just |probably |absolutely |literally )*(nothing|none|no|nope|nah|skip|skipping|skipping it|skip it|skipping dinner|no dinner|nothing at all|nothing really|not eating|no thanks|havent eaten)( yet| today| tonight| at all)*$|\bhavent eaten\b"),
        unsure: rx(r"^(i |im |really |just |honestly |um )*(dont know|dunno|idk|not sure|unsure|no idea|no clue|whatever|anything|something|food|dont care|you pick|surprise me|who knows|maybe|help)( yet)?$"),
        hello: rx(r"^(hi|hello|hey|hiya|good (morning|evening|afternoon))( there| vesta)*$"),
        thanks: rx(r"^(thanks|thank you|thx|ty|cheers|bye|goodbye|good night|goodnight)( so much| vesta)*$"),
        turned: rx(r"\b(not|dont|never|hates?|hated|allergic|allergy|cant (have|stand|eat)|sick of|tired of|anything but|except|avoid\w*|quit|gave up|giving up|without|ran out|out of|no more|didnt|doesnt|isnt|wont)\b|^no "),
        mood: rx(r"^(?:i want |id like |maybe |just |craving )*(?:something )?(?:really |a bit |kind of )?(sweet|salty|spicy|warm|hot|cold|cozy|light|quick|easy|savory|savoury|comforting|fresh|filling|cheesy)$"),
    })
}

fn is_counting(text: &str) -> bool {
    let p = patterns();
    for m in p.counting.find_iter(text) {
        let word = m.as_str();
        if word == "diet" {
            let rest = text[m.end()..].trim_start();
            if ["coke", "soda", "pepsi", "drink"]
                .iter()
                .any(|d| rest == *d || rest.starts_with(&format!("{d} ")))
            {
                continue;
            }
        }
        return true;
    }
    false
}

pub struct VestaFoods;

impl VestaFoods {
    pub fn capital(s: &str) -> String {
        let mut chars = s.chars();
        match chars.next() {
            None => String::new(),
            Some(c) => c.to_uppercase().collect::<String>() + chars.as_str(),
        }
    }

    pub fn in_sentence(s: &str) -> String {
        let first = s.split(' ').next().unwrap_or("");
        let proper = ["thai", "indian", "mexican", "italian", "chinese", "japanese", "korean", "greek", "french", "vietnamese", "spanish", "cuban", "ethiopian", "turkish", "persian", "lebanese", "moroccan", "jamaican", "american", "southern", "caesar", "hawaiian", "danish", "english", "brussels", "buffalo", "doritos", "cheetos", "takis", "oreos", "nutella", "coke", "pepsi", "mcdonald's", "reese's", "bbq", "blt", "m&ms"];
        if first.len() < 2
            || proper.contains(&first.to_lowercase().as_str())
            || first.chars().skip(1).any(|c| c.is_uppercase())
        {
            s.to_string()
        } else {
            let mut chars = s.chars();
            match chars.next() {
                None => String::new(),
                Some(c) => c.to_lowercase().collect::<String>() + chars.as_str(),
            }
        }
    }

    fn named(name: &str, one: bool) -> String {
        if !one {
            return name.to_string();
        }
        let first = name.chars().next().map(|c| c.to_ascii_lowercase()).unwrap_or(' ');
        let art = if "aeiou".contains(first) { "an" } else { "a" };
        format!("{art} {name}")
    }

    fn line_for(family: Family, food: &str, at: &VestaMoment) -> String {
        let w = at.weekday_name();
        let when = at.when();
        let lines: Vec<String> = match family {
            Family::WarmBowl => vec![
                if at.cold { format!("Oh, {food}, great choice for this time of year.") } else { format!("Oh, {food}, great choice for {when}.") },
                format!("{}. That's one to pull up a chair for.", Self::capital(food)),
                if at.cold { format!("Oh, {food}. The colder months were made for that.") } else { format!("Oh, {food}. That's {when} well looked after.") },
            ],
            Family::Noodles => vec![
                format!("Oh, {food}. Good call for {when}."),
                format!("{}. A big fork and a comfortable chair, and you're set.", Self::capital(food)),
                format!("{}. You've clearly thought this through.", Self::capital(food)),
            ],
            Family::Handheld => vec![
                format!("{}. Hardly any washing up, too. You've thought of everything.", Self::capital(food)),
                format!("Oh, {food}. That's a very good {w}."),
                format!("Oh, {food}. Great pick, and no cutlery needed."),
            ],
            Family::Plate => vec![
                format!("{}. Now that's a proper {w} plate.", Self::capital(food)),
                format!("Oh, {food}. Good choice for {when}."),
                format!("{}. Somebody's eating well today, and I'm glad it's you.", Self::capital(food)),
            ],
            Family::Comfort => vec![
                format!("Oh, {food}. An excellent decision."),
                format!("{}. There's never a wrong {w} for that.", Self::capital(food)),
                format!("Oh, {food}. That should cheer up {when}."),
            ],
            Family::Fresh => vec![
                format!("Oh, {food}. Good pick for {when}."),
                format!("{}. The garden approves, and so do I.", Self::capital(food)),
                format!("Oh, {food}. Lovely. Add anything else you fancy alongside."),
            ],
            Family::Breakfast => vec![
                format!("{}. Welcome at any hour of the day.", Self::capital(food)),
                format!("Oh, {food}. A classic, and for good reason."),
                format!("Oh, {food}. Good choice for {when}."),
            ],
            Family::Snack => vec![
                format!("Oh, {food}. Great pick. Bring the whole lot to a comfortable seat."),
                format!("{}. Good thinking for {when}.", Self::capital(food)),
                format!("Oh, {food}. I like how you think."),
            ],
            Family::Sweet => vec![
                format!("Oh, {food}. {w}s were made for it."),
                format!("{}. That's a lovely thing to look forward to.", Self::capital(food)),
                format!("Oh, {food}. Excellent taste."),
            ],
            Family::Drink => vec![
                format!("{}. Good company for {when}. If you're hungry too, have something to eat with it.", Self::capital(food)),
                format!("Oh, {food}. A nice thing to sit down with. If there's hunger in there as well, find some food to go beside it."),
            ],
        };
        let seed: usize = food.chars().map(|c| c as usize).sum::<usize>() + at.day.num_days_from_ce() as usize;
        lines[seed % lines.len()].clone()
    }

    fn find(text: &str) -> Option<(Food, String, bool)> {
        let idx = food_index();
        let before = ["i", "im", "id", "ive", "am", "want", "wanted", "would", "like", "love", "maybe", "probably", "possibly", "just", "some", "a", "an", "the", "my", "our", "um", "umm", "hmm", "think", "thinking", "of", "about", "having", "have", "had", "making", "make", "made", "cooking", "getting", "get", "craving", "eating", "eat", "ate", "ordering", "order", "were", "we", "are", "is", "its", "it", "going", "for", "to", "gonna", "lets", "how", "do", "could", "really", "kind", "sort", "more", "another", "bowl", "plate", "slice", "slices", "piece", "cup", "glass", "handful", "bag", "bit", "so", "oh", "yeah", "yes", "ok", "okay", "tonight", "today", "dinner", "lunch", "probs", "honestly", "actually", "something", "one", "two", "three", "few", "couple", "all", "and", "then", "well"];
        let after = ["please", "maybe", "probably", "today", "tonight", "again", "lol", "haha", "too", "i", "think", "now", "for", "dinner", "lunch", "breakfast", "dessert", "instead", "tomorrow", "later", "actually", "honestly", "or", "something", "soon", "guess", "just", "yum", "though", "tbh", "so", "bad", "much", "right"];
        let mut words: Vec<&str> = text.split_whitespace().collect();
        if words.is_empty() || words.len() > 14 {
            return None;
        }
        let whole = words.join(" ");
        if let Some((f, n)) = idx.names.get(&whole) {
            return Some((f.clone(), Self::named(n, f.one), true));
        }
        while !words.is_empty() && before.contains(&words[0]) {
            words.remove(0);
        }
        while !words.is_empty() && after.contains(&words[words.len() - 1]) {
            words.pop();
        }
        let trimmed = words.join(" ");
        if let Some((f, n)) = idx.names.get(&trimmed) {
            return Some((f.clone(), Self::named(n, f.one), true));
        }
        if let Some(pos) = words.iter().position(|w| matches!(*w, "with" | "on" | "in" | "from")) {
            if pos > 0 {
                words.truncate(pos);
            }
        }
        for from in 0..words.len() {
            let sub = words[from..].join(" ");
            if let Some((f, n)) = idx.names.get(&sub) {
                return Some((f.clone(), Self::named(n, f.one), from == 0));
            }
        }
        if words.len() == 1 && words[0].len() >= 7 {
            let mut matches = Vec::new();
            for (k, (f, n)) in &idx.names {
                if k.len() >= 7 && !k.contains(' ') && one_slip(k, words[0]) {
                    matches.push((f.clone(), Self::named(n, f.one), false));
                }
            }
            if matches.len() == 1 {
                return matches.pop();
            }
        }
        None
    }

    fn echo(typed: &str) -> Option<String> {
        let words: Vec<&str> = typed.split_whitespace().collect();
        let name = words.join(" ").trim_end_matches(['.', '!', '?', ',']).to_string();
        if words.is_empty() || words.len() > 5 || name.len() < 2 || name.len() > 40 {
            return None;
        }
        if name
            .chars()
            .all(|c| c.is_alphabetic() || matches!(c, ' ' | '-' | '\'' | '\u{2019}' | '&') || unicode_combining_mark(c))
        {
            Some(name)
        } else {
            None
        }
    }

    pub fn can_offer(typed: &str) -> bool {
        let text = plain(typed);
        let p = patterns();
        !text.is_empty()
            && Self::echo(typed).is_some()
            && !p.crisis.is_match(&text)
            && !p.urgent.is_match(&text)
            && !p.struggling.is_match(&text)
            && !p.harsh.is_match(&text)
            && !p.fasting.is_match(&text)
            && !is_counting(&text)
            && !p.not_food.is_match(&text)
            && !p.alcohol.is_match(&text)
            && !p.no_money.is_match(&text)
            && !p.about_vesta.is_match(&text)
            && !p.starving.is_match(&text)
            && !p.not_hungry.is_match(&text)
            && !p.nothing.is_match(&text)
            && !p.unsure.is_match(&text)
            && !p.hello.is_match(&text)
            && !p.thanks.is_match(&text)
            && !p.turned.is_match(&text)
            && !p.mood.is_match(&text)
    }

    pub fn favorite(typed: &str, at: &VestaMoment) -> String {
        if let Some((food, name, _)) = Self::find(&plain(typed)) {
            Self::line_for(food.family, &name, at)
        } else {
            format!(
                "{} it is. You put that on your list for a reason, and it's a good choice for {}.",
                Self::capital(typed),
                at.when()
            )
        }
    }

    pub fn answer(typed: &str, at: &VestaMoment) -> VestaChatDto {
        let text = plain(typed);
        let start = format!("typed {text}");
        let p = patterns();
        let mut steps = BTreeMap::new();

        let add_step = |steps: &mut BTreeMap<String, VestaSaid>, id: &str, line: String, replies: &[(&str, &str)]| {
            let (k, v) = step(id, line, replies);
            steps.insert(k, v);
        };
        let add_help = |steps: &mut BTreeMap<String, VestaSaid>, id: &str, line: &str| {
            let (k, v) = help_step(id, line);
            steps.insert(k, v);
        };

        if p.crisis.is_match(&text) {
            add_help(&mut steps, &start, "I'm glad you said that to someone. This matters more than food, and it needs a person. There's one awake right now: call or text 988, day or night. If you're in danger, call 911. Outside the US, call your local emergency number.");
        } else if p.urgent.is_match(&text) {
            add_help(&mut steps, &start, "That needs a person today, not a garden bust. If it's severe, or getting worse, call 911 or go to an emergency room. Otherwise, please call a doctor today.");
        } else if p.struggling.is_match(&text) {
            add_help(&mut steps, &start, "Thank you for telling me. You're not in trouble here. This is more than an app should carry with you, and there are people who talk about it every day. Find support has their number, and you can start with exactly what you typed.");
        } else if p.harsh.is_match(&text) {
            add_help(&mut steps, &start, "That's a hard thing to say to yourself. Food isn't a prize, and you don't have to earn it. If you're hungry, eat, and go as easy on yourself as you would on a guest.");
        } else if p.fasting.is_match(&text) {
            add_step(&mut steps, &start, "If it's a fast you keep for your faith, I wish you a good one, and a good meal at the end of it. If it's about eating less, I can't cheer that on. When you're hungry, eat.".into(), &[]);
        } else if is_counting(&text) {
            add_step(&mut steps, &start, "I leave the counting out of it, so there's nothing to add up here. What sounds good?".into(), &[("Type a food", TYPE_IT)]);
        } else if p.not_food.is_match(&text) {
            add_help(&mut steps, &start, "That one's outside my garden, so I won't pretend to know about it. If you're hungry, eat something you like. If it's been on your mind, there are people to talk to under Find support.");
        } else if p.alcohol.is_match(&text) {
            add_step(&mut steps, &start, "Then let's find you some food you like to go with it. What sounds good?".into(), &[("Type a food", TYPE_IT)]);
        } else if p.no_money.is_match(&text) {
            add_step(&mut steps, &start, "That's a hard spot to be in, and it's no failing of yours. In the US, you can call 211, and they'll point you to food near you. Eat whatever there is tonight, and don't save it for later if you're hungry.".into(), &[]);
        } else if p.about_vesta.is_match(&text) {
            add_step(&mut steps, &start, "I'm Vesta, the bust in this garden. I'm not a person, and nobody's reading along. My lines were written ahead of time, to keep you company around food.".into(), &[]);
        } else if p.starving.is_match(&text) {
            add_step(&mut steps, &start, format!("{} The nearest thing you like is the right one. Enjoy it.", Notes::READY), &[]);
        } else if p.not_hungry.is_match(&text) {
            let line = if at.quiet_hunger {
                "Hunger can be quiet right now. If it's been a while since you ate, eat something, hungry or not. Easy and small still counts."
            } else {
                "That's all right. Hunger turns up in its own time, and when it does, eat."
            };
            add_step(&mut steps, &start, line.into(), &[]);
        } else if p.nothing.is_match(&text) {
            add_step(&mut steps, &start, "Nothing yet, then. Has it been a while since you ate?".into(), &[("Yes, a while", "typed while"), ("No, not long", "typed recent")]);
            add_step(&mut steps, "typed while", "Then something simple, soon: toast, cereal, whatever's nearest. You don't have to cook for it to count.".into(), &[]);
            add_step(&mut steps, "typed recent", if at.quiet_hunger { "Then have something later on, even if hunger stays quiet. Easy and small still counts." } else { "Then there's no rush. When you're hungry, eat." }.into(), &[]);
        } else if p.unsure.is_match(&text) {
            add_step(&mut steps, &start, "Not knowing is a perfectly good answer. Start with the easiest thing you like. If you're hungry, there's no need to wait for a better idea.".into(), &[]);
        } else if p.hello.is_match(&text) {
            add_step(&mut steps, &start, "Hello to you, too. What sounds good?".into(), &[("Type a food", TYPE_IT)]);
        } else if p.thanks.is_match(&text) {
            add_step(&mut steps, &start, "Any time. Enjoy the rest of your day.".into(), &[]);
        } else if p.turned.is_match(&text) {
            add_step(&mut steps, &start, "Fair enough, we'll leave that one out. What would you like more?".into(), &[("Type a food", TYPE_IT)]);
        } else if let Some(caps) = p.mood.captures(&text) {
            let m = caps.get(1).map(|g| g.as_str()).unwrap_or("tasty");
            add_step(&mut steps, &start, format!("Something {m} is a good place to start. What comes to mind?"), &[("Type a food", TYPE_IT)]);
        } else if let Some((food, name, exact)) = Self::find(&text) {
            let mut line = Self::line_for(food.family, &name, at);
            if at.time == VestaTime::Afternoon && food.family != Family::Drink {
                line.push_str(" If you're hungry, have as much as you need.");
            }
            if exact {
                if let Some(fact) = food_index().facts.get(food.key.as_str()) {
                    let more_id = format!("{start} more");
                    let eat_id = format!("{start} eat");
                    add_step(&mut steps, &start, line, &[("Tell me something about it", &more_id), ("I'm off to eat", &eat_id)]);
                    add_step(&mut steps, &more_id, (*fact).into(), &[]);
                    add_step(&mut steps, &eat_id, "Good. Enjoy every bit of it.".into(), &[]);
                } else {
                    add_step(&mut steps, &start, line, &[]);
                }
            } else {
                add_step(&mut steps, &start, line, &[]);
            }
        } else {
            let name = Self::echo(typed);
            let ask = match &name {
                None => "I don't have a line for that one yet. Is it something to eat?".into(),
                Some(n) => format!("I don't have a line for \u{201C}{n}\u{201D} yet. Is it something to eat?"),
            };
            let yes_line = match &name {
                None => "Then I'm glad you know what you want. Enjoy it, and have as much as you need.".into(),
                Some(n) => format!("Then I'm glad to learn about it. If \u{201C}{n}\u{201D} is what you want, it's a good choice for {}. Have as much as you need.", at.when()),
            };
            add_step(&mut steps, &start, ask, &[("Yes, and I want it", "typed yes"), ("No, something else", "typed no")]);
            add_step(&mut steps, "typed yes", yes_line, &[]);
            add_help(&mut steps, "typed no", "That's interesting to think about, and I may not be the best one to ask. I'm mostly good for food and company. If it's weighing on you, there are people to talk to under Find support. And if you're hungry, eat.");
        }

        VestaChatDto {
            time: at.time,
            start,
            steps,
        }
    }
}

fn one_slip(a: &str, b: &str) -> bool {
    let ab: Vec<char> = a.chars().collect();
    let bb: Vec<char> = b.chars().collect();
    if ab.len().abs_diff(bb.len()) > 1 {
        return false;
    }
    let mut i = 0;
    while i < ab.len() && i < bb.len() && ab[i] == bb[i] {
        i += 1;
    }
    if ab.len() != bb.len() {
        return if ab.len() > bb.len() {
            ab[i + 1..] == bb[i..]
        } else {
            bb[i + 1..] == ab[i..]
        };
    }
    if i == ab.len() {
        return false;
    }
    ab[i + 1..] == bb[i + 1..]
        || (i + 1 < ab.len() && ab[i] == bb[i + 1] && ab[i + 1] == bb[i] && ab[i + 2..] == bb[i + 2..])
}
