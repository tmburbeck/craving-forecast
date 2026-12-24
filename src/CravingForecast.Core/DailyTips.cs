namespace CravingForecast.Core.Presentation;

/// <summary>How sure a tip can sound. Shown in words beside its source.</summary>
public enum Evidence { Trials, SmallTrial, CompanyFundedTrial, Linked, Lab, Reference }

/// <summary>One thing worth knowing about a food or a way to move. <paramref name="Try"/> is an idea, never a task.</summary>
public sealed record Tip(string Text, string Try, Evidence Evidence, string Source, string Url)
{
    public string EvidenceText => Evidence switch
    {
        Evidence.Trials => "From a review of trials",
        Evidence.SmallTrial => "From small trials",
        Evidence.CompanyFundedTrial => "From a trial paid for by growers or sellers",
        Evidence.Linked => "A link seen in studies, not proof of cause",
        Evidence.Lab => "From lab measurements",
        _ => "From a health agency"
    };
}

/// <summary>
/// The tip on Today, one a day in a fixed order. Every tip was written from its source, by hand, and none is made up on the fly.
/// To add one: read the source, say "linked" unless trials tested it, add a food or a movement rather than ranking or limiting any,
/// give no amounts, and never tie moving to eating. When a source is read again, update <see cref="Checked"/>.
/// </summary>
public static class DailyTips
{
    public const string Checked = "December 2026";

    private const string Ods = "NIH Office of Dietary Supplements", Nccih = "NIH National Center for Complementary and Integrative Health", Cdc = "CDC";

