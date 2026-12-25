//! Everything Precisio decides, without touching Windows: input goes out through [`input::InputSimulator`] and time
//! comes in through [`time::Clock`], so all of it is tested with fakes.
#![forbid(unsafe_code)]

pub mod clicking;
pub mod hotkeys;
pub mod input;
pub mod macros;
pub mod recording;
pub mod settings;
pub mod text;
pub mod time;
pub mod view;

#[cfg(test)]
mod fakes;
