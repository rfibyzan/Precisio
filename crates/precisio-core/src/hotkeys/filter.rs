use std::sync::atomic::{AtomicBool, AtomicI64, Ordering::Relaxed};
use std::sync::{Arc, Mutex, PoisonError};

use super::bindings::modifier_mask;
use super::{HotkeyAction, Hotkeys};
use crate::input::Key;

/// One key event as a low-level keyboard hook sees it.
#[derive(Clone, Copy, Debug)]
pub struct KeyEvent {
    pub key: Key,
    pub down: bool,
    /// Precisio sent it itself: the event carries [`crate::input::INPUT_TAG`].
    pub own: bool,
    /// When it happened, in milliseconds of the system tick, as `GetMessageTime` counts.
    pub tick: u32,
}

/// What the hook does with a key event. Other programs only see what passes.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum KeyDecision {
    Pass,
    Swallow,
    Fire(HotkeyAction),
    /// For the field in Settings that is waiting for a hotkey.
    Capture,
}

/// The side of the hotkeys that the window works with while the hook reads it on its own thread.
#[derive(Debug)]
pub struct HotkeyControl {
    hotkeys: Mutex<Hotkeys>,
    armed: AtomicBool,
    capturing: AtomicBool,
    /// When Precisio itself last pressed the emergency key, or -1.
    own_emergency_tick: AtomicI64,
}

impl HotkeyControl {
    /// How far a `WM_HOTKEY` may trail the key press behind it.
    const OWN_PRESS_MS: u32 = 300;

    pub fn new(hotkeys: Hotkeys) -> HotkeyControl {
        HotkeyControl {
            hotkeys: Mutex::new(hotkeys),
            armed: AtomicBool::new(false),
            capturing: AtomicBool::new(false),
            own_emergency_tick: AtomicI64::new(-1),
        }
    }

    pub fn hotkeys(&self) -> Hotkeys {
        *self.hotkeys.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// The next key press already uses the new hotkeys.
    pub fn set_hotkeys(&self, hotkeys: Hotkeys) {
        *self.hotkeys.lock().unwrap_or_else(PoisonError::into_inner) = hotkeys;
    }

    /// Arms the emergency stop, which is only taken from other programs while something runs.
    pub fn arm(&self, armed: bool) {
        self.armed.store(armed, Relaxed);
    }

    /// Sends every physical key to the field that is waiting for a hotkey. Nothing fires but the emergency stop.
    pub fn capture(&self, capturing: bool) {
        self.capturing.store(capturing, Relaxed);
    }

    /// Whether a `WM_HOTKEY` for the emergency key, sent at `tick`, should stop everything.
    ///
    /// The key is registered as well because the hook sees nothing while a window of an administrator is in front.
    /// But Windows also sends the message for the Esc that a macro presses, and that must not stop the macro.
    pub fn is_emergency(&self, tick: u32) -> bool {
        let own = self.own_emergency_tick.load(Relaxed);
        self.armed.load(Relaxed) && (own < 0 || tick.wrapping_sub(own as u32) > Self::OWN_PRESS_MS)
    }
}

/// Decides for each key event whether it fires a hotkey and whether other programs see it. Lives on the hook's
/// thread.
///
/// Only the physical keyboard counts. Input that Precisio sent neither fires a hotkey nor changes what is taken to
/// be held, so a macro that presses Esc or holds Shift cannot stop itself or block the emergency stop.
#[derive(Debug)]
pub struct HotkeyFilter {
    control: Arc<HotkeyControl>,
    /// Physical keys that went down and are not up yet.
    held: Vec<Key>,
    /// Keys whose press was swallowed: their repeats and their release are too.
    swallowed: Vec<Key>,
}

impl HotkeyFilter {
    pub fn new(control: Arc<HotkeyControl>) -> HotkeyFilter {
        HotkeyFilter { control, held: Vec::new(), swallowed: Vec::new() }
    }

