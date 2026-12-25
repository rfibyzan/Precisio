//! Turning input events into the steps of a macro.

use crate::input::{Direction, Key, MouseButton, ScreenPoint, ScrollDirection, WHEEL_DELTA, keys};
use crate::macros::{KeyAction, Step};
use crate::time::Time;

/// One input event as a low-level hook saw it.
#[derive(Clone, Copy, Debug)]
pub struct RecordedEvent {
    /// When the hook ran.
    pub time: Time,
    /// Precisio sent it itself: the event carries [`crate::input::INPUT_TAG`].
    pub own: bool,
    pub input: RecordedInput,
}

#[derive(Clone, Copy, Debug)]
pub enum RecordedInput {
    Move(ScreenPoint),
    Button {
        button: MouseButton,
        direction: Direction,
        at: ScreenPoint,
    },
    /// 120 is a notch, up or to the right.
    Wheel {
        horizontal: bool,
        delta: i32,
        at: ScreenPoint,
    },
    Key {
        key: Key,
        direction: Direction,
    },
}

/// What to leave out at the end of a recording: the presses that stopped it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RecordingCut {
    /// Nothing: a hotkey never reaches the recording.
    None,
    /// The press on Precisio's own button: the last left click, Space or Enter, and what came after.
    LastPress,
    /// The press that opened a menu, the last right click or Menu key, and what came after. With no such press, as
    /// `LastPress`.
    MenuOpen,
    /// The press that closed the window: as `LastPress`, or Alt+F4 if that came later.
    WindowClose,
}

/// Turns events into steps as they come, each as the low-level step it is, with a wait for the time since the one
/// before. Nothing is merged into clicks or typed text, and no move is left out.
///
/// Waits come from the time since the start, rounded once, so however many there are they add up to the real length.
#[derive(Debug)]
pub struct MacroRecorder {
    start: Time,
    steps: Vec<Step>,
    /// From the start to the last step, in microseconds.
    last_us: i64,
    /// What went down during the recording and is not up yet.
    buttons: Vec<MouseButton>,
    keys: Vec<Key>,
    /// Movement of the wheels short of a notch, as touchpads send it.
    vertical_rest: i32,
    horizontal_rest: i32,
    is_full: bool,
    /// Where the steps of the last press of each kind that can stop a recording begin.
    last_press: Option<usize>,
    last_menu_press: Option<usize>,
    last_alt: Option<usize>,
    last_close_shortcut: Option<usize>,
}

impl MacroRecorder {
    /// The most steps a recording holds: as many of the largest one as fit in a file that still opens
    /// ([`crate::macros::file::MAX_BYTES`]).
    pub const MAX_STEPS: usize = 350_000;

    /// Memory for a full recording is reserved at once, so that adding an event never has to move the steps while
    /// Windows waits for the hook. Windows only hands out the part that is used.
    pub fn new(start: Time) -> MacroRecorder {
        MacroRecorder {
            start,
            steps: Vec::with_capacity(Self::MAX_STEPS),
            last_us: 0,
            buttons: Vec::new(),
            keys: Vec::new(),
            vertical_rest: 0,
            horizontal_rest: 0,
            is_full: false,
            last_press: None,
            last_menu_press: None,
            last_alt: None,
            last_close_shortcut: None,
        }
    }

    pub fn step_count(&self) -> usize {
        self.steps.len()
    }

    /// Whether the recording reached [`MacroRecorder::MAX_STEPS`]. It ignores events from then on.
    pub fn is_full(&self) -> bool {
        self.is_full
    }

    pub fn add(&mut self, event: &RecordedEvent) {
        if self.is_full || event.own {
            return;
        }

        match event.input {
            RecordedInput::Move(to) => {
                if self.make_room(event.time, 1) {
                    self.steps.push(Step::move_to(to));
                }
            }
            RecordedInput::Button { button, direction, at } => {
                // A release whose press came before the recording is no part of it.
                let held = self.buttons.iter().position(|&held| held == button);
                if (direction == Direction::Up && held.is_none()) || !self.make_room(event.time, 1) {
                    return;
                }

                match (direction, held) {
                    (Direction::Down, None) => self.buttons.push(button),
                    (Direction::Up, Some(held)) => drop(self.buttons.swap_remove(held)),
                    _ => {}
                }

                match (direction, button) {
                    (Direction::Down, MouseButton::Left) => self.last_press = Some(self.steps.len()),
                    (Direction::Down, MouseButton::Right) => self.last_menu_press = Some(self.steps.len()),
                    _ => {}
                }

                self.steps.push(Step::Button { button, direction, at: Some(at) });
            }
            RecordedInput::Key { key, direction } => self.add_key(event.time, key, direction),
            RecordedInput::Wheel { horizontal, delta, at } => self.add_wheel(event.time, horizontal, delta, at),
        }
    }

