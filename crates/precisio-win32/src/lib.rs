//! Precisio's hands and eyes in Windows: time and waiting, sending input, and seeing it. Only thin wrappers; every
//! decision is in `precisio-core`.

mod clock;
mod hook;
mod send;

pub use clock::{RunClock, Stopper, now, raise_priority};
pub use hook::{KeyboardHook, MouseHook, is_key_down};
pub use send::SystemInput;
