//! Global hotkeys: which keys they are, and what each key press on the physical keyboard means to them.

mod bindings;
mod filter;

pub use bindings::{HotkeyAction, Hotkeys};
pub use filter::{HotkeyControl, HotkeyFilter, KeyDecision, KeyEvent};
