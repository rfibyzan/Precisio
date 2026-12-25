use super::{Key, KeyChord, keys};

/// Builds a [`KeyChord`] from key presses for the key capture field: keys are collected while any is down, and the
/// chord is ready once they are all released. Also holds the rules of the "pick from the list" choice, for keys that
/// cannot be captured.
#[derive(Debug, Default)]
pub struct ChordBuilder {
    held: Vec<Key>,
    captured: Vec<Key>,
}

const FIXED_GROUPS: [&[Key]; 4] = [
    // Ctrl, Shift, Alt, Win
    &[Key(0x11), Key(0x10), Key(0x12), Key(0x5B)],
    // Left and right modifiers, RightWin
    &[Key(0xA2), Key(0xA3), Key(0xA0), Key(0xA1), Key(0xA4), Key(0xA5), Key(0x5C)],
    // F13 to F24
    &[
        Key(0x7C),
        Key(0x7D),
        Key(0x7E),
        Key(0x7F),
        Key(0x80),
        Key(0x81),
        Key(0x82),
        Key(0x83),
        Key(0x84),
        Key(0x85),
        Key(0x86),
        Key(0x87),
    ],
    // Pause, PrintScreen, Menu
    &[Key(0x13), Key(0x2C), Key(0x5D)],
];

impl ChordBuilder {
    pub fn new() -> ChordBuilder {
        ChordBuilder::default()
    }

    /// Keys the field cannot capture, or that few keyboards have, in the groups the list shows. The first group is
    /// the main keys of Precisio's hotkeys (the hook takes them first), then Esc and Tab, which the field leaves to
    /// the window.
    ///
    /// `hotkey_keys` is the main key of each hotkey in use.
    pub fn list_key_groups(hotkey_keys: &[Key]) -> Vec<Vec<Key>> {
        let mut first: Vec<Key> = Vec::new();
        for &key in hotkey_keys.iter().chain(&[keys::ESCAPE, keys::TAB]) {
            if !first.contains(&key) && !FIXED_GROUPS.iter().any(|group| group.contains(&key)) {
                first.push(key);
            }
        }

        let mut groups = vec![first];
        groups.extend(FIXED_GROUPS.iter().map(|group| group.to_vec()));
        groups
    }

    /// Whether a key that went down in the field is still held.
    pub fn is_capturing(&self) -> bool {
        !self.held.is_empty()
    }

    /// Tab moves the focus and Esc keeps its usual meaning, so the field never captures them.
    pub fn is_capturable(key: Key) -> bool {
        key != keys::TAB && key != keys::ESCAPE
    }

    /// Adds a key; a key already down (auto-repeat) and keys past [`KeyChord::MAX_KEYS`] are not added.
    pub fn key_down(&mut self, key: Key) {
        if self.held.contains(&key) {
            return;
        }

        self.held.push(key);
        if self.captured.len() < KeyChord::MAX_KEYS && !self.captured.contains(&key) {
            self.captured.push(key);
        }
    }

    /// The chord when this was the last key down.
    pub fn key_up(&mut self, key: Key) -> Option<KeyChord> {
        let index = self.held.iter().position(|&held| held == key)?;
        self.held.remove(index);
        if !self.held.is_empty() {
            return None;
        }

        let chord = KeyChord::new(&self.captured);
        self.captured.clear();
        chord
    }

    pub fn reset(&mut self) {
        self.held.clear();
        self.captured.clear();
    }

    /// A modifier from the list is added to the chord, or removed if it is there and not the only key. Any other key
    /// replaces the main key (the last one that is not a modifier) and keeps the modifiers. A chord that would grow
    /// past [`KeyChord::MAX_KEYS`] stays as it is.
    pub fn pick(current: &KeyChord, picked: Key) -> KeyChord {
        let mut keys = current.keys().to_vec();
        if picked.is_modifier() && keys.contains(&picked) {
            keys.retain(|&key| key != picked);
        } else if !picked.is_modifier()
            && let Some(main) = keys.iter().rposition(|key| !key.is_modifier())
        {
            keys.remove(main);
            if !keys.contains(&picked) {
                keys.insert(main, picked);
            }
        } else {
            keys.push(picked);
        }

        // Empty (its only key was removed) or too long: the chord stays.
        KeyChord::new(&keys).unwrap_or(*current)
    }
}

#[cfg(test)]
mod tests {
    use super::super::keys::*;
    use super::*;

    fn k(name: &str) -> Key {
        Key::parse(name).unwrap()
    }

    fn press(keys: &[Key]) -> ChordBuilder {
        let mut builder = ChordBuilder::new();
        keys.iter().for_each(|&key| builder.key_down(key));
        builder
    }

