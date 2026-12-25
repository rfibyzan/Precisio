use std::borrow::Cow;
use std::fmt;

/// A keyboard key, identified by its Windows virtual-key code.
///
/// Names are stable and human-readable ("Ctrl", "NumPad5", "Quote"): macro files store keys by name. A key without a
/// name of its own is called "Vk" plus at least two hex digits ("Vk7E"), so every key a recording meets survives a
/// save.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
pub struct Key(pub u16);

/// Sorted by code.
#[rustfmt::skip]
static NAMES: &[(u16, &str)] = &[
    (0x08, "Backspace"), (0x09, "Tab"), (0x0D, "Enter"), (0x10, "Shift"), (0x11, "Ctrl"), (0x12, "Alt"),
    (0x13, "Pause"), (0x14, "CapsLock"), (0x1B, "Esc"), (0x20, "Space"), (0x21, "PageUp"),
    (0x22, "PageDown"), (0x23, "End"), (0x24, "Home"), (0x25, "Left"), (0x26, "Up"), (0x27, "Right"),
    (0x28, "Down"), (0x2C, "PrintScreen"), (0x2D, "Insert"), (0x2E, "Delete"), (0x30, "0"), (0x31, "1"),
    (0x32, "2"), (0x33, "3"), (0x34, "4"), (0x35, "5"), (0x36, "6"), (0x37, "7"), (0x38, "8"), (0x39, "9"),
    (0x41, "A"), (0x42, "B"), (0x43, "C"), (0x44, "D"), (0x45, "E"), (0x46, "F"), (0x47, "G"), (0x48, "H"),
    (0x49, "I"), (0x4A, "J"), (0x4B, "K"), (0x4C, "L"), (0x4D, "M"), (0x4E, "N"), (0x4F, "O"), (0x50, "P"),
    (0x51, "Q"), (0x52, "R"), (0x53, "S"), (0x54, "T"), (0x55, "U"), (0x56, "V"), (0x57, "W"), (0x58, "X"),
    (0x59, "Y"), (0x5A, "Z"), (0x5B, "Win"), (0x5C, "RightWin"), (0x5D, "Menu"), (0x60, "NumPad0"),
    (0x61, "NumPad1"), (0x62, "NumPad2"), (0x63, "NumPad3"), (0x64, "NumPad4"), (0x65, "NumPad5"),
    (0x66, "NumPad6"), (0x67, "NumPad7"), (0x68, "NumPad8"), (0x69, "NumPad9"), (0x6A, "Multiply"),
    (0x6B, "Add"), (0x6D, "Subtract"), (0x6E, "Decimal"), (0x6F, "Divide"), (0x70, "F1"), (0x71, "F2"),
    (0x72, "F3"), (0x73, "F4"), (0x74, "F5"), (0x75, "F6"), (0x76, "F7"), (0x77, "F8"), (0x78, "F9"),
    (0x79, "F10"), (0x7A, "F11"), (0x7B, "F12"), (0x7C, "F13"), (0x7D, "F14"), (0x7E, "F15"), (0x7F, "F16"),
    (0x80, "F17"), (0x81, "F18"), (0x82, "F19"), (0x83, "F20"), (0x84, "F21"), (0x85, "F22"), (0x86, "F23"),
    (0x87, "F24"), (0x90, "NumLock"), (0x91, "ScrollLock"), (0xA0, "LeftShift"), (0xA1, "RightShift"),
    (0xA2, "LeftCtrl"), (0xA3, "RightCtrl"), (0xA4, "LeftAlt"), (0xA5, "RightAlt"), (0xBA, "Semicolon"),
    (0xBB, "Equals"), (0xBC, "Comma"), (0xBD, "Minus"), (0xBE, "Period"), (0xBF, "Slash"),
    (0xC0, "Backquote"), (0xDB, "LeftBracket"), (0xDC, "Backslash"), (0xDD, "RightBracket"),
    (0xDE, "Quote"),
];

