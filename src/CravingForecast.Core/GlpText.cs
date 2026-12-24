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
