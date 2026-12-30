//! Shared labels for Vesta chats.

use crate::contracts::VestaTime;

pub struct VestaText;

impl VestaText {
    pub const NAME: &'static str = "Vesta";
    pub const PORTRAIT: &'static str =
        "Vesta, a weathered stone bust of the goddess, with a little moss";

    pub fn of(time: VestaTime) -> &'static str {
        match time {
            VestaTime::Morning => "This morning",
            VestaTime::Afternoon => "This afternoon",
            VestaTime::Dinner => "Around dinner",
            VestaTime::AfterDinner => "After dinner",
        }
    }

    pub fn light(time: VestaTime) -> f64 {
        match time {
            VestaTime::Morning => 7.0,
            VestaTime::Afternoon => 14.0,
            VestaTime::Dinner => 18.0,
            VestaTime::AfterDinner => 22.0,
        }
    }
}
