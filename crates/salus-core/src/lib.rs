//! Pure craving-forecasting domain engine for Salus.
//!
//! This crate has zero I/O, database, or network dependencies. All types use
//! exact serde mappings compatible with the existing HTTP API and saved JSON
//! account formats (`camelCase` fields, `PascalCase` string enums).

pub mod archetypes;
pub mod checkout;
pub mod contracts;
pub mod daily_tips;
pub mod forecasting;
pub mod glp1;
pub mod helping;
pub mod looks;
pub mod loop_state;
pub mod models;
pub mod nudges;
pub mod presentation;
pub mod signals;
pub mod vesta_talk;
pub mod weekly;

pub use archetypes::*;
pub use checkout::*;
pub use forecasting::*;
pub use glp1::*;
pub use helping::*;
pub use looks::*;
pub use loop_state::*;
pub use models::*;
pub use nudges::*;
pub use signals::*;
pub use weekly::*;