    /// `is_down` tells whether Windows considers a key down right now, whoever pressed it.
    pub fn handle(&mut self, event: &KeyEvent, is_down: impl Fn(Key) -> bool) -> KeyDecision {
        let KeyEvent { key, down, own, tick } = *event;
        let hotkeys = self.control.hotkeys();
        if own {
            if down && hotkeys.trigger(HotkeyAction::Emergency).is_some_and(|trigger| trigger.key == key) {
                self.control.own_emergency_tick.store(tick.into(), Relaxed);
            }

            return KeyDecision::Pass;
        }

        let capturing = self.control.capturing.load(Relaxed);
        if !down {
            take(&mut self.held, key);
            return match (take(&mut self.swallowed, key), capturing) {
                (false, _) => KeyDecision::Pass,
                (true, false) => KeyDecision::Swallow,
                (true, true) => KeyDecision::Capture,
            };
        }

        // The key that opened the field still repeats. Its press reached Windows, so its release has to as well.
        if capturing && self.held.contains(&key) && is_down(key) {
            return KeyDecision::Swallow;
        }

        // A swallowed key never reaches the key state of Windows, so only its release ends it. If the hook misses
        // that release (lock screen, secure desktop), the next press is taken for a repeat and is lost.
        let repeats = self.swallowed.contains(&key);
        let decision = match self.fired(&hotkeys, key, is_down) {
            Some(HotkeyAction::Emergency) if capturing => KeyDecision::Fire(HotkeyAction::Emergency),
            _ if capturing => KeyDecision::Capture,
            _ if repeats => KeyDecision::Swallow,
            Some(action) => KeyDecision::Fire(action),
            None => KeyDecision::Pass,
        };
        let list = if decision == KeyDecision::Pass { &mut self.held } else { &mut self.swallowed };
        if !list.contains(&key) {
            list.push(key);
        }

        decision
    }

    fn fired(&mut self, hotkeys: &Hotkeys, key: Key, is_down: impl Fn(Key) -> bool) -> Option<HotkeyAction> {
        let armed = self.control.armed.load(Relaxed);
        let mut held = None;
        HotkeyAction::ALL.into_iter().find(|&action| {
            let emergency = action == HotkeyAction::Emergency;
            let Some(trigger) = hotkeys.trigger(action).filter(|trigger| trigger.key == key) else { return false };
            if emergency && !armed {
                return false;
            }

            let held = *held.get_or_insert_with(|| {
                // Forget keys whose release the hook missed.
                self.held.retain(|&key| is_down(key));
                modifier_mask(&self.held)
            });
            // The emergency stop must work whatever else is held. The others match exactly, as Windows does, so
            // that Ctrl+F6 in another program is not taken for F6.
            if emergency { held & trigger.modifiers == trigger.modifiers } else { held == trigger.modifiers }
        })
    }
}

/// Removes a key from the list, and tells whether it was there.
fn take(keys: &mut Vec<Key>, key: Key) -> bool {
    let index = keys.iter().position(|&other| other == key);
    index.map(|index| keys.swap_remove(index)).is_some()
}

#[cfg(test)]
mod tests {
    use super::HotkeyAction::*;
    use super::KeyDecision::*;
    use super::*;
    use crate::input::KeyChord;
    use crate::input::keys::*;

    const LEFT_CTRL: Key = Key(0xA2);
    const LEFT_SHIFT: Key = Key(0xA0);
    const F10: Key = Key(0x79);
    const SPACE: Key = Key(0x20);

    /// A filter with a keyboard. As in Windows, the key state changes after the hook has run, and not for an event
    /// that it swallowed.
    struct Keyboard {
        control: Arc<HotkeyControl>,
        filter: HotkeyFilter,
        down: Vec<Key>,
    }

    impl Keyboard {
        fn new() -> Keyboard {
            Keyboard::with(|_| {})
        }

        fn with(change: impl FnOnce(&mut Hotkeys)) -> Keyboard {
            let mut hotkeys = Hotkeys::default();
            change(&mut hotkeys);
            let control = Arc::new(HotkeyControl::new(hotkeys));
            Keyboard { filter: HotkeyFilter::new(control.clone()), control, down: Vec::new() }
        }

