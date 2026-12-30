//! Curated daily tips (single source of truth for Salus, ported verbatim from `DailyTips.cs`).

use chrono::{Datelike, NaiveDate};
use serde::{Deserialize, Serialize};

/// How sure a tip can sound. Shown in words beside its source.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum Evidence {
    Trials,
    SmallTrial,
    CompanyFundedTrial,
    Linked,
    Lab,
    Reference,
}

/// One thing worth knowing about a food or a way to move. `try_idea` is an idea, never a task.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Tip {
    pub text: &'static str,
    pub try_idea: &'static str,
    pub evidence: Evidence,
    pub source: &'static str,
    pub url: &'static str,
}

/// Public HTTP DTO for a single daily tip (`GET /api/daily-tip`).
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DailyTipDto {
    pub text: String,
    pub try_idea: String,
    pub evidence_text: String,
    pub source: String,
    pub url: String,
    pub checked: String,
}

impl Tip {
    pub fn evidence_text(self) -> &'static str {
        match self.evidence {
            Evidence::Trials => "From a review of trials",
            Evidence::SmallTrial => "From small trials",
            Evidence::CompanyFundedTrial => "From a trial paid for by growers or sellers",
            Evidence::Linked => "A link seen in studies, not proof of cause",
            Evidence::Lab => "From lab measurements",
            Evidence::Reference => "From a health agency",
        }
    }

    pub fn to_dto(self) -> DailyTipDto {
        DailyTipDto {
            text: self.text.to_string(),
            try_idea: self.try_idea.to_string(),
            evidence_text: self.evidence_text().to_string(),
            source: self.source.to_string(),
            url: self.url.to_string(),
            checked: DailyTips::CHECKED.to_string(),
        }
    }
}

const ODS: &str = "NIH Office of Dietary Supplements";
const NCCIH: &str = "NIH National Center for Complementary and Integrative Health";
const CDC: &str = "CDC";

/// The tip on Today, one a day in a fixed order. Every tip was written from its source, by hand,
/// and none is made up on the fly.
/// To add one: read the source, say "linked" unless trials tested it, add a food or a movement
/// rather than ranking or limiting any, give no amounts, and never tie moving to eating.
/// When a source is read again, update `CHECKED`.
pub struct DailyTips;

impl DailyTips {
    pub const CHECKED: &'static str = "December 2026";

