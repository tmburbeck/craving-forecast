namespace CravingForecast.Core.Presentation;

/// <summary>
/// The words of the GLP-1 mode. Ideas follow the 2025 joint advisory on nutrition with GLP-1 medicines, without its amounts:
/// https://pmc.ncbi.nlm.nih.gov/articles/PMC12304835/. Nothing here gives a dose or praises eating less.
/// </summary>
public static class GlpText
{
    public const string Question = "How does eating feel today?";
    public const string Change = "Has anything changed with your medicine?";
    public const string QuietHint = "Hunger can be quiet with your medicine. If it's been a while since you ate, eat something, hungry or not.";
    public const string ReturningHint = "Hunger may still be finding its way back. If it's been a while since you ate, eat something, hungry or not.";
    public const string WorthACall = "This has come up more than once lately. It's a good time to call your prescriber, even if it feels small.";

    public const string OfferTitle = "Taking a GLP-1 medicine?";
    public const string OfferBody = "Wegovy, Zepbound and others like them can turn hunger down. Salus can adjust to that.";

    // Before the mode is on
    public const string StartTitle = "When hunger goes quiet";
    public const string StartLead = "GLP-1 medicines, such as Wegovy, Ozempic, Zepbound and Mounjaro, can turn hunger down. Then hunger alone can't tell you when to eat, so Salus can help in other ways.";
    public static readonly IReadOnlyList<string> WhatChanges =
    [
        "Meal reminders at times you pick",
        "One tap for how eating feels",
        "Ideas for starting, changing dose, pausing, stopping or starting again",
        "A forecast that keeps up as your appetite changes"
    ];
    public const string Keeps = "If you turn this on, Salus keeps where you are with your medicine, how eating feels, and your reminder times. It doesn't ask which medicine or dose you take. None of it is sold or used for ads, and turning the mode off erases it.";

    // While it's on
    public const string Meals = "Pick any times that suit you. The reminder doesn't mention your medicine.";
    public const string TurnOff = "Turn this off and erase what it kept? Your check-ins and ratings stay, and your forecast goes back to using all of them.";

    /// <summary>What Insights says beside the way in. Null: the mode is off.</summary>
    public static string Setting(GlpStage? stage) => stage is { } s
        ? $"On. You're here: {Label(s).ToLowerInvariant()}."
        : "If you take one, such as Wegovy or Zepbound, Salus can adjust to a quieter appetite.";

    /// <summary>One idea a day, worded to follow "One idea for today:".</summary>
    public static string TodaysIdea(GlpStage stage, DateTime day)
    {
        var ideas = Ideas(stage);
        var idea = ideas[day.DayOfYear % ideas.Count];
        return char.ToLowerInvariant(idea[0]) + idea[1..];
    }

    public static string Heading(GlpStage stage) => stage == GlpStage.Stopped ? "After your medicine" : "With your medicine";

    public static string Label(GlpStage stage) => stage switch
    {
        GlpStage.Starting => "Just starting",
        GlpStage.DoseChange => "Changing dose",
        GlpStage.Steady => "Settled on it",
        GlpStage.Pausing => "Pausing or planning to stop",
        GlpStage.Stopped => "Stopped",
        _ => "Starting again"
    };

    public static string Lead(GlpStage stage) => stage switch
    {
        GlpStage.Starting => "Hunger can go quiet, and that takes some getting used to. Not feeling hungry isn't a reason to skip a meal.",
        GlpStage.DoseChange => "Things can feel new again for a while. Not feeling hungry isn't a reason to skip a meal.",
        GlpStage.Steady => "Hunger may stay quiet, so regular meals can do some of its job.",
        GlpStage.Pausing => "Hunger and cravings may come back. That's expected. It's your appetite returning, not something you did.",
        GlpStage.Stopped => "Hunger and cravings often come back. That's expected, and you haven't done anything wrong. If you're hungry, eat.",
        _ => "This is a new start for your appetite too. If you haven't yet, talk with your prescriber before you begin again."
    };

