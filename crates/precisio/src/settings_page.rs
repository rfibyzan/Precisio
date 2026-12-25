//! Settings, in place of the tabs. Nothing that is changed here applies before it is saved.

use std::cell::Cell;
use std::ptr::null_mut;

use precisio_core::hotkeys::{HotkeyAction, Hotkeys};
use precisio_core::input::{Key, KeyChord};
use precisio_core::settings::{Settings, Theme};
use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{MOD_NOREPEAT, RegisterHotKey, UnregisterHotKey};

use crate::action::{Action, SettingsAction};
use crate::strings;
use crate::ui::{Button, Canvas, HotkeyField, Look, Rect, Surface, Tone, Type, Ui, ui, win};

/// Where the bar with the buttons begins. It takes the place of the status bar, and is taller.
pub const FOOT: f32 = 468.0;

const LEFT: f32 = 24.0;
const RIGHT: f32 = 476.0;
const RIGHT_WIDTH: f32 = 260.0;

const FIELDS_TOP: f32 = 104.0;
const ROW: f32 = 54.0;
const FIELD_HEIGHT: f32 = 38.0;

/// For trying whether a hotkey is free.
const PROBE_ID: i32 = 0xBFFE;

/// What can be set here.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Choice {
    pub theme: Theme,
    pub always_on_top: bool,
    pub minimize_to_tray: bool,
    pub hotkeys: Hotkeys,
}

impl From<&Settings> for Choice {
    fn from(settings: &Settings) -> Choice {
        Choice {
            theme: settings.theme,
            always_on_top: settings.always_on_top,
            minimize_to_tray: settings.minimize_to_tray,
            hotkeys: settings.hotkeys,
        }
    }
}