impl Key {
    pub fn name(self) -> Cow<'static, str> {
        match NAMES.binary_search_by_key(&self.0, |&(code, _)| code) {
            Ok(index) => Cow::Borrowed(NAMES[index].1),
            Err(_) => Cow::Owned(format!("Vk{:02X}", self.0)),
        }
    }

    /// Parses a key name, ignoring case.
    pub fn parse(name: &str) -> Option<Key> {
        if let Some(&(code, _)) = NAMES.iter().find(|(_, known)| known.eq_ignore_ascii_case(name)) {
            return Some(Key(code));
        }

        // "Vk" plus 2 to 4 hex digits: every name `name` can produce, for any 16-bit code a recording may contain.
        let (prefix, digits) = name.split_at_checked(2)?;
        let hex = matches!(digits.len(), 2..=4) && digits.bytes().all(|b| b.is_ascii_hexdigit());
        if !prefix.eq_ignore_ascii_case("Vk") || !hex {
            return None;
        }

        u16::from_str_radix(digits, 16).ok().map(Key)
    }

    pub fn is_modifier(self) -> bool {
        self.modifier_group() < 4
    }

    /// Needs `KEYEVENTF_EXTENDEDKEY` when sent, or Windows takes it for its numeric-keypad twin.
    pub fn is_extended(self) -> bool {
        matches!(
            self.0,
            0x21..=0x28 | 0x2C..=0x2E | 0x5B..=0x5D | 0x6F | 0x90 | 0xA3 | 0xA5
        )
    }

    /// Order of a key in a chord: Ctrl, Shift, Alt, Win, then everything else (4).
    pub(crate) fn modifier_group(self) -> u8 {
        match self.0 {
            0x11 | 0xA2 | 0xA3 => 0,
            0x10 | 0xA0 | 0xA1 => 1,
            0x12 | 0xA4 | 0xA5 => 2,
            0x5B | 0x5C => 3,
            _ => 4,
        }
    }
}

impl fmt::Display for Key {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(&self.name())
    }
}

impl fmt::Debug for Key {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        fmt::Display::fmt(self, f)
    }
}

/// Keys referred to by name in code.
pub mod keys {
    use super::Key;

    pub const TAB: Key = Key(0x09);
    pub const ENTER: Key = Key(0x0D);
    pub const SHIFT: Key = Key(0x10);
    pub const CTRL: Key = Key(0x11);
    pub const ALT: Key = Key(0x12);
    pub const ESCAPE: Key = Key(0x1B);
    pub const A: Key = Key(0x41);
    pub const B: Key = Key(0x42);
    pub const C: Key = Key(0x43);
    pub const F: Key = Key(0x46);
    pub const S: Key = Key(0x53);
    pub const W: Key = Key(0x57);
    pub const WIN: Key = Key(0x5B);
    pub const F6: Key = Key(0x75);
    pub const F8: Key = Key(0x77);
    pub const F9: Key = Key(0x78);
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn names_parse_to_virtual_keys() {
        for (name, code) in
            [("A", 0x41), ("f", 0x46), ("F6", 0x75), ("Esc", 0x1B), ("NumPad5", 0x65), ("Quote", 0xDE), ("Vk7E", 0x7E)]
        {
            assert_eq!(Key::parse(name), Some(Key(code)), "{name}");
        }
    }

    #[test]
    fn every_virtual_key_round_trips_through_its_name() {
        for code in 0..=u16::MAX {
            assert_eq!(Key::parse(&Key(code).name()), Some(Key(code)));
        }
    }

    #[test]
    fn invalid_names_do_not_parse() {
        for name in ["", "Ctrl+", "Hyper", "Vk1", "VkZZ", "Vk+1", "Vk12345", "é", "Vé1"] {
            assert_eq!(Key::parse(name), None, "{name}");
        }
    }

    #[test]
    fn arrows_are_extended_letters_are_not() {
        assert!(Key(0x25).is_extended());
        assert!(!keys::A.is_extended());
    }

    #[test]
    fn modifiers_are_recognized() {
        assert!(keys::CTRL.is_modifier());
        assert!(Key(0xA1).is_modifier());
        assert!(!keys::F.is_modifier());
    }
}