        fn armed() -> Keyboard {
            let keyboard = Keyboard::new();
            keyboard.control.arm(true);
            keyboard
        }

        fn send(&mut self, event: KeyEvent) -> KeyDecision {
            let decision = self.filter.handle(&event, |key| self.down.contains(&key));
            if decision == Pass {
                take(&mut self.down, event.key);
                if event.down {
                    self.down.push(event.key);
                }
            }

            decision
        }

        fn press(&mut self, key: Key) -> KeyDecision {
            self.send(KeyEvent { key, down: true, own: false, tick: 0 })
        }

        fn release(&mut self, key: Key) -> KeyDecision {
            self.send(KeyEvent { key, down: false, own: false, tick: 0 })
        }

        fn own_press(&mut self, key: Key, tick: u32) -> KeyDecision {
            self.send(KeyEvent { key, down: true, own: true, tick })
        }
    }

    #[test]
    fn a_hotkey_fires_once_and_is_kept_from_other_programs() {
        let mut keyboard = Keyboard::new();
        assert_eq!(keyboard.press(F6), Fire(StartStop));
        assert_eq!(keyboard.press(F6), Swallow, "a repeat does not fire again");
        assert_eq!(keyboard.release(F6), Swallow);
        assert_eq!(keyboard.press(F6), Fire(StartStop));
        assert_eq!((keyboard.press(F8), keyboard.press(F9)), (Fire(Record), Fire(Play)));
    }

    #[test]
    fn other_keys_pass() {
        let mut keyboard = Keyboard::new();
        assert_eq!((keyboard.press(A), keyboard.release(A)), (Pass, Pass));
    }

    #[test]
    fn a_cleared_hotkey_does_nothing() {
        assert_eq!(Keyboard::with(|hotkeys| hotkeys.clear(Play)).press(F9), Pass);
    }

    #[test]
    fn input_from_precisio_is_ignored() {
        let mut keyboard = Keyboard::new();
        assert_eq!(keyboard.own_press(F6, 0), Pass);
        assert_eq!(keyboard.press(F6), Fire(StartStop));
    }

    #[test]
    fn the_emergency_stop_fires_only_while_armed() {
        let mut keyboard = Keyboard::new();
        assert_eq!((keyboard.press(ESCAPE), keyboard.release(ESCAPE)), (Pass, Pass));
        keyboard.control.arm(true);
        assert_eq!(keyboard.press(ESCAPE), Fire(Emergency));
        keyboard.control.arm(false);
        assert_eq!(keyboard.release(ESCAPE), Swallow, "its press was swallowed as well");
    }

    #[test]
    fn the_emergency_stop_fires_whatever_else_is_held() {
        let mut keyboard = Keyboard::armed();
        keyboard.own_press(LEFT_SHIFT, 0);
        keyboard.press(LEFT_CTRL);
        assert_eq!(keyboard.press(ESCAPE), Fire(Emergency));
    }

    #[test]
    fn other_hotkeys_need_exactly_their_modifiers() {
        let mut plain = Keyboard::new();
        plain.press(LEFT_CTRL);
        assert_eq!(plain.press(F6), Pass, "Ctrl+F6 is not F6");

        let mut with_ctrl = Keyboard::with(|hotkeys| hotkeys.set(StartStop, KeyChord::new(&[CTRL, F6]).unwrap()));
        assert_eq!((with_ctrl.press(F6), with_ctrl.release(F6)), (Pass, Pass), "F6 is not Ctrl+F6");
        with_ctrl.press(LEFT_CTRL);
        assert_eq!(with_ctrl.press(F6), Fire(StartStop), "the left Ctrl is a Ctrl");
    }

    #[test]
    fn a_modifier_whose_release_was_missed_is_forgotten() {
        let mut keyboard = Keyboard::new();
        keyboard.press(LEFT_CTRL);
        keyboard.down.clear(); // Released on the secure desktop, after Ctrl+Alt+Del.
        assert_eq!(keyboard.press(F6), Fire(StartStop));
    }