    fn add_key(&mut self, time: Time, key: Key, direction: Direction) {
        const SPACE: Key = Key(0x20);
        const MENU: Key = Key(0x5D);
        const F4: Key = Key(0x73);
        let is_alt = |key: Key| key.is_modifier() && key.modifier_group() == keys::ALT.modifier_group();

        let held = self.keys.iter().position(|&held| held == key);
        if (direction == Direction::Up && held.is_none()) || !self.make_room(time, 1) {
            return;
        }

        let next = Some(self.steps.len());
        let action = match direction {
            Direction::Down => {
                let alt_held = self.keys.iter().any(|&held| is_alt(held));
                match key {
                    SPACE | keys::ENTER => self.last_press = next,
                    MENU => self.last_menu_press = next,
                    F4 if alt_held => self.last_close_shortcut = self.last_alt,
                    // Held down it repeats; the first one counts.
                    _ if is_alt(key) && !alt_held => self.last_alt = next,
                    _ => {}
                }

                if held.is_none() {
                    self.keys.push(key);
                }

                KeyAction::Down
            }
            Direction::Up => {
                self.keys.retain(|&held| held != key);
                KeyAction::Up
            }
        };
        self.steps.push(Step::Key { keys: key.into(), action });
    }

    fn add_wheel(&mut self, time: Time, horizontal: bool, delta: i32, at: ScreenPoint) {
        let rest = if horizontal { self.horizontal_rest } else { self.vertical_rest };
        let total = rest.saturating_add(delta);
        let mut ticks = (total / WHEEL_DELTA).unsigned_abs();
        if ticks > 0 && !self.make_room(time, ticks.div_ceil(Step::MAX_TICKS) as usize) {
            return;
        }

        *(if horizontal { &mut self.horizontal_rest } else { &mut self.vertical_rest }) = total % WHEEL_DELTA;
        let direction = match (horizontal, total > 0) {
            (false, true) => ScrollDirection::Up,
            (false, false) => ScrollDirection::Down,
            (true, true) => ScrollDirection::Right,
            (true, false) => ScrollDirection::Left,
        };
        while ticks > 0 {
            let part = ticks.min(Step::MAX_TICKS);
            self.steps.push(Step::Scroll { direction, ticks: part, at: Some(at) });
            ticks -= part;
        }
    }

    /// Adds the wait before an event of this many steps. Without room for both, the recording is full.
    fn make_room(&mut self, time: Time, steps: usize) -> bool {
        let us = (time - self.start).as_micros().max(self.last_us);
        let mut wait = us - self.last_us;
        let waits = wait.div_euclid(Step::MAX_US) + i64::from(wait % Step::MAX_US > 0);
        if self.steps.len() as i64 + waits + steps as i64 > Self::MAX_STEPS as i64 {
            self.is_full = true;
            return false;
        }

        while wait > 0 {
            let part = wait.min(Step::MAX_US);
            self.steps.push(Step::Wait { us: part });
            wait -= part;
        }

        self.last_us = us;
        true
    }

    /// The recorded steps, without the presses that stopped the recording and without a wait at the end.
    pub fn finish(mut self, cut: RecordingCut) -> Vec<Step> {
        let end = match cut {
            RecordingCut::None => None,
            RecordingCut::LastPress => self.last_press,
            RecordingCut::MenuOpen => self.last_menu_press.or(self.last_press),
            RecordingCut::WindowClose => self.last_press.max(self.last_close_shortcut),
        };
        self.steps.truncate(end.unwrap_or(self.steps.len()));
        while matches!(self.steps.last(), Some(Step::Wait { .. })) {
            self.steps.pop();
        }

        self.steps
    }
}

#[cfg(test)]
mod tests {
    use super::RecordingCut::*;
    use super::*;
    use crate::input::keys::*;
    use crate::macros::builders::*;
    use crate::macros::file;

    const SPACE: Key = Key(0x20);
    const MENU: Key = Key(0x5D);
    const LEFT_ALT: Key = Key(0xA4);
    const F4: Key = Key(0x73);

    const START: Time = Time::from_secs(5);

    /// An event so many milliseconds after the start.
    fn after(ms: i64, input: RecordedInput) -> RecordedEvent {
        RecordedEvent { time: START + Time::from_millis(ms), own: false, input }
    }