    public static readonly IReadOnlyList<Tip> All =
    [
        new("Beans, lentils and chickpeas can make a meal feel more filling.",
            "Canned ones are ready to stir into soup, rice or a salad.",
            Evidence.Trials, "Obesity, 2014", "https://pubmed.ncbi.nlm.nih.gov/24820437/"),
        new("Frozen fruit and vegetables hold on to their vitamins about as well as fresh ones kept in the fridge.",
            "A bag in the freezer is ready whenever you are.",
            Evidence.Lab, "Journal of Food Composition and Analysis, 2017", "https://researchwith.montclair.edu/en/publications/selected-nutrient-analyses-of-fresh-fresh-stored-and-frozen-fruit/"),
        new("Getting up for a few minutes of walking now and then lifted people's mood and energy on a day of sitting.",
            "A lap of the room or the hallway counts.",
            Evidence.SmallTrial, "International Journal of Behavioral Nutrition and Physical Activity, 2016", "https://pmc.ncbi.nlm.nih.gov/articles/PMC5094084/"),
        new("Yogurt, kefir, kimchi and other fermented foods can add variety to the friendly bacteria in your gut.",
            "Add a spoonful of whichever one you enjoy.",
            Evidence.SmallTrial, "Cell, 2021", "https://pubmed.ncbi.nlm.nih.gov/34256014/"),
        new("Egg with a raw salad helps your body take in the colorful nutrients in the vegetables.",
            "Boiled or scrambled, on top or on the side.",
            Evidence.SmallTrial, "American Journal of Clinical Nutrition, 2015", "https://pubmed.ncbi.nlm.nih.gov/26016861/"),
        new("Time in nature is linked with feeling well, whether it's one long visit or a few short ones.",
            "A park bench or a tree-lined street is a fine place to start.",
            Evidence.Linked, "Scientific Reports, 2019", "https://pmc.ncbi.nlm.nih.gov/articles/PMC6565732"),
        new("Vitamin C helps your body take in the iron in beans, lentils and tofu.",
            "Lime, salsa, peppers or tomatoes all bring some.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/iron-healthProfessional/"),
        new("Eating with other people is linked with feeling happier and closer to them.",
            "A shared snack or a call over lunch counts too.",
            Evidence.Linked, "Adaptive Human Behavior and Physiology, 2017", "https://link.springer.com/article/10.1007/s40750-017-0061-4"),
        new("Dancing can do as much for how you feel as other kinds of exercise.",
            "One song in the kitchen is plenty.",
            Evidence.Trials, "Sports Medicine, 2024", "https://pmc.ncbi.nlm.nih.gov/articles/PMC11127814/"),
        new("Kiwifruit can help keep you regular.",
            "Scoop one out with a spoon, or slice it over cereal.",
            Evidence.CompanyFundedTrial, "American Journal of Gastroenterology, 2023", "https://pmc.ncbi.nlm.nih.gov/articles/PMC10226473"),
        new("Your body takes in more lycopene, the red in tomatoes, from tomato paste than from fresh tomatoes.",
            "Tomato paste or canned sauce works well in beans, stews and pasta.",
            Evidence.SmallTrial, "American Journal of Clinical Nutrition, 1997", "https://pubmed.ncbi.nlm.nih.gov/9209178/"),
        new("Gardening is linked with more satisfaction in life and less worry.",
            "One pot of herbs on a windowsill is a garden.",
            Evidence.Linked, "Preventive Medicine Reports, 2017", "https://pmc.ncbi.nlm.nih.gov/articles/PMC5153451"),
        new("Canned sardines and salmon bring calcium when you eat the soft bones too.",
            "Mash them onto toast, crackers or warm rice.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/calcium-Consumer/"),
        new("Walnuts, chia seeds and flaxseed bring a plant kind of omega-three. These fats are part of every cell in your body.",
            "Sprinkle some over oatmeal, yogurt or a salad.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/Omega3FattyAcids-Consumer/"),
        new("Yoga helped with stress in most of the studies that looked.",
            "One slow stretch and a few breaths is a way in.",
            Evidence.Reference, Nccih, "https://www.nccih.nih.gov/health/yoga-effectiveness-and-safety"),
        new("People who start eating more fruit and vegetables tend to report feeling a little happier.",
            "Add one you like to something you're already having.",
            Evidence.Linked, "Social Science & Medicine, 2019", "https://pubmed.ncbi.nlm.nih.gov/30626498/"),
        new("Potatoes, bananas, lentils and dried apricots all bring potassium, which your muscles and nerves use all day.",
            "A baked potato with your favorite topping is an easy one.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/Potassium-Consumer/"),
        new("Being active can help you sleep well that same night.",
            "Pick anything that feels good: a stroll, a swim, some housework to music.",
            Evidence.Reference, Cdc, "https://cdc.gov/physical-activity-basics/health-benefits/adults.html"),
        new("Kale, broccoli and bok choy bring calcium, as milk, yogurt and cheese do.",
            "Toss a handful into noodles, soup or a stir-fry.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/calcium-Consumer/"),
        new("Peanuts, walnuts and other nuts are linked with a healthy heart.",
            "Peanuts count, and they're often the cheapest.",
            Evidence.Linked, "Journal of the American College of Cardiology, 2017", "https://www.acc.org/about-acc/press-releases/2017/11/13/14/08/eating-regular-variety-of-nuts-associated-with-lower-risk-of-heart-disease"),
        new("Stretching regularly makes you more flexible.",
            "Reach up, then roll your shoulders. That's a start.",
            Evidence.Trials, "Sports Medicine, 2023", "https://link.springer.com/article/10.1007/s40279-022-01806-9"),
        new("Dark leafy greens, oranges, beans and enriched corn masa bring folate, which your body uses to make new cells.",
            "Bean tacos on corn tortillas can bring it twice.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/Folate-Consumer/"),
        new("Even a mild lack of fluids left people more tired and less able to concentrate.",
            "Water, tea, milk and soup all count.",
            Evidence.SmallTrial, "University of Connecticut, 2012", "https://today.uconn.edu/2012/02/even-mild-dehydration-can-alter-mood/"),
        new("Moving while seated can build strength in your arms and legs, as studies of people over fifty found.",
            "Try a few arm curls or leg lifts in your chair.",
            Evidence.Trials, "International Journal of Environmental Research and Public Health, 2021", "https://pmc.ncbi.nlm.nih.gov/articles/PMC7920319"),
        new("Mangoes, sweet potatoes, carrots and spinach help your body make vitamin A, which your eyes use to see.",
            "Frozen mango is good straight from the bag.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/VitaminA-consumer"),
        new("Whole grain bread and cereal are linked with a healthy heart.",
            "Whole grain toast or a bowl of oatmeal is an easy way to have some.",
            Evidence.Linked, "The BMJ, 2016", "https://pmc.ncbi.nlm.nih.gov/articles/PMC4908315"),
        new("Tai chi, a set of slow and gentle movements, may help with balance as you get older.",
            "Look for a beginner video and follow along for as long as you like.",
            Evidence.Reference, Nccih, "https://nccih.nih.gov/health/taichi"),
        new("Prunes can help keep you regular.",
            "Have them as they are, or warm them through with oatmeal.",
            Evidence.CompanyFundedTrial, "Proceedings of the Nutrition Society, 2015", "https://cambridge.org/core/services/aop-cambridge-core/content/view/B6A3D44C84EE8C34A4604DCB04717A0B/S0029665115000178a.pdf/effect_of_prunes_on_stool_output_whole_gut_transit_time_and_gastrointestinal_symptoms_a_randomised_controlled_trial.pdf"),
        new("Some mushrooms are grown under a special light that raises their vitamin D, which helps your body use calcium.",
            "The label usually says so. Any mushroom is good on toast.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/VitaminD-Consumer/"),
        new("Rolling, swimming, cycling and stretchy bands all count as moving your body.",
            "Choose the one you'd do just for fun.",
            Evidence.Reference, Cdc, "https://www.cdc.gov/physicalactivity/basics/chronic-health-conditions-and-disabilities.html"),
        new("Salmon, sardines, herring and mackerel bring omega-three fats, which are found throughout your brain and eyes.",
            "Canned fish counts, and it keeps for ages.",
            Evidence.Reference, Ods, "https://ods.od.nih.gov/factsheets/Omega3FattyAcids-Consumer/")
    ];

    public static Tip For(DateOnly day) => All[day.DayNumber % All.Count];
}