    #[test]
    fn a_missed_release_of_a_hotkey_costs_only_the_next_press() {
        let mut keyboard = Keyboard::new();
        keyboard.press(F6);
        assert_eq!((keyboard.press(F6), keyboard.release(F6)), (Swallow, Swallow), "looks like a repeat");
        assert_eq!(keyboard.press(F6), Fire(StartStop));
    }

    #[test]
    fn new_hotkeys_apply_at_once() {
        let mut keyboard = Keyboard::new();
        let mut hotkeys = Hotkeys::default();
        hotkeys.set(StartStop, F10.into());
        keyboard.control.set_hotkeys(hotkeys);
        assert_eq!((keyboard.press(F6), keyboard.press(F10)), (Pass, Fire(StartStop)));
    }

    #[test]
    fn every_physical_key_goes_to_a_field_that_is_waiting() {
        let mut keyboard = Keyboard::new();
        keyboard.control.capture(true);
        for key in [F6, A] {
            assert_eq!((keyboard.press(key), keyboard.press(key), keyboard.release(key)), (Capture, Capture, Capture));
        }

        assert_eq!(keyboard.own_press(A, 0), Pass);
    }

    #[test]
    fn the_key_that_opened_a_field_is_not_captured_by_its_repeats() {
        let mut keyboard = Keyboard::new();
        assert_eq!(keyboard.press(SPACE), Pass);
        keyboard.control.capture(true);
        assert_eq!(keyboard.press(SPACE), Swallow);
        assert_eq!(keyboard.release(SPACE), Pass, "Windows saw the press, so it has to see the release");
        assert_eq!(keyboard.press(SPACE), Capture);
    }

    #[test]
    fn a_field_captures_a_key_whose_release_was_missed() {
        let mut keyboard = Keyboard::new();
        keyboard.press(A);
        keyboard.down.clear();
        keyboard.control.capture(true);
        assert_eq!(keyboard.press(A), Capture);
    }

    #[test]
    fn a_key_held_when_the_field_stops_waiting_stays_hidden_until_its_release() {
        let mut keyboard = Keyboard::new();
        keyboard.control.capture(true);
        keyboard.press(CTRL);
        keyboard.control.capture(false);
        assert_eq!((keyboard.release(CTRL), keyboard.press(CTRL)), (Swallow, Pass));
    }

    #[test]
    fn the_emergency_stop_works_while_a_field_is_waiting() {
        let mut keyboard = Keyboard::armed();
        keyboard.control.capture(true);
        assert_eq!(keyboard.press(ESCAPE), Fire(Emergency));
    }

    #[test]
    fn a_registered_emergency_counts_when_the_hook_missed_the_press() {
        assert!(Keyboard::armed().control.is_emergency(5000));
        assert!(!Keyboard::new().control.is_emergency(5000), "nothing runs");
    }

    #[test]
    fn a_registered_emergency_from_a_macro_is_ignored() {
        let mut keyboard = Keyboard::armed();
        keyboard.own_press(ESCAPE, 1000);
        assert!(!keyboard.control.is_emergency(1000) && !keyboard.control.is_emergency(1250));
        assert!(keyboard.control.is_emergency(1400), "a later press that the hook never saw");

        keyboard.own_press(ESCAPE, u32::MAX - 10);
        assert!(!keyboard.control.is_emergency(5), "the tick count wrapped around");
    }

    #[test]
    fn a_registered_emergency_is_only_doubted_for_presses_of_its_own_key() {
        let mut keyboard = Keyboard::armed();
        keyboard.own_press(F6, 1000);
        assert!(keyboard.control.is_emergency(1000));

        let mut hotkeys = Hotkeys::default();
        hotkeys.set(Emergency, KeyChord::new(&[CTRL, F10]).unwrap());
        keyboard.control.set_hotkeys(hotkeys);
        keyboard.own_press(F10, 1000);
        assert!(!keyboard.control.is_emergency(1100));
    }
}
