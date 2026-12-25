use std::fmt;

use super::{ClickType, Direction, Key, KeyChord, MouseButton, ScreenPoint, ScrollDirection, keys};

/// Stamped into `dwExtraInfo` of every input Precisio sends, so the recorder can ignore it. ASCII "PREC".
pub const INPUT_TAG: usize = 0x5052_4543;

/// One wheel notch (`WHEEL_DELTA`).
pub const WHEEL_DELTA: i32 = 120;

/// One step of synthesized input, mapped one-to-one onto a `SendInput` entry.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum InputAction {
    MoveTo(ScreenPoint),
    Button(MouseButton, Direction),
    /// Positive is up (vertical) or right (horizontal).
    Wheel {
        horizontal: bool,
        delta: i32,
    },
    Key(Key, Direction),
    /// A UTF-16 code unit sent as a Unicode character, independent of the keyboard layout.
    Char(u16, Direction),
}

/// Windows did not accept synthesized input, most often because the target window runs with higher integrity (as
/// administrator) than Precisio (UIPI).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct InputRejected;

impl fmt::Display for InputRejected {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str("Windows rejected the input")
    }
}

impl std::error::Error for InputRejected {}

pub trait InputSimulator {
    /// Sends `batch` in order, with no other input in between.
    fn send(&self, batch: &[InputAction]) -> Result<(), InputRejected>;
}

/// The batches that make up everything Precisio does to the mouse and keyboard.
pub mod batch {
    use super::Direction::{Down, Up};
    use super::*;

    /// Moves to `at` first, or clicks wherever the cursor is.
    pub fn click(button: MouseButton, click_type: ClickType, at: Option<ScreenPoint>) -> Vec<InputAction> {
        let mut actions: Vec<_> = at.map(InputAction::MoveTo).into_iter().collect();
        for _ in 0..click_type.count() {
            actions.extend([InputAction::Button(button, Down), InputAction::Button(button, Up)]);
        }

        actions
    }

    pub fn mouse_button(button: MouseButton, direction: Direction, at: Option<ScreenPoint>) -> Vec<InputAction> {
        at.map(InputAction::MoveTo).into_iter().chain([InputAction::Button(button, direction)]).collect()
    }

    pub fn move_to(to: ScreenPoint) -> Vec<InputAction> {
        vec![InputAction::MoveTo(to)]
    }

    pub fn scroll(direction: ScrollDirection, ticks: u32, at: Option<ScreenPoint>) -> Vec<InputAction> {
        let (horizontal, delta) = match direction {
            ScrollDirection::Up => (false, WHEEL_DELTA),
            ScrollDirection::Down => (false, -WHEEL_DELTA),
            ScrollDirection::Right => (true, WHEEL_DELTA),
            ScrollDirection::Left => (true, -WHEEL_DELTA),
        };
        let notch = InputAction::Wheel { horizontal, delta };
        at.map(InputAction::MoveTo).into_iter().chain((0..ticks).map(|_| notch)).collect()
    }

    /// Presses the chord's keys in order.
    pub fn keys_down(chord: &KeyChord) -> Vec<InputAction> {
        chord.keys().iter().map(|&key| InputAction::Key(key, Down)).collect()
    }

    /// Releases the chord's keys in reverse.
    pub fn keys_up(chord: &KeyChord) -> Vec<InputAction> {
        chord.keys().iter().rev().map(|&key| InputAction::Key(key, Up)).collect()
    }

    /// Presses the chord's keys in order, then releases them in reverse.
    pub fn press_keys(chord: &KeyChord) -> Vec<InputAction> {
        let mut actions = keys_down(chord);
        actions.extend(keys_up(chord));
        actions
    }

    /// Every UTF-16 code unit as a Unicode character. Line breaks (`\r\n`, `\n`, `\r`) and tabs are sent as the
    /// Enter and Tab keys instead, because many programs ignore them as characters.
    pub fn text(text: &str) -> Vec<InputAction> {
        let mut actions = Vec::with_capacity(text.len() * 2);
        let mut previous = '\0';
        for c in text.chars() {
            let key = match c {
                '\n' if previous == '\r' => None,
                '\r' | '\n' => Some(keys::ENTER),
                '\t' => Some(keys::TAB),
                _ => {
                    for unit in c.encode_utf16(&mut [0; 2]) {
                        actions.extend([InputAction::Char(*unit, Down), InputAction::Char(*unit, Up)]);
                    }

                    None
                }
            };
            actions.extend(key.iter().flat_map(|&key| [InputAction::Key(key, Down), InputAction::Key(key, Up)]));
            previous = c;
        }

        actions
    }
}

