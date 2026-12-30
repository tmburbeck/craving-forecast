//! Placeholder module for curated daily tips (re-exported for parity with C# Core).

use chrono::{Datelike, NaiveDate};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Evidence {
    Trials,
    SmallTrial,
    CompanyFundedTrial,
    Linked,
    Lab,
    Reference,
}

#[derive(Debug, Clone, Copy)]
pub struct Tip {
    pub text: &'static str,
    pub try_idea: &'static str,
    pub evidence: Evidence,
    pub source: &'static str,
    pub url: &'static str,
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
}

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
    ];

    pub fn for_day(day: NaiveDate) -> &'static Tip {
        let idx = (day.num_days_from_ce() as usize) % Self::ALL.len();
        &Self::ALL[idx]
    }
}