    fn text(chord: Option<KeyChord>) -> String {
        chord.unwrap().to_string()
    }

    #[test]
    fn ctrl_then_s_gives_ctrl_s_whichever_is_released_first() {
        for (first, last) in [(S, CTRL), (CTRL, S)] {
            let mut builder = press(&[CTRL, S]);
            assert_eq!(builder.key_up(first), None);
            assert_eq!(text(builder.key_up(last)), "Ctrl+S");
            assert!(!builder.is_capturing());
        }
    }

    #[test]
    fn shift_alone_gives_shift() {
        let mut builder = press(&[SHIFT]);
        assert!(builder.is_capturing());
        assert_eq!(text(builder.key_up(SHIFT)), "Shift");
    }

    #[test]
    fn modifiers_come_first() {
        let mut builder = press(&[S, SHIFT, CTRL]);
        builder.key_up(S);
        builder.key_up(SHIFT);
        assert_eq!(text(builder.key_up(CTRL)), "Ctrl+Shift+S");
    }

    #[test]
    fn auto_repeat_is_ignored() {
        assert_eq!(text(press(&[A, A, A]).key_up(A)), "A");
    }

    #[test]
    fn a_key_pressed_again_before_the_others_are_released_counts_once() {
        let mut builder = press(&[CTRL, S]);
        builder.key_up(S);
        builder.key_down(S);
        builder.key_up(S);
        assert_eq!(text(builder.key_up(CTRL)), "Ctrl+S");
    }

    #[test]
    fn a_sixth_key_is_ignored() {
        let six = ["A", "B", "C", "D", "E", "F"].map(k);
        let mut builder = press(&six);
        let last = six.map(|key| builder.key_up(key)).into_iter().last().unwrap();
        assert_eq!(text(last), "A+B+C+D+E");
    }

    #[test]
    fn key_up_without_key_down_gives_nothing() {
        let mut builder = ChordBuilder::new();
        assert_eq!(builder.key_up(A), None);
        assert!(!builder.is_capturing());
    }

    #[test]
    fn reset_drops_the_capture() {
        let mut builder = press(&[CTRL]);
        builder.reset();
        assert!(!builder.is_capturing());
        assert_eq!(builder.key_up(CTRL), None);
    }

    #[test]
    fn is_capturable_leaves_out_tab_and_esc() {
        for (key, capturable) in [("Tab", false), ("Esc", false), ("A", true), ("Ctrl", true), ("F1", true)] {
            assert_eq!(ChordBuilder::is_capturable(k(key)), capturable, "{key}");
        }
    }

    #[test]
    fn pick_follows_the_list_rules() {
        for (current, picked, expected) in [
            ("Ctrl+A", "F6", "Ctrl+F6"),
            ("A", "F6", "F6"),
            ("Shift", "Tab", "Shift+Tab"),
            ("D", "Win", "Win+D"),
            ("Shift+S", "Win", "Shift+Win+S"),
            ("Win+D", "Win", "D"),
            ("Shift", "Shift", "Shift"),
            ("Ctrl+Shift+Alt+Win+A", "RightCtrl", "Ctrl+Shift+Alt+Win+A"),
            ("Ctrl+A+B", "F6", "Ctrl+A+F6"),
            ("Ctrl+A+B", "A", "Ctrl+A"),
        ] {
            let chord = ChordBuilder::pick(&KeyChord::parse(current).unwrap(), k(picked));
            assert_eq!(chord.to_string(), expected, "{current} then {picked}");
        }
    }

    fn names(group: &[Key]) -> String {
        group.iter().map(|key| key.name()).collect::<Vec<_>>().join(" ")
    }

    #[test]
    fn the_list_offers_the_keys_that_cannot_be_captured() {
        let groups = ChordBuilder::list_key_groups(&[F6, F8, F9, ESCAPE]);
        assert_eq!(
            groups.iter().map(|group| names(group)).collect::<Vec<_>>(),
            [
                "F6 F8 F9 Esc Tab",
                "Ctrl Shift Alt Win",
                "LeftCtrl RightCtrl LeftShift RightShift LeftAlt RightAlt RightWin",
                "F13 F14 F15 F16 F17 F18 F19 F20 F21 F22 F23 F24",
                "Pause PrintScreen Menu",
            ]
        );
    }

    #[test]
    fn the_first_group_follows_the_hotkeys_in_use() {
        // The hook takes the main key of each hotkey before the field sees it; F6 is free once it is not one.
        let groups = ChordBuilder::list_key_groups(&[k("F10"), F9, k("LeftCtrl"), ESCAPE]);
        assert_eq!(names(&groups[0]), "F10 F9 Esc Tab");
    }
}