pub struct SettingsPage {
    fields: [&'static HotkeyField; HotkeyAction::ALL.len()],
    themes: [&'static Button; 3],
    always_on_top: &'static Button,
    minimize_to_tray: &'static Button,
    restore: &'static Button,
    cancel: &'static Button,
    save: &'static Button,
    choice: Cell<Choice>,
    /// Whether another program registered the hotkey of each action.
    shared: Cell<[bool; HotkeyAction::ALL.len()]>,
    is_open: Cell<bool>,
}

impl SettingsPage {
    pub fn new(ui: &Ui) -> SettingsPage {
        let does = Action::InSettings;
        let mut y = FIELDS_TOP - ROW;
        let fields = HotkeyAction::ALL.map(|action| {
            y += ROW;
            let clears = action != HotkeyAction::Emergency;
            let clear = clears.then_some(does(SettingsAction::ClearHotkey(action)));
            ui.hotkey_field(action, clear, strings::hotkey(action), Rect::new(224.0, y, 204.0, FIELD_HEIGHT))
        });

        let width = (RIGHT_WIDTH - 16.0) / 3.0;
        let mut x = RIGHT - width - 8.0;
        let themes = ui.choices(
            Surface::Pane,
            [Theme::Windows, Theme::Light, Theme::Dark].map(|theme| {
                x += width + 8.0;
                let rect = Rect::new(x, 100.0, width, 84.0);
                (does(SettingsAction::Theme(theme)), Look::Theme(theme), rect, strings::theme(theme))
            }),
        );
        themes.iter().for_each(|button| button.set_name_of_choice(strings::THEME));

        let switch = |action, y: f32, name| {
            ui.button(does(action), Look::Switch, Rect::new(RIGHT, y, RIGHT_WIDTH, 32.0), Surface::Pane, name)
        };
        let button = |action, look, x: f32, width: f32, name| {
            ui.button(does(action), look, Rect::new(x, FOOT + 14.0, width, 36.0), Surface::Pane, name)
        };
        let plain = Look::Plain { icon: None, key: None };
        SettingsPage {
            fields,
            themes,
            always_on_top: switch(SettingsAction::AlwaysOnTop, 238.0, strings::ALWAYS_ON_TOP),
            minimize_to_tray: switch(SettingsAction::MinimizeToTray, 278.0, strings::MINIMIZE_TO_TRAY),
            restore: button(SettingsAction::RestoreDefaults, plain, LEFT, 140.0, strings::RESTORE_DEFAULTS),
            cancel: button(SettingsAction::Cancel, plain, 560.0, 84.0, strings::CANCEL),
            save: button(SettingsAction::Save, Look::Primary, 652.0, 84.0, strings::SAVE),
            choice: Cell::new(Choice::from(&Settings::default())),
            shared: Cell::default(),
            is_open: Cell::new(false),
        }
    }

    pub fn is_open(&self) -> bool {
        self.is_open.get()
    }

    /// What is chosen now, saved or not.
    pub fn choice(&self) -> Choice {
        self.choice.get()
    }

    pub fn open(&self, now: Choice) {
        self.set_choice(now);
        self.is_open.set(true);
        self.show(true);
        win::focus(self.fields[0].hwnd);
    }

    pub fn close(&self) {
        self.is_open.set(false);
        self.show(false);
    }

    fn show(&self, visible: bool) {
        self.fields.iter().for_each(|field| field.show(visible));
        let others = [self.always_on_top, self.minimize_to_tray, self.restore, self.cancel, self.save];
        self.themes.iter().chain(&others).for_each(|button| button.show(visible));
    }

    /// Shows a choice that was not made with the controls themselves.
    fn set_choice(&self, choice: Choice) {
        self.choice.set(choice);
        self.fields.iter().for_each(|field| field.set_chord(choice.hotkeys.get(field.action)));
        self.show_choice();
        self.check_hotkeys();
    }

    fn show_choice(&self) {
        let choice = self.choice.get();
        for button in self.themes {
            button.check(button.action == Action::InSettings(SettingsAction::Theme(choice.theme)));
        }

        self.always_on_top.check(choice.always_on_top);
        self.minimize_to_tray.check(choice.minimize_to_tray);
    }

    /// Does what a button of the page stands for, except for leaving it.
    pub fn run(&self, action: SettingsAction) {
        let mut choice = self.choice.get();
        match action {
            SettingsAction::Theme(theme) => choice.theme = theme,
            SettingsAction::AlwaysOnTop => choice.always_on_top = !choice.always_on_top,
            SettingsAction::MinimizeToTray => choice.minimize_to_tray = !choice.minimize_to_tray,
            SettingsAction::ClearHotkey(action) => return self.fields[action as usize].clear(),
            SettingsAction::RestoreDefaults => return self.set_choice(Choice::from(&Settings::default())),
            SettingsAction::Cancel | SettingsAction::Save => return,
        }

        self.choice.set(choice);
        self.show_choice();
    }

    // ----- Hotkeys

    pub fn hotkey_chosen(&self, field: &HotkeyField) {
        let mut choice = self.choice.get();
        match field.chord() {
            Some(chord) => choice.hotkeys.set(field.action, chord),
            None => choice.hotkeys.clear(field.action),
        }

        self.choice.set(choice);
        self.check_hotkeys();
    }

    /// Two actions on one press cannot be saved. Everything else about a hotkey is only worth knowing.
    fn check_hotkeys(&self) {
        let hotkeys = self.choice.get().hotkeys;
        self.shared.set(
            HotkeyAction::ALL
                .map(|action| hotkeys.get(action).is_some_and(|chord| is_taken_elsewhere(ui().window, &chord))),
        );
        self.fields.iter().for_each(|field| field.set_remark(self.remark(field.action)));
        self.save.enable(self.can_save());
        ui().repaint(Rect::new(0.0, FIELDS_TOP, 224.0, ROW * self.fields.len() as f32));
    }

    fn remark(&self, action: HotkeyAction) -> Option<(Tone, String)> {
        remark(&self.choice.get().hotkeys, action, self.shared.get()[action as usize])
    }

    pub fn can_save(&self) -> bool {
        !self.choice.get().hotkeys.have_conflicts()
    }

    /// A key from the hook, for the field that waits for one.
    pub fn key(&self, key: Key, down: bool) {
        if let Some(field) = self.fields.iter().find(|field| field.is_listening()) {
            field.key(key, down);
        }
    }

    /// A click anywhere but on the field that waits ends its waiting, also where the click moves no focus.
    pub fn clicked(&self, hwnd: HWND) {
        self.fields.iter().filter(|field| field.hwnd != hwnd).for_each(|field| field.cancel());
    }

    // ----- Drawing

    pub fn draw(&self, c: &Canvas) {
        let p = ui().palette();
        c.text_at(strings::HOTKEYS, LEFT, 80.0, Type::HEADING, p.ink);
        for (i, action) in HotkeyAction::ALL.into_iter().enumerate() {
            let middle = FIELDS_TOP + ROW * i as f32 + FIELD_HEIGHT / 2.0;
            let name = strings::hotkey(action);
            let Some((tone, text)) = self.remark(action) else {
                c.text_at(name, LEFT, middle, Type::BODY, p.ink);
                continue;
            };
            c.text_at(name, LEFT, middle - 9.0, Type::BODY, p.ink);
            let ink = if tone == Tone::Error { p.red } else { p.warning };
            c.text_at(&text, LEFT, middle + 9.0, Type::TINY, ink);
        }

        let help = Rect::new(LEFT, FIELDS_TOP + ROW * HotkeyAction::ALL.len() as f32 + 6.0, 404.0, 60.0);
        c.paragraph(strings::HOTKEY_HELP, help, Type::SMALL, p.muted);

        c.text_at(strings::THEME, RIGHT, 80.0, Type::HEADING, p.ink);
        c.text_at(strings::WINDOW, RIGHT, 220.0, Type::HEADING, p.ink);
    }
}

/// What to say about the hotkey of an action. `shared` tells whether another program registered it.
fn remark(hotkeys: &Hotkeys, action: HotkeyAction, shared: bool) -> Option<(Tone, String)> {
    let chord = hotkeys.get(action)?;
    if let Some(other) = hotkeys.conflict_of(action) {
        return Some((Tone::Error, strings::same_hotkey(other)));
    }

    // The emergency stop only takes its key while something runs, so it never gets in the way of typing.
    let blocks_typing = action != HotkeyAction::Emergency && Hotkeys::blocks_typing(&chord);
    let warning = if blocks_typing { strings::BLOCKS_TYPING } else { strings::SHARED_HOTKEY };
    (blocks_typing || shared).then(|| (Tone::Warning, warning.to_string()))
}

/// Whether another program, or Windows, registered this hotkey. Trying to register it is the only way to find out.
/// Modifiers alone cannot be registered, so nobody has them.
pub fn is_taken_elsewhere(window: HWND, chord: &KeyChord) -> bool {
    let (Key(key), modifiers) = Hotkeys::registration(chord);
    if Key(key).is_modifier() {
        return false;
    }

    debug_assert_ne!(window, null_mut(), "without a window, the thread would get the hotkey");
    // SAFETY: a window of ours; what is registered is given back at once.
    unsafe {
        let is_free = RegisterHotKey(window, PROBE_ID, modifiers | MOD_NOREPEAT, key.into()) != 0;
        UnregisterHotKey(window, PROBE_ID);
        !is_free
    }
}

#[cfg(test)]
mod tests {
    use precisio_core::input::keys;

    use super::*;

    fn with(action: HotkeyAction, key: Key) -> Hotkeys {
        let mut hotkeys = Hotkeys::default();
        hotkeys.set(action, key.into());
        hotkeys
    }

    #[test]
    fn a_good_hotkey_needs_no_remark() {
        for action in HotkeyAction::ALL {
            assert_eq!(remark(&Hotkeys::default(), action, false), None);
        }
    }

    #[test]
    fn a_cleared_hotkey_needs_no_remark() {
        let mut hotkeys = Hotkeys::default();
        hotkeys.clear(HotkeyAction::Play);
        assert_eq!(remark(&hotkeys, HotkeyAction::Play, false), None);
    }

    #[test]
    fn the_same_key_twice_is_a_mistake_of_both() {
        let hotkeys = with(HotkeyAction::Play, keys::F6);
        let same = |name: &str| Some((Tone::Error, format!("Same as {name}")));
        assert_eq!(remark(&hotkeys, HotkeyAction::Play, true), same("Start/stop"));
        assert_eq!(remark(&hotkeys, HotkeyAction::StartStop, true), same("Play macro"));
    }

    #[test]
    fn a_key_for_typing_is_a_warning_except_for_the_emergency_stop() {
        let warning = |action| remark(&with(action, keys::A), action, false).map(|(tone, _)| tone);
        assert_eq!(warning(HotkeyAction::Record), Some(Tone::Warning));
        assert_eq!(warning(HotkeyAction::Emergency), None);
    }

    #[test]
    fn a_hotkey_of_another_program_is_a_warning() {
        let hotkeys = Hotkeys::default();
        let expected = Some((Tone::Warning, strings::SHARED_HOTKEY.to_string()));
        assert_eq!(remark(&hotkeys, HotkeyAction::Emergency, true), expected);
    }
}