    fn moved(ms: i64, x: i32, y: i32) -> RecordedEvent {
        after(ms, RecordedInput::Move(at(x, y)))
    }

    fn button(ms: i64, button: MouseButton, direction: Direction) -> RecordedEvent {
        after(ms, RecordedInput::Button { button, direction, at: at(9, 9) })
    }

    fn key(ms: i64, key: Key, direction: Direction) -> RecordedEvent {
        after(ms, RecordedInput::Key { key, direction })
    }

    fn wheel(ms: i64, horizontal: bool, delta: i32) -> RecordedEvent {
        after(ms, RecordedInput::Wheel { horizontal, delta, at: at(ms as i32, 8) })
    }

    fn recorder(events: &[RecordedEvent]) -> MacroRecorder {
        let mut recorder = MacroRecorder::new(START);
        events.iter().for_each(|event| recorder.add(event));
        recorder
    }

    fn record(events: &[RecordedEvent]) -> Vec<Step> {
        recorder(events).finish(None)
    }

    #[test]
    fn the_time_between_events_becomes_waits_with_none_at_the_end() {
        let events = [moved(2, 10, 20), key(2, CTRL, Direction::Down), key(5, C, Direction::Down)];
        assert_eq!(record(&events), [wait(2), move_to(10, 20), down(CTRL), wait(3), down(C)]);
    }

    #[test]
    fn rounding_never_adds_up() {
        // Each event is a third of a second after the last, which is no whole number of microseconds.
        let third = |n: i64| RecordedEvent { time: START + Time::from_nanos(n * 1_000_000_000 / 3), ..moved(0, 1, 1) };
        let steps = record(&[third(1), third(2), third(3)]);
        let waits: Vec<i64> = steps
            .iter()
            .filter_map(|step| match step {
                Step::Wait { us } => Some(*us),
                _ => Option::None,
            })
            .collect();
        assert_eq!(waits, [333_333, 333_333, 333_334]);
    }

    #[test]
    fn a_click_is_a_press_and_a_release() {
        for name in [MouseButton::Left, MouseButton::Middle, MouseButton::X1, MouseButton::X2] {
            let events = [button(0, name, Direction::Down), button(1, name, Direction::Up)];
            assert_eq!(record(&events), [mouse_down(name, Some(at(9, 9))), wait(1), mouse_up(name, Some(at(9, 9)))]);
        }
    }

    #[test]
    fn every_move_is_kept_even_to_the_same_place() {
        let events = [moved(0, 5, 5), moved(0, 5, 5), moved(0, 0, 3)];
        assert_eq!(record(&events), [move_to(5, 5), move_to(5, 5), move_to(0, 3)]);
    }

    #[test]
    fn a_release_whose_press_came_before_the_recording_is_dropped() {
        let events = [button(1, MouseButton::Left, Direction::Up), key(2, SPACE, Direction::Up), moved(3, 2, 2)];
        assert_eq!(record(&events), [wait(3), move_to(2, 2)]);
    }

    #[test]
    fn a_key_held_down_keeps_its_repeats() {
        let events = [key(0, A, Direction::Down), key(0, A, Direction::Down), key(0, A, Direction::Up)];
        assert_eq!(record(&events), [down(A), down(A), up(A)]);
        assert_eq!(record(&[events[0], events[1], events[2], events[2]]).len(), 3, "it is up after one release");
    }

    #[test]
    fn input_from_precisio_is_ignored() {
        let own = RecordedEvent { own: true, ..moved(1, 1, 1) };
        assert_eq!(record(&[own, moved(2, 2, 2)]), [wait(2), move_to(2, 2)]);
    }

    #[test]
    fn whole_notches_become_scroll_steps() {
        for (horizontal, delta, direction, ticks) in [
            (false, 120, ScrollDirection::Up, 1),
            (false, -240, ScrollDirection::Down, 2),
            (true, 120, ScrollDirection::Right, 1),
            (true, -360, ScrollDirection::Left, 3),
        ] {
            assert_eq!(record(&[wheel(0, horizontal, delta)]), [scroll(direction, ticks, Some(at(0, 8)))]);
        }
    }

    #[test]
    fn parts_of_a_notch_add_up_and_cancel_out() {
        let events: Vec<_> = (1..=8).map(|ms| wheel(ms, false, 15)).collect();
        assert_eq!(record(&events), [wait(8), scroll(ScrollDirection::Up, 1, Some(at(8, 8)))]);

        let back = [wheel(0, false, 60), wheel(0, true, 60), wheel(0, false, -60), wheel(0, false, -120)];
        assert_eq!(record(&back), [scroll(ScrollDirection::Down, 1, Some(at(0, 8)))]);
    }

