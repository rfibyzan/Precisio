use crate::input::{Key, KeyChord, keys};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HotkeyAction {
    StartStop,
    Record,
    Play,
    /// Stops everything. Armed only while something runs.
    Emergency,
}

impl HotkeyAction {
    pub const ALL: [HotkeyAction; 4] =
        [HotkeyAction::StartStop, HotkeyAction::Record, HotkeyAction::Play, HotkeyAction::Emergency];
}

/// The chord of each hotkey. Any but the emergency stop may be without one: there must always be a way to stop.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Hotkeys {
    chords: [Option<KeyChord>; HotkeyAction::ALL.len()],
}

/// When a chord fires: its last key goes down while its modifiers are held, on either side of the keyboard.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(super) struct Trigger {
    pub key: Key,
    pub modifiers: u8,
}

impl Default for Hotkeys {
    fn default() -> Hotkeys {
        Hotkeys { chords: [keys::F6, keys::F8, keys::F9, keys::ESCAPE].map(|key| Some(key.into())) }
    }
}

impl Hotkeys {
    pub fn get(&self, action: HotkeyAction) -> Option<KeyChord> {
        self.chords[action as usize]
    }

    pub fn set(&mut self, action: HotkeyAction, chord: KeyChord) {
        self.chords[action as usize] = Some(chord);
    }

    /// Leaves an action without a hotkey. The emergency stop keeps its own.
    pub fn clear(&mut self, action: HotkeyAction) {
        if action != HotkeyAction::Emergency {
            self.chords[action as usize] = None;
        }
    }

    /// The first other action that would fire on the same press.
    pub fn conflict_of(&self, action: HotkeyAction) -> Option<HotkeyAction> {
        let own = self.trigger(action)?;
        HotkeyAction::ALL.into_iter().find(|&other| {
            other != action
                && self.trigger(other).is_some_and(|trigger| {
                    trigger.key == own.key
                        && match (action, other) {
                            // The emergency stop fires whatever else is held.
                            (HotkeyAction::Emergency, _) => trigger.modifiers & own.modifiers == own.modifiers,
                            (_, HotkeyAction::Emergency) => own.modifiers & trigger.modifiers == trigger.modifiers,
                            _ => trigger.modifiers == own.modifiers,
                        }
                })
        })
    }

    pub fn have_conflicts(&self) -> bool {
        HotkeyAction::ALL.into_iter().any(|action| self.conflict_of(action).is_some())
    }

    pub(super) fn trigger(&self, action: HotkeyAction) -> Option<Trigger> {
        self.get(action).map(|chord| {
            let (key, modifiers) = split(&chord);
            Trigger { key, modifiers: modifier_mask(modifiers) }
        })
    }

    /// What captured keys mean as a hotkey: their modifiers, without a side, and the last other key. Modifiers alone
    /// stay as they are, since a hotkey fires on the very key that was pressed last.
    pub fn as_hotkey(captured: &KeyChord) -> KeyChord {
        let Some(&main) = captured.keys().iter().rfind(|key| !key.is_modifier()) else { return *captured };
        let mut keys: Vec<Key> = Vec::new();
        for modifier in captured.keys().iter().filter(|key| key.is_modifier()) {
            let either_side = [keys::CTRL, keys::SHIFT, keys::ALT, keys::WIN][modifier.modifier_group() as usize];
            if !keys.contains(&either_side) {
                keys.push(either_side);
            }
        }

        keys.push(main);
        KeyChord::new(&keys).expect("four modifiers and a key are different keys")
    }

    /// Whether the chord takes away a key that people type or edit with: every program loses a hotkey while
    /// Precisio is open. That goes for a typing key alone, and for a modifier alone.
    pub fn blocks_typing(chord: &KeyChord) -> bool {
        let (main, modifiers) = split(chord);
        main.is_modifier() || (modifiers.is_empty() && is_typing_key(main))
    }

    /// The key and the `MOD_*` flags of a chord, as `RegisterHotKey` takes them.
    pub fn registration(chord: &KeyChord) -> (Key, u32) {
        const FLAGS: [u32; 4] = [0x2, 0x4, 0x1, 0x8]; // MOD_CONTROL, MOD_SHIFT, MOD_ALT, MOD_WIN
        let (main, modifiers) = split(chord);
        let mask = modifier_mask(modifiers);
        let flags = FLAGS.iter().enumerate().filter(|(group, _)| mask & (1 << group) != 0).map(|(_, flag)| flag).sum();
        (main, flags)
    }
}

fn split(chord: &KeyChord) -> (Key, &[Key]) {
    let (main, modifiers) = chord.keys().split_last().expect("a chord has keys");
    (*main, modifiers)
}

/// A bit for each of Ctrl, Shift, Alt and Win.
pub(super) fn modifier_mask(keys: &[Key]) -> u8 {
    keys.iter().filter(|key| key.is_modifier()).fold(0, |mask, key| mask | 1 << key.modifier_group())
}

fn is_typing_key(key: Key) -> bool {
    matches!(key.0,
        0x08 | 0x09 | 0x0D | 0x1B | 0x20 // Backspace, Tab, Enter, Esc, Space
        | 0x21..=0x28 // Page Up, Page Down, End, Home, arrows
        | 0x2D | 0x2E // Insert, Delete
        | 0x30..=0x39 | 0x41..=0x5A // digits, letters
        | 0x60..=0x6F // number pad
        | 0xBA..=0xC0 | 0xDB..=0xDF | 0xE2) // punctuation
}

