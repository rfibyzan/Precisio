use crate::input::Key;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum EditorCommand {
    /// Opens the "Add step" menu.
    AddStep,
    Delete,
    Duplicate,
    MoveUp,
    MoveDown,
    Undo,
    Redo,
    Save,
    /// Opens the menu of blocks to put the selection in.
    Group,
    Ungroup,
}

/// The modifiers that are down with a key.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Modifiers {
    pub ctrl: bool,
    pub shift: bool,
    pub alt: bool,
}

/// What has the keyboard focus.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ShortcutFocus {
    /// The step list, a button, or a choice.
    Other,
    /// A text field, which keeps every shortcut that edits text.
    TextField,
    /// A field that is waiting for a key, and takes any.
    KeyCapture,
}

impl EditorCommand {
    /// The command of a key with exactly these modifiers.
    pub fn of(key: Key, modifiers: Modifiers, focus: ShortcutFocus) -> Option<EditorCommand> {
        use EditorCommand::*;
        const INSERT: u16 = 0x2D;
        const DELETE: u16 = 0x2E;
        const UP: u16 = 0x26;
        const DOWN: u16 = 0x28;
        let Modifiers { ctrl, shift, alt } = modifiers;
        let command = match (key.0, ctrl, shift, alt) {
            (INSERT, false, false, false) => AddStep,
            (DELETE, false, false, false) => Delete,
            (UP, false, false, true) => MoveUp,
            (DOWN, false, false, true) => MoveDown,
            (key, true, false, false) => match u8::try_from(key).ok()? {
                b'D' => Duplicate,
                b'Z' => Undo,
                b'Y' => Redo,
                b'S' => Save,
                b'G' => Group,
                _ => return None,
            },
            (key, true, true, false) if key == u16::from(b'G') => Ungroup,
            _ => return None,
        };
        let allowed = match focus {
            ShortcutFocus::Other => true,
            ShortcutFocus::TextField => matches!(command, Save | Duplicate),
            ShortcutFocus::KeyCapture => false,
        };
        allowed.then_some(command)
    }
}

#[cfg(test)]
mod tests {
    use super::EditorCommand::*;
    use super::*;

    const NONE: Modifiers = Modifiers { ctrl: false, shift: false, alt: false };
    const CTRL: Modifiers = Modifiers { ctrl: true, ..NONE };
    const ALT: Modifiers = Modifiers { alt: true, ..NONE };
    const CTRL_SHIFT: Modifiers = Modifiers { ctrl: true, shift: true, alt: false };

    const SHORTCUTS: [(u16, Modifiers, EditorCommand); 10] = [
        (0x2D, NONE, AddStep),
        (0x2E, NONE, Delete),
        (0x44, CTRL, Duplicate),
        (0x26, ALT, MoveUp),
        (0x28, ALT, MoveDown),
        (0x5A, CTRL, Undo),
        (0x59, CTRL, Redo),
        (0x53, CTRL, Save),
        (0x47, CTRL, Group),
        (0x47, CTRL_SHIFT, Ungroup),
    ];

    #[test]
    fn every_shortcut_has_its_command() {
        for (key, modifiers, command) in SHORTCUTS {
            assert_eq!(EditorCommand::of(Key(key), modifiers, ShortcutFocus::Other), Some(command));
        }
    }

    #[test]
    fn modifiers_must_match_exactly() {
        let ctrl_alt = Modifiers { alt: true, ..CTRL };
        let shift = Modifiers { shift: true, ..NONE };
        for (key, modifiers) in
            [(0x44, NONE), (0x44, CTRL_SHIFT), (0x5A, ctrl_alt), (0x26, NONE), (0x2E, shift), (0x2D, CTRL)]
        {
            assert_eq!(EditorCommand::of(Key(key), modifiers, ShortcutFocus::Other), None, "{key:#x} {modifiers:?}");
        }
    }

    #[test]
    fn a_text_field_keeps_the_shortcuts_that_edit_text() {
        for (key, modifiers, command) in SHORTCUTS {
            let found = EditorCommand::of(Key(key), modifiers, ShortcutFocus::TextField);
            assert_eq!(found, matches!(command, Save | Duplicate).then_some(command));
        }
    }

    #[test]
    fn a_field_waiting_for_a_key_takes_them_all() {
        for (key, modifiers, _) in SHORTCUTS {
            assert_eq!(EditorCommand::of(Key(key), modifiers, ShortcutFocus::KeyCapture), None);
        }
    }
}