    #[test]
    fn a_huge_turn_of_the_wheel_is_several_steps() {
        let place = Some(at(0, 8));
        assert_eq!(
            record(&[wheel(0, false, 120 * 150)]),
            [scroll(ScrollDirection::Up, 100, place), scroll(ScrollDirection::Up, 50, place)]
        );
    }

    #[test]
    fn a_pause_of_days_is_several_waits() {
        let day = Step::MAX_US / 1000;
        assert_eq!(record(&[moved(day * 2 + 5, 1, 1)]), [wait(day), wait(day), wait(5), move_to(1, 1)]);
    }

    #[test]
    fn time_that_goes_back_gives_no_wait() {
        let events = [moved(-1, 0, 0), moved(5, 1, 1), moved(3, 2, 2), moved(6, 3, 3)];
        assert_eq!(record(&events), [move_to(0, 0), wait(5), move_to(1, 1), move_to(2, 2), wait(1), move_to(3, 3)]);
    }

    #[test]
    fn a_full_recording_ignores_the_rest_and_still_fits_in_a_file() {
        let largest = RecordedInput::Button {
            button: MouseButton::Middle,
            direction: Direction::Down,
            at: at(i32::MIN, i32::MIN),
        };
        let mut recorder = recorder(&[]);
        let reserved = recorder.steps.capacity();
        for _ in 0..MacroRecorder::MAX_STEPS {
            recorder.add(&after(0, largest));
        }

        assert!(!recorder.is_full());
        recorder.add(&moved(0, 1, 1));
        assert!(recorder.is_full());
        assert_eq!((recorder.step_count(), recorder.steps.capacity()), (MacroRecorder::MAX_STEPS, reserved));

        let json = file::write(&recorder.finish(None));
        assert!(json.len() as u64 <= file::MAX_BYTES, "{} bytes", json.len());
    }

    #[test]
    fn stopping_drops_the_press_that_stopped_the_recording() {
        use Direction::{Down as D, Up as U};
        use MouseButton::{Left, Right};
        let typed = [key(1, A, D), key(2, A, U)];
        let kept = vec![wait(1), down(A), wait(1), up(A)];
        let cases: [(&str, RecordingCut, &[RecordedEvent]); 10] = [
            ("a click on the button", LastPress, &[button(4, Left, D), button(5, Left, U)]),
            ("Space on the button", LastPress, &[key(4, SPACE, D), key(5, SPACE, U)]),
            ("Enter on the button", LastPress, &[key(4, ENTER, D)]),
            ("a menu", MenuOpen, &[button(3, Right, D), button(4, Right, U), moved(5, 8, 8), button(6, Left, D)]),
            ("the Menu key", MenuOpen, &[key(3, MENU, D), key(4, MENU, U), key(5, ENTER, D)]),
            ("a menu without a press that opened it", MenuOpen, &[button(4, Left, D)]),
            ("the close button", WindowClose, &[button(4, Left, D), button(5, Left, U)]),
            ("Alt+F4", WindowClose, &[key(3, LEFT_ALT, D), key(4, LEFT_ALT, D), key(5, F4, D)]),
            ("nothing to drop", None, &[]),
            ("no such press", WindowClose, &[]),
        ];
        for (name, cut, stop) in cases {
            assert_eq!(recorder(&[&typed[..], stop].concat()).finish(cut), kept, "{name}");
        }
    }

    #[test]
    fn stopping_keeps_the_presses_before_the_last_one() {
        use Direction::{Down as D, Up as U};
        use MouseButton::{Left, Right};
        let click = |ms, name| [button(ms, name, D), button(ms, name, U)];
        let menu = [click(1, Right), click(2, Right)].concat();
        assert_eq!(recorder(&menu).finish(MenuOpen).len(), 3);
        assert_eq!(recorder(&click(1, Right)).finish(LastPress).len(), 3, "a right click pushes no button");

        let alt_f4 = [&click(1, Left)[..], &[key(3, LEFT_ALT, D), key(4, F4, D)]].concat();
        assert_eq!(recorder(&alt_f4).finish(WindowClose).len(), 3, "the click before the shortcut stays");
        let alt_then_click = [&[key(1, LEFT_ALT, D), key(2, LEFT_ALT, U)][..], &click(3, Left)].concat();
        assert_eq!(recorder(&alt_then_click).finish(WindowClose).len(), 4, "Alt alone closes nothing");
    }
}