    public static IReadOnlyList<string> Ideas(GlpStage stage) => stage switch
    {
        GlpStage.Steady =>
        [
            "Regular meals, even when hunger is quiet",
            "Protein first: eggs, beans, fish, yogurt, tofu",
            "Beans, fruit, vegetables or whole grains, added gradually, with plenty to drink",
            "Something that works your muscles, such as bands, stairs or chair exercises, if that suits you"
        ],
        GlpStage.Pausing =>
        [
            "Regular meals, so hunger doesn't arrive all at once",
            "Ride the wave when a craving comes and you're not hungry",
            "A talk with your prescriber about how to pause or stop"
        ],
        GlpStage.Stopped =>
        [
            "Regular meals while hunger finds its way back",
            "Food you enjoy, within easy reach",
            "Ride the wave when a craving comes and you're not hungry",
            "A catch-up with your prescriber"
        ],
        _ =>
        [
            "Small meals, closer together",
            "Sips through the day, not just at meals",
            "Plainer, less greasy food while your stomach settles",
            "A meal reminder at times that suit you"
        ]
    };

    /// <summary>What the forecast does with older check-ins after a change. See <see cref="GlpMode.Weigh"/>.</summary>
    public static string Forecast(GlpStage stage) => stage is GlpStage.Starting or GlpStage.Restarting
        ? "Your forecast is learning you afresh, because your appetite may be different now. It isn't using your check-ins or ratings from before."
        : "Your forecast is leaning on your newest check-ins, because your appetite may be changing.";

    public static string Answer(Comfort answer) => answer switch
    {
        Comfort.Fine => "Fine",
        Comfort.Nauseous => "Nauseous",
        Comfort.TooFull => "Too full",
        Comfort.HardToEat => "Can't eat or drink much",
        _ => "Skip"
    };

    /// <summary>Null when the question was skipped.</summary>
    public static string? Reply(Comfort answer) => answer switch
    {
        Comfort.Fine => "Noticed. Thanks.",
        Comfort.Nauseous => "That's unpleasant. Small, plain meals and slow sips can sit more easily. Some people like ginger or peppermint tea.",
        Comfort.TooFull => "Smaller meals, closer together, can feel more comfortable. You can always come back to food later.",
        Comfort.HardToEat => "Take small sips often, and a few bites when you can. If you can't keep fluids down, call your prescriber or doctor today.",
        _ => null
    };
}

/// <summary>
/// "When to call someone". It follows the official guides for Zepbound (revised November 2026) and Wegovy. Check it against the current
/// ones before changing it: pi.lilly.com/us/zepbound-us-mg.pdf and wegovy.com/obesity/wegovy-side-effects.html.
/// </summary>
public static class GlpCareText
{
    public const string Title = "When to call someone";

    public static readonly IReadOnlyList<(string Heading, IReadOnlyList<string> Signs, string Then)> Parts =
    [
        ("Stop taking it and get medical help right away for",
            [
                "Swelling of your face, lips, tongue or throat",
                "Trouble breathing or swallowing",
                "Fainting or feeling dizzy, or a very rapid heartbeat",
                "A severe rash or itching"
            ],
            "These can be a serious allergic reaction. Call 911 if breathing is hard, your throat is swelling or someone faints."),
        ("Call your prescriber or doctor right away for",
            [
                "Severe stomach pain that won't go away, with or without vomiting. It may spread to your back. The medicine guides say to stop taking the medicine and call.",
                "Nausea, vomiting or diarrhea that won't go away, or not being able to keep fluids down",
                "Pain in your upper stomach, fever, yellow skin or eyes, or clay-colored stools",
                "Sudden loss of vision, blurry vision, or a dark area in what you see"
            ],
            "Can't reach them? Go to urgent care or an emergency room.")
    ];

    public const string DiabetesTitle = "If you have diabetes";
    public const string Diabetes = "Feeling shaky, sweaty, dizzy or confused, or a fast heartbeat, can be low blood sugar. Follow your diabetes plan right away. If someone passes out, call 911.";
    public const string NotEverything = "This isn't the full list, and Salus isn't medical care. Your medicine's own guide comes first.";

    /// <summary>Where it comes from: a link's words, its address, and what it's the source for.</summary>
    public static readonly IReadOnlyList<(string Name, string Url, string For)> Sources =
    [
        ("Zepbound medication guide", "https://pi.lilly.com/us/zepbound-us-mg.pdf", "for when to call"),
        ("Wegovy safety information", "https://www.wegovy.com/obesity/wegovy-side-effects.html", "for when to call"),
        ("Advice from four nutrition and obesity groups, 2025", "https://pmc.ncbi.nlm.nih.gov/articles/PMC12304835/", "for the eating and movement ideas"),
        ("Harvard Health, 2026", "https://www.health.harvard.edu/staying-healthy/weaning-off-a-glp-1-tips-for-the-transition", "for hunger returning after stopping")
    ];
}
