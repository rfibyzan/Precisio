use std::fmt;

use super::Key;

/// One key or a combination such as Ctrl+S, pressed in [`KeyChord::keys`] order and released in reverse.
///
/// Stored in place: a recording holds hundreds of thousands of them.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
pub struct KeyChord {
    len: u8,
    /// Unused places hold `Key(0)`, so equal chords have equal bytes.
    keys: [Key; KeyChord::MAX_KEYS],
}

impl KeyChord {
    pub const MAX_KEYS: usize = 5;

    /// `None` for no keys, a key twice, or more than [`KeyChord::MAX_KEYS`].
    pub fn new(keys: &[Key]) -> Option<KeyChord> {
        if keys.is_empty() || keys.len() > Self::MAX_KEYS {
            return None;
        }

        if keys.iter().enumerate().any(|(i, key)| keys[..i].contains(key)) {
            return None;
        }

        let mut chord = KeyChord { len: keys.len() as u8, keys: [Key(0); Self::MAX_KEYS] };
        let own = &mut chord.keys[..keys.len()];
        own.copy_from_slice(keys);
        // The sort is stable, so keys of the same group keep their given order.
        own.sort_by_key(|key| key.modifier_group());
        Some(chord)
    }

    /// Parses "Ctrl + Shift + F" style text; key names ignore case.
    pub fn parse(text: &str) -> Option<KeyChord> {
        let keys: Option<Vec<Key>> = text.split('+').map(|part| Key::parse(part.trim())).collect();
        KeyChord::new(&keys?)
    }

    /// Modifiers first (Ctrl, Shift, Alt, Win); other keys keep the order they were given in.
    pub fn keys(&self) -> &[Key] {
        &self.keys[..self.len as usize]
    }
}

impl From<Key> for KeyChord {
    fn from(key: Key) -> KeyChord {
        KeyChord::new(&[key]).expect("one key is a chord")
    }
}

impl fmt::Display for KeyChord {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        for (i, key) in self.keys().iter().enumerate() {
            if i > 0 {
                f.write_str("+")?;
            }

            fmt::Display::fmt(key, f)?;
        }

        Ok(())
    }
}

impl fmt::Debug for KeyChord {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        fmt::Display::fmt(self, f)
    }
}

#[cfg(test)]
mod tests {
    use super::super::keys::*;
    use super::*;

    #[test]
    fn modifiers_come_first_in_fixed_order() {
        assert_eq!(KeyChord::new(&[S, ALT, CTRL]).unwrap().to_string(), "Ctrl+Alt+S");
    }

    #[test]
    fn parse_and_print_round_trip() {
        assert_eq!(KeyChord::parse("shift + ctrl + f").unwrap().to_string(), "Ctrl+Shift+F");
    }

    #[test]
    fn chords_compare_by_keys() {
        assert_eq!(KeyChord::new(&[CTRL, S]), KeyChord::new(&[S, CTRL]));
    }

    #[test]
    fn duplicate_empty_or_oversized_chords_are_rejected() {
        assert_eq!(KeyChord::new(&[]), None);
        assert_eq!(KeyChord::new(&[A, A]), None);
        assert_eq!(KeyChord::new(&[CTRL, SHIFT, ALT, WIN, A, F]), None);
    }

    #[test]
    fn invalid_text_does_not_parse() {
        for text in ["", "Ctrl+", "Ctrl+Hyper", "A+a"] {
            assert_eq!(KeyChord::parse(text), None, "{text}");
        }
    }
}