#[cfg(test)]
mod tests {
    use super::Direction::{Down, Up};
    use super::InputAction::{Button, Char, Key, MoveTo, Wheel};
    use super::keys::*;
    use super::*;

    const P: ScreenPoint = ScreenPoint::new(100, 200);

    #[test]
    fn single_click_at_cursor_is_press_then_release() {
        let left = MouseButton::Left;
        assert_eq!(batch::click(left, ClickType::Single, None), [Button(left, Down), Button(left, Up)]);
    }

    #[test]
    fn double_click_presses_and_releases_twice() {
        let middle = MouseButton::Middle;
        let once = [Button(middle, Down), Button(middle, Up)];
        assert_eq!(batch::click(middle, ClickType::Double, None), [once, once].concat());
    }

    #[test]
    fn click_at_a_position_moves_there_before_pressing() {
        let right = MouseButton::Right;
        assert_eq!(
            batch::click(right, ClickType::Single, Some(P)),
            [MoveTo(P), Button(right, Down), Button(right, Up)]
        );
    }

    #[test]
    fn move_is_one_absolute_move() {
        assert_eq!(batch::move_to(P), [MoveTo(P)]);
    }

    #[test]
    fn button_with_position_moves_first() {
        assert_eq!(batch::mouse_button(MouseButton::X1, Down, Some(P)), [MoveTo(P), Button(MouseButton::X1, Down)]);
    }

    #[test]
    fn button_without_position_only_presses_or_releases() {
        assert_eq!(batch::mouse_button(MouseButton::X2, Up, None), [Button(MouseButton::X2, Up)]);
    }

    #[test]
    fn scroll_sends_one_notch_per_tick() {
        for (direction, horizontal, delta) in [
            (ScrollDirection::Up, false, 120),
            (ScrollDirection::Down, false, -120),
            (ScrollDirection::Right, true, 120),
            (ScrollDirection::Left, true, -120),
        ] {
            assert_eq!(batch::scroll(direction, 3, None), [Wheel { horizontal, delta }; 3]);
        }
    }

    #[test]
    fn scroll_with_position_moves_first() {
        let down = Wheel { horizontal: false, delta: -WHEEL_DELTA };
        assert_eq!(batch::scroll(ScrollDirection::Down, 1, Some(P)), [MoveTo(P), down]);
    }

    #[test]
    fn chords_go_down_in_order_and_up_in_reverse() {
        let chord = KeyChord::new(&[CTRL, S]).unwrap();
        assert_eq!(batch::keys_down(&chord), [Key(CTRL, Down), Key(S, Down)]);
        assert_eq!(batch::keys_up(&chord), [Key(S, Up), Key(CTRL, Up)]);
        assert_eq!(batch::press_keys(&chord), [Key(CTRL, Down), Key(S, Down), Key(S, Up), Key(CTRL, Up)]);
    }

    fn typed(units: &[u16]) -> Vec<InputAction> {
        units.iter().flat_map(|&unit| [Char(unit, Down), Char(unit, Up)]).collect()
    }

    #[test]
    fn text_sends_each_utf16_unit_down_then_up() {
        assert_eq!(batch::text("Hi😀"), typed(&['H' as u16, 'i' as u16, 0xD83D, 0xDE00]));
    }

    #[test]
    fn line_breaks_and_tabs_become_keys() {
        let letter = |c: char| typed(&[c as u16]);
        let key = |key| vec![Key(key, Down), Key(key, Up)];
        assert_eq!(
            batch::text("a\r\nb\nc\rd\te\n\n"),
            [
                letter('a'),
                key(ENTER),
                letter('b'),
                key(ENTER),
                letter('c'),
                key(ENTER),
                letter('d'),
                key(TAB),
                letter('e'),
                key(ENTER),
                key(ENTER),
            ]
            .concat()
        );
    }
}
