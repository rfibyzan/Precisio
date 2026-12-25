//! The auto clicker: what the user typed, the settings it means, and the engine that clicks.

mod engine;
mod form;
mod interval;
mod random;
mod settings;

pub use engine::{RandomSource, run};
pub use form::{AutoClickerField, AutoClickerForm, FieldError, FormError, PositionMode, RepeatMode};
pub use interval::{IntervalScale, rate};
pub use random::Random;
pub use settings::{AutoClickerSettings, InvalidSetting};