#[cfg(test)]
mod tests {
    use super::HotkeyAction::*;
    use super::*;
    use crate::input::keys::*;

    const LEFT_CTRL: Key = Key(0xA2);
    const RIGHT_CTRL: Key = Key(0xA3);
    const LEFT_SHIFT: Key = Key(0xA0);
    const F10: Key = Key(0x79);

    fn chord(keys: &[Key]) -> KeyChord {
        KeyChord::new(keys).unwrap()
    }

    fn with(changes: &[(HotkeyAction, &[Key])]) -> Hotkeys {
        let mut hotkeys = Hotkeys::default();
        changes.iter().for_each(|(action, keys)| hotkeys.set(*action, chord(keys)));
        hotkeys
    }

    fn conflicts(hotkeys: &Hotkeys) -> Vec<HotkeyAction> {
        HotkeyAction::ALL.into_iter().filter(|&action| hotkeys.conflict_of(action).is_some()).collect()
    }

    #[test]
    fn the_defaults_are_f6_f8_f9_and_esc_without_conflicts() {
        let hotkeys = Hotkeys::default();
        let names = HotkeyAction::ALL.map(|action| hotkeys.get(action).unwrap().to_string());
        assert_eq!(names, ["F6", "F8", "F9", "Esc"]);
        assert!(!hotkeys.have_conflicts());
    }

    #[test]
    fn every_hotkey_but_the_emergency_stop_can_be_cleared() {
        let mut hotkeys = Hotkeys::default();
        HotkeyAction::ALL.into_iter().for_each(|action| hotkeys.clear(action));
        assert_eq!(HotkeyAction::ALL.map(|action| hotkeys.get(action).is_some()), [false, false, false, true]);
    }

    #[test]
    fn hotkeys_on_the_same_press_name_each_other() {
        let hotkeys = with(&[(Record, &[F6]), (Play, &[CTRL, ESCAPE])]);
        assert_eq!(
            HotkeyAction::ALL.map(|action| hotkeys.conflict_of(action)),
            [Some(Record), Some(StartStop), Some(Emergency), Some(Play)]
        );
        assert!(hotkeys.have_conflicts());
    }

    #[test]
    fn modifiers_on_either_side_are_the_same_but_other_modifiers_are_not() {
        let sides = with(&[(StartStop, &[LEFT_CTRL, F10]), (Record, &[RIGHT_CTRL, F10])]);
        assert_eq!(conflicts(&sides), [StartStop, Record]);
        assert_eq!(conflicts(&with(&[(StartStop, &[F10]), (Record, &[CTRL, F10])])), []);
    }

    #[test]
    fn a_chord_with_fewer_modifiers_than_the_emergency_stop_does_not_conflict_with_it() {
        assert_eq!(conflicts(&with(&[(Emergency, &[CTRL, ESCAPE]), (StartStop, &[ESCAPE])])), []);
    }

    #[test]
    fn keys_that_people_type_with_block_typing_unless_a_modifier_is_held() {
        let blocking: [&[Key]; 10] = [
            &[A],
            &[Key(0x35)],
            &[Key(0x20)],
            &[ENTER],
            &[Key(0x25)],
            &[ESCAPE],
            &[Key(0xBC)],
            &[Key(0x65)],
            &[LEFT_CTRL],
            &[LEFT_CTRL, LEFT_SHIFT],
        ];
        for keys in blocking {
            assert!(Hotkeys::blocks_typing(&chord(keys)), "{keys:?}");
        }

        let harmless: [&[Key]; 5] = [&[F6], &[Key(0x13)], &[CTRL, A], &[ALT, Key(0x20)], &[LEFT_SHIFT, F6]];
        for keys in harmless {
            assert!(!Hotkeys::blocks_typing(&chord(keys)), "{keys:?}");
        }
    }

    #[test]
    fn captured_keys_become_modifiers_without_a_side_and_the_last_key() {
        for (captured, hotkey) in [
            (chord(&[CTRL, A, B]), "Ctrl+B"),
            (chord(&[F6]), "F6"),
            (chord(&[LEFT_CTRL, RIGHT_CTRL, F6]), "Ctrl+F6"),
            (chord(&[LEFT_CTRL, Key(0xA1), Key(0x5C), F6]), "Ctrl+Shift+Win+F6"),
        ] {
            assert_eq!(Hotkeys::as_hotkey(&captured).to_string(), hotkey);
        }

        let modifiers = chord(&[LEFT_CTRL, LEFT_SHIFT]);
        assert_eq!(Hotkeys::as_hotkey(&modifiers), modifiers);
    }

    #[test]
    fn registration_takes_the_modifiers_before_the_main_key() {
        assert_eq!(Hotkeys::registration(&chord(&[ESCAPE])), (ESCAPE, 0));
        assert_eq!(Hotkeys::registration(&chord(&[CTRL, ESCAPE])), (ESCAPE, 2));
        assert_eq!(Hotkeys::registration(&chord(&[Key(0xA4), SHIFT, Key(0x5C), F10])), (F10, 1 | 4 | 8));
    }
}
