//! Short constructors for macro tests. Durations are milliseconds.

use super::*;
use crate::input::{ClickType, Direction, Key, KeyChord, MouseButton, ScreenPoint, ScrollDirection};

pub fn at(x: i32, y: i32) -> ScreenPoint {
    ScreenPoint::new(x, y)
}

pub fn path(indices: &[usize]) -> StepPath {
    StepPath::new(indices)
}

pub fn chord(keys: &[Key]) -> KeyChord {
    KeyChord::new(keys).unwrap()
}

pub fn wait(ms: i64) -> Step {
    Step::Wait { us: ms * 1000 }
}

pub fn press(key: Key) -> Step {
    key_step(&[key], KeyAction::Press)
}

pub fn down(key: Key) -> Step {
    key_step(&[key], KeyAction::Down)
}

pub fn up(key: Key) -> Step {
    key_step(&[key], KeyAction::Up)
}

pub fn key_step(keys: &[Key], action: KeyAction) -> Step {
    Step::Key { keys: chord(keys), action }
}

pub fn click(button: MouseButton, click_type: ClickType, at: Option<ScreenPoint>) -> Step {
    Step::Click { button, click_type, at }
}

pub fn mouse_down(button: MouseButton, at: Option<ScreenPoint>) -> Step {
    Step::Button { button, direction: Direction::Down, at }
}

pub fn mouse_up(button: MouseButton, at: Option<ScreenPoint>) -> Step {
    Step::Button { button, direction: Direction::Up, at }
}

pub fn scroll(direction: ScrollDirection, ticks: u32, at: Option<ScreenPoint>) -> Step {
    Step::Scroll { direction, ticks, at }
}

pub fn move_to(x: i32, y: i32) -> Step {
    Step::move_to(at(x, y))
}

pub fn text(text: &str) -> Step {
    Step::Text(text.into())
}

pub fn hold_for(key: Key, ms: i64) -> Step {
    Step::HoldFor { target: HoldTarget::Keys(key.into()), us: ms * 1000 }
}

pub fn hold_mouse_for(button: MouseButton, at: Option<ScreenPoint>, ms: i64) -> Step {
    Step::HoldFor { target: HoldTarget::Mouse { button, at }, us: ms * 1000 }
}

pub fn hold_while(key: Key, steps: Vec<Step>) -> Step {
    Step::block(BlockKind::HoldWhile(HoldTarget::Keys(key.into())), steps)
}

pub fn hold_mouse_while(button: MouseButton, at: Option<ScreenPoint>, steps: Vec<Step>) -> Step {
    Step::block(BlockKind::HoldWhile(HoldTarget::Mouse { button, at }), steps)
}

pub fn repeat(count: u32, steps: Vec<Step>) -> Step {
    Step::repeat(Some(count), steps)
}

pub fn forever(steps: Vec<Step>) -> Step {
    Step::repeat(None, steps)
}