    pub const ALL: &'static [Tip] = &[
        Tip {
            text: "Beans, lentils and chickpeas can make a meal feel more filling.",
            try_idea: "Canned ones are ready to stir into soup, rice or a salad.",
            evidence: Evidence::Trials,
            source: "Obesity, 2014",
            url: "https://pubmed.ncbi.nlm.nih.gov/24820437/",
        },
        Tip {
            text: "Frozen fruit and vegetables hold on to their vitamins about as well as fresh ones kept in the fridge.",
            try_idea: "A bag in the freezer is ready whenever you are.",
            evidence: Evidence::Lab,
            source: "Journal of Food Composition and Analysis, 2017",
            url: "https://researchwith.montclair.edu/en/publications/selected-nutrient-analyses-of-fresh-fresh-stored-and-frozen-fruit/",
        },
        Tip {
            text: "Getting up for a few minutes of walking now and then lifted people's mood and energy on a day of sitting.",
            try_idea: "A lap of the room or the hallway counts.",
            evidence: Evidence::SmallTrial,
            source: "International Journal of Behavioral Nutrition and Physical Activity, 2016",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC5094084/",
        },
        Tip {
            text: "Yogurt, kefir, kimchi and other fermented foods can add variety to the friendly bacteria in your gut.",
            try_idea: "Have whichever one you enjoy alongside a meal.",
            evidence: Evidence::SmallTrial,
            source: "Cell, 2021",
            url: "https://pubmed.ncbi.nlm.nih.gov/34256014/",
        },
        Tip {
            text: "Egg with a raw salad helps your body take in the colorful nutrients in the vegetables.",
            try_idea: "Boiled or scrambled, on top or on the side.",
            evidence: Evidence::SmallTrial,
            source: "American Journal of Clinical Nutrition, 2015",
            url: "https://pubmed.ncbi.nlm.nih.gov/26016861/",
        },
        Tip {
            text: "Time in nature is linked with feeling well, whether it's one long visit or a few short ones.",
            try_idea: "A park bench or a tree-lined street is a fine place to start.",
            evidence: Evidence::Linked,
            source: "Scientific Reports, 2019",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC6565732",
        },
        Tip {
            text: "Vitamin C helps your body take in the iron in beans, lentils and tofu.",
            try_idea: "Lime, salsa, peppers or tomatoes all bring some.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/iron-healthProfessional/",
        },
        Tip {
            text: "Eating with other people is linked with feeling happier and closer to them.",
            try_idea: "A shared snack or a call over lunch counts too.",
            evidence: Evidence::Linked,
            source: "Adaptive Human Behavior and Physiology, 2017",
            url: "https://link.springer.com/article/10.1007/s40750-017-0061-4",
        },
        Tip {
            text: "Dancing can do as much for how you feel as other kinds of exercise.",
            try_idea: "One song in the kitchen is plenty.",
            evidence: Evidence::Trials,
            source: "Sports Medicine, 2024",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC11127814/",
        },
        Tip {
            text: "Kiwifruit can help keep you regular.",
            try_idea: "Scoop one out with a spoon, or slice it over cereal.",
            evidence: Evidence::CompanyFundedTrial,
            source: "American Journal of Gastroenterology, 2023",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC10226473",
        },
        Tip {
            text: "Your body takes in more lycopene, the red in tomatoes, from tomato paste than from fresh tomatoes.",
            try_idea: "Tomato paste or canned sauce works well in beans, stews and pasta.",
            evidence: Evidence::SmallTrial,
            source: "American Journal of Clinical Nutrition, 1997",
            url: "https://pubmed.ncbi.nlm.nih.gov/9209178/",
        },
        Tip {
            text: "Gardening is linked with more satisfaction in life and less worry.",
            try_idea: "One pot of herbs on a windowsill is a garden.",
            evidence: Evidence::Linked,
            source: "Preventive Medicine Reports, 2017",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC5153451",
        },
        Tip {
            text: "Canned sardines and salmon bring calcium when you eat the soft bones too.",
            try_idea: "Mash them onto toast, crackers or warm rice.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/calcium-Consumer/",
        },
        Tip {
            text: "Walnuts, chia seeds and flaxseed bring a plant kind of omega-three. These fats are part of every cell in your body.",
            try_idea: "Sprinkle some over oatmeal, yogurt or a salad.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/Omega3FattyAcids-Consumer/",
        },
        Tip {
            text: "Yoga helped with stress in most of the studies that looked.",
            try_idea: "One slow stretch and a few breaths is a way in.",
            evidence: Evidence::Reference,
            source: NCCIH,
            url: "https://www.nccih.nih.gov/health/yoga-effectiveness-and-safety",
        },
        Tip {
            text: "People who start eating more fruit and vegetables tend to report feeling a little happier.",
            try_idea: "Add one you like to something you're already having.",
            evidence: Evidence::Linked,
            source: "Social Science & Medicine, 2019",
            url: "https://pubmed.ncbi.nlm.nih.gov/30626498/",
        },
        Tip {
            text: "Potatoes, bananas, lentils and dried apricots all bring potassium, which your muscles and nerves use all day.",
            try_idea: "A baked potato with your favorite topping is an easy one.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/Potassium-Consumer/",
        },
        Tip {
            text: "Being active can help you sleep well that same night.",
            try_idea: "Pick anything that feels good: a stroll, a swim, some housework to music.",
            evidence: Evidence::Reference,
            source: CDC,
            url: "https://cdc.gov/physical-activity-basics/health-benefits/adults.html",
        },
        Tip {
            text: "Kale, broccoli and bok choy bring calcium, as milk, yogurt and cheese do.",
            try_idea: "Toss some into noodles, soup or a stir-fry.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/calcium-Consumer/",
        },
        Tip {
            text: "Peanuts, walnuts and other nuts are linked with a healthy heart.",
            try_idea: "Peanuts count, and they're often the cheapest.",
            evidence: Evidence::Linked,
            source: "Journal of the American College of Cardiology, 2017",
            url: "https://www.acc.org/about-acc/press-releases/2017/11/13/14/08/eating-regular-variety-of-nuts-associated-with-lower-risk-of-heart-disease",
        },
        Tip {
            text: "Stretching regularly makes you more flexible.",
            try_idea: "Reach up, then roll your shoulders. That's a start.",
            evidence: Evidence::Trials,
            source: "Sports Medicine, 2023",
            url: "https://link.springer.com/article/10.1007/s40279-022-01806-9",
        },
        Tip {
            text: "Dark leafy greens, oranges, beans and enriched corn masa bring folate, which your body uses to make new cells.",
            try_idea: "Bean tacos on corn tortillas can bring it twice.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/Folate-Consumer/",
        },
        Tip {
            text: "Even a mild lack of fluids left people more tired and less able to concentrate.",
            try_idea: "Water, tea, milk and soup all count.",
            evidence: Evidence::SmallTrial,
            source: "University of Connecticut, 2012",
            url: "https://today.uconn.edu/2012/02/even-mild-dehydration-can-alter-mood/",
        },
        Tip {
            text: "Moving while seated can build strength in your arms and legs, as studies of people over fifty found.",
            try_idea: "Try a few arm curls or leg lifts in your chair.",
            evidence: Evidence::Trials,
            source: "International Journal of Environmental Research and Public Health, 2021",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC7920319",
        },
        Tip {
            text: "Mangoes, sweet potatoes, carrots and spinach help your body make vitamin A, which your eyes use to see.",
            try_idea: "Frozen mango is good straight from the bag.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/VitaminA-consumer",
        },
        Tip {
            text: "Whole grain bread and cereal are linked with a healthy heart.",
            try_idea: "Whole grain toast or a bowl of oatmeal is an easy way to have some.",
            evidence: Evidence::Linked,
            source: "The BMJ, 2016",
            url: "https://pmc.ncbi.nlm.nih.gov/articles/PMC4908315",
        },
        Tip {
            text: "Tai chi, a set of slow and gentle movements, may help with balance as you get older.",
            try_idea: "Look for a beginner video and follow along for as long as you like.",
            evidence: Evidence::Reference,
            source: NCCIH,
            url: "https://nccih.nih.gov/health/taichi",
        },
        Tip {
            text: "Prunes can help keep you regular.",
            try_idea: "Have them as they are, or warm them through with oatmeal.",
            evidence: Evidence::CompanyFundedTrial,
            source: "Proceedings of the Nutrition Society, 2015",
            url: "https://cambridge.org/core/services/aop-cambridge-core/content/view/B6A3D44C84EE8C34A4604DCB04717A0B/S0029665115000178a.pdf/effect_of_prunes_on_stool_output_whole_gut_transit_time_and_gastrointestinal_symptoms_a_randomised_controlled_trial.pdf",
        },
        Tip {
            text: "Some mushrooms are grown under a special light that raises their vitamin D, which helps your body use calcium.",
            try_idea: "The label usually says so. Any mushroom is good on toast.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/VitaminD-Consumer/",
        },
        Tip {
            text: "Rolling, swimming, cycling and stretchy bands all count as moving your body.",
            try_idea: "Choose the one you'd do just for fun.",
            evidence: Evidence::Reference,
            source: CDC,
            url: "https://www.cdc.gov/physicalactivity/basics/chronic-health-conditions-and-disabilities.html",
        },
        Tip {
            text: "Salmon, sardines, herring and mackerel bring omega-three fats, which are found throughout your brain and eyes.",
            try_idea: "Canned fish counts, and it keeps for ages.",
            evidence: Evidence::Reference,
            source: ODS,
            url: "https://ods.od.nih.gov/factsheets/Omega3FattyAcids-Consumer/",
        },
    ];

    pub fn for_day(day: NaiveDate) -> &'static Tip {
        // Matches C# `DateOnly.DayNumber % All.Count` (where 0001-01-01 has DayNumber 0).
        let day_number = day.num_days_from_ce() - 1;
        let idx = day_number.rem_euclid(Self::ALL.len() as i32) as usize;
        &Self::ALL[idx]
    }

    pub fn dto_for(day: NaiveDate) -> DailyTipDto {
        Self::for_day(day).to_dto()
    }
}
