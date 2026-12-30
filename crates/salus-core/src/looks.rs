//! Visual look enum shared between API and clients.

use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
pub enum SalusLook {
    #[default]
    Garden,
    Ocean,
}

impl SalusLook {
    pub fn label(self) -> &'static str {
        match self {
            SalusLook::Garden => "Garden",
            SalusLook::Ocean => "Ocean",
        }
    }
}
