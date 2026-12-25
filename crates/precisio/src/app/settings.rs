//! The window's part in Settings, and in the tray.

use precisio_core::hotkeys::HotkeyAction;
use precisio_core::recording::RecordingCut;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::{App, run_keys};
use crate::settings_page::Choice;
use crate::tray::{self, Event};
use crate::ui::win;
use crate::{storage, strings};

impl App {
    /// Shows Settings in place of the tabs. Like a dialog, it keeps the hotkeys from starting anything.
    pub(super) fn open_settings(&self) {
        if self.is_running() {
            return;
        }

        self.apply_typed();
        self.clear_message();
        self.clicker.show(false);
        self.page.show(false);
        self.title.show_settings(true);
        self.settings_page.open(Choice::from(&*self.settings.borrow()));
        self.ui.repaint_all();
    }

    /// Goes back to the tab from before, without what was changed.
    pub(super) fn close_settings(&self) {
        self.settings_page.close();
        self.title.show_settings(false);
        let tab = self.settings.borrow().tab;
        self.show_tab(tab);
        win::focus(self.title.settings.hwnd);
    }

    pub(super) fn save_settings(&self) {
        let choice = self.settings_page.choice();
        self.close_settings();
        let had_hotkeys = {
            let mut settings = self.settings.borrow_mut();
            settings.theme = choice.theme;
            settings.minimize_to_tray = choice.minimize_to_tray;
            std::mem::replace(&mut settings.hotkeys, choice.hotkeys)
        };
        self.apply_theme();
        self.pin(choice.always_on_top);
        self.title.set_minimizes_to_tray(choice.minimize_to_tray);
        if choice.hotkeys != had_hotkeys {
            self.hotkeys.set_hotkeys(choice.hotkeys);
            self.clicker.set_hotkey(choice.hotkeys.get(HotkeyAction::StartStop));
            self.page.set_keys(run_keys(&choice.hotkeys));
            self.warn_about_shared_hotkeys(&choice.hotkeys);
            self.repaint_status(); // It names the emergency stop.
        }

        if let Err(error) = self.save() {
            let text = strings::settings_not_saved(&storage::path().display().to_string(), &strings::reason(&error));
            self.tell(strings::SETTINGS_NOT_SAVED, &text);
        }
    }

    // ----- The tray

    /// Trades the button on the taskbar of a minimized window for the icon in the tray. Where the taskbar does not
    /// take the icon, the window stays minimized: Precisio is never out of sight.
    pub(super) fn hide(&self) {
        // SAFETY: a window of ours.
        unsafe {
            if IsIconic(self.window) != 0 && win::is_visible(self.window) && self.tray.show() {
                ShowWindow(self.window, SW_HIDE);
            }
        }
    }

    /// Shows the window again if it is in the tray. Bringing it to the front is for what the user just did there.
    pub(super) fn reveal(&self, to_front: bool) {
        // SAFETY: a window of ours.
        unsafe {
            if to_front {
                if IsIconic(self.window) != 0 || !win::is_visible(self.window) {
                    ShowWindow(self.window, SW_RESTORE);
                }

                SetForegroundWindow(self.window);
            } else if !win::is_visible(self.window) {
                ShowWindow(self.window, SW_SHOWNOACTIVATE);
            }
        }
    }

    pub(super) fn tray_told(&self, event: Option<Event>) {
        match event {
            Some(Event::Opened) => self.reveal(true),
            Some(Event::Menu(x, y)) if !self.is_blocked() => self.open_tray_menu(x, y),
            _ => {}
        }
    }

    fn open_tray_menu(&self, x: i32, y: i32) {
        let is_recording = self.recording.borrow().is_some();
        let stop = if is_recording { strings::STOP_RECORDING } else { strings::STOP };
        let stop = self.is_running().then_some(stop);
        match self.modal(|| self.tray.choose(x, y, stop)) {
            Some(tray::Choice::Show) => self.reveal(true),
            // The clicks on the icon and on the menu were recorded as well.
            Some(tray::Choice::Stop) if is_recording => self.stop_recording(RecordingCut::MenuOpen),
            Some(tray::Choice::Stop) => self.hotkey(HotkeyAction::Emergency),
            Some(tray::Choice::Exit) => {
                self.stop_recording(RecordingCut::MenuOpen);
                win::post(self.window, WM_CLOSE, 0, 0);
            }
            None => {}
        }
    }

    /// The taskbar started again, without the icon.
    pub(super) fn taskbar_started(&self) {
        if !self.tray.restore() {
            // SAFETY: a window of ours.
            unsafe { ShowWindow(self.window, SW_SHOWMINNOACTIVE) };
        }
    }
}
