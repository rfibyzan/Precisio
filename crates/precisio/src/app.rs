//! The one window: it holds every page, and passes messages between them, the hotkeys and the runs.

use std::cell::{Cell, RefCell};
use std::ptr::null_mut;
use std::sync::Arc;

use precisio_core::clicking::RepeatMode;
use precisio_core::hotkeys::{HotkeyAction, HotkeyControl, HotkeyFilter, Hotkeys, KeyDecision};
use precisio_core::input::{Direction, InputRejected, Key, KeyChord, ScreenPoint};
use precisio_core::macros::Repeat;
use precisio_core::recording::{RecordedEvent, RecordedInput, RecordingCut};
use precisio_core::settings::{Settings, Tab, Theme};
use precisio_core::text;
use precisio_core::time::Time;
use precisio_win32::{KeyboardHook, is_key_down};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, RECT, WPARAM};
use windows_sys::Win32::Graphics::Dwm::{DWMWA_USE_IMMERSIVE_DARK_MODE, DwmSetWindowAttribute};
use windows_sys::Win32::Graphics::Gdi::{BeginPaint, EndPaint, MONITOR_DEFAULTTONULL, MonitorFromPoint, PAINTSTRUCT};
use windows_sys::Win32::UI::Controls::DRAWITEMSTRUCT;
use windows_sys::Win32::UI::HiDpi::{AdjustWindowRectExForDpi, GetDpiForWindow};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{MOD_NOREPEAT, RegisterHotKey, UnregisterHotKey};
use windows_sys::Win32::UI::WindowsAndMessaging::*;
use windows_sys::core::BOOL;

use crate::action::{Action, FieldRole, SettingsAction};
use crate::clicker_page::ClickerPage;
use crate::macro_page::{Busy, MacroPage, RunKeys};
use crate::session::{ClickerRun, KeyTap, MacroRun, Recording};
use crate::settings_page::{self, SettingsPage, is_taken_elsewhere};
use crate::title_bar::{self, TitleBar};
use crate::tray::{self, Tray};
use crate::ui::{
    ANIMATION_TIMER, Align, Button, Canvas, Cap, CapSize, Field, HOTKEY_CHOSEN, HOTKEY_LISTENING, HotkeyField, Icon,
    KEYS_CHOSEN, Rect, Type, Ui, draw_cap, menu, palette_of, win,
};
use crate::{picker, storage, strings};

mod macros;
mod settings;

const CLASS: &str = "Precisio.Main";
const STYLE: WINDOW_STYLE = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN;

const WIDTH: f32 = 760.0;
const HEIGHT: f32 = 532.0;
/// Where the settings on the right begin.
const PANE: f32 = 452.0;
const STATUS: f32 = 496.0;

const RUN_ENDED: u32 = WM_APP + 1;
const HOTKEY: u32 = WM_APP + 2;
const PICKED: u32 = WM_APP + 3;
/// A key for the hotkey field that waits for one.
const CAPTURED: u32 = WM_APP + 4;
/// The window was minimized, and is to go into the tray.
const HIDE: u32 = WM_APP + 5;
const TRAY: u32 = WM_APP + 6;

const PROGRESS_TIMER: usize = 2;
const PROGRESS_MS: u32 = 200;

/// The emergency key is registered with every combination of modifiers; the id is this plus their flags.
const EMERGENCY_ID: i32 = 0x10;
const EMERGENCY_IDS: u32 = 16;

struct Message {
    text: String,
    is_error: bool,
}

/// What a point is being picked on the screen for.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Picking {
    ForClicker,
    ForStep,
}

pub struct App {
    window: HWND,
    ui: &'static Ui,
    title: TitleBar,
    clicker: ClickerPage,
    page: MacroPage,
    settings_page: SettingsPage,
    tray: Tray,
    /// As saved, except for what is in the fields and the choices of a page.
    settings: RefCell<Settings>,
    hotkeys: Arc<HotkeyControl>,
    /// `None` where Windows did not allow it: then only the buttons work.
    keyboard: Option<KeyboardHook>,
    /// Takes the keys that no hotkey took, while recording.
    keys: KeyTap,
    // At most one of these three goes on.
    run: RefCell<Option<ClickerRun>>,
    playing: RefCell<Option<MacroRun>>,
    recording: RefCell<Option<Recording>>,
    /// The clicks of the last run and the time they took.
    last_run: Cell<Option<(u32, Time)>>,
    /// The whole passes of the last playback and the time they took.
    last_play: Cell<Option<(u32, Time)>>,
    /// Shows in place of the status until something changes.
    message: RefCell<Option<Message>>,
    /// How many dialogs are open. They keep the messages going, so a hotkey would act behind them.
    dialogs: Cell<u32>,
    picking: Cell<Picking>,
    /// What had the focus when another window came to the front.
    last_focus: Cell<HWND>,
}

thread_local!(static APP: Cell<Option<&'static App>> = const { Cell::new(None) });

impl App {
    pub fn open() -> &'static App {
        let settings = storage::load();
        win::register_class(CLASS, IDC_ARROW, Some(procedure));
        let window = win::create_window(CLASS, strings::APP, STYLE);
        // SAFETY: a window of ours.
        let scale = unsafe { GetDpiForWindow(window) } as f32 / 96.0;
        let ui = Ui::install(window, scale, palette_of(settings.theme));
        let hotkeys = Arc::new(HotkeyControl::new(settings.hotkeys));
        let title = TitleBar::new(ui, WIDTH);
        let clicker = ClickerPage::new(ui, &settings.auto_clicker, settings.hotkeys.get(HotkeyAction::StartStop));
        let page = MacroPage::new(ui, &settings.playback, run_keys(&settings.hotkeys));
        let settings_page = SettingsPage::new(ui);
        let keys = KeyTap::default();
        let app: &'static App = Box::leak(Box::new(App {
            window,
            ui,
            title,
            clicker,
            page,
            settings_page,
            tray: Tray::new(window, TRAY),
            keyboard: watch_keyboard(window, hotkeys.clone(), keys.clone()).ok(),
            keys,
            hotkeys,
            settings: RefCell::new(settings),
            run: RefCell::new(None),
            playing: RefCell::new(None),
            recording: RefCell::new(None),
            last_run: Cell::new(None),
            last_play: Cell::new(None),
            message: RefCell::new(None),
            dialogs: Cell::new(0),
            picking: Cell::new(Picking::ForClicker),
            last_focus: Cell::new(null_mut()),
        }));
        APP.set(Some(app));
        app.start();
        app
    }

    fn start(&self) {
        let settings = self.settings.borrow().clone();
        self.color_frame();
        self.ui.hide_focus();
        self.ui.place_all();
        self.clicker.place();
        self.page.place();
        self.page.document_replaced();
        self.clicker.choose(Action::ClickWith(settings.auto_clicker.button));
        self.show_tab(settings.tab);
        let (width, height) = self.size();
        // SAFETY: a window of ours. The frame is computed again, now without the caption.
        unsafe {
            let flags = SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED;
            SetWindowPos(self.window, null_mut(), 0, 0, width, height, flags);
        }
        self.restore_position(settings.position);
        self.pin(settings.always_on_top);
        self.title.set_minimizes_to_tray(settings.minimize_to_tray);
        self.warn_about_shared_hotkeys(&settings.hotkeys);
        // SAFETY: as above.
        unsafe { ShowWindow(self.window, SW_SHOWNORMAL) };
    }

    // ----- The window

    /// The size of the whole window around its content, at the scale of its monitor.
    fn size(&self) -> (i32, i32) {
        let mut rect = Rect::new(0.0, 0.0, WIDTH, HEIGHT).physical(self.ui.scale());
        // SAFETY: `rect` is ours.
        unsafe { AdjustWindowRectExForDpi(&mut rect, STYLE, 0, 0, (self.ui.scale() * 96.0).round() as u32) };
        // What is above the content is the caption, which is part of the content.
        (rect.right - rect.left, rect.bottom)
    }

    /// Goes back to where the window was, if the middle of its title bar is on a monitor there.
    fn restore_position(&self, position: Option<ScreenPoint>) {
        let Some(at) = position else { return };
        let scale = self.ui.scale();
        let middle = POINT {
            x: at.x.saturating_add((WIDTH / 2.0 * scale) as i32),
            y: at.y.saturating_add((title_bar::HEIGHT / 2.0 * scale) as i32),
        };
        // SAFETY: a window of ours.
        unsafe {
            if !MonitorFromPoint(middle, MONITOR_DEFAULTTONULL).is_null() {
                let flags = SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE;
                SetWindowPos(self.window, null_mut(), at.x, at.y, 0, 0, flags);
            }
        }
    }

    fn remember_position(&self) {
        let mut rect = RECT::default();
        // SAFETY: a window of ours, and `rect` is ours.
        unsafe {
            if IsIconic(self.window) == 0 && IsWindowVisible(self.window) != 0 {
                GetWindowRect(self.window, &mut rect);
                self.settings.borrow_mut().position = Some(ScreenPoint::new(rect.left, rect.top));
            }
        }
    }

    fn pin(&self, on_top: bool) {
        self.settings.borrow_mut().always_on_top = on_top;
        self.title.set_pinned(on_top);
        let place = if on_top { HWND_TOPMOST } else { HWND_NOTOPMOST };
        // SAFETY: a window of ours.
        unsafe { SetWindowPos(self.window, place, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE) };
    }

    /// Lets the frame that Windows draws follow the theme.
    fn color_frame(&self) {
        let dark = BOOL::from(self.ui.palette().dark);
        // SAFETY: the size goes with the value.
        unsafe {
            let attribute = DWMWA_USE_IMMERSIVE_DARK_MODE as u32;
            DwmSetWindowAttribute(self.window, attribute, (&raw const dark).cast(), size_of::<BOOL>() as u32);
        }
    }

    fn apply_theme(&self) {
        let theme = self.settings.borrow().theme;
        self.ui.set_palette(palette_of(theme));
        self.color_frame();
    }

    fn save(&self) -> std::io::Result<()> {
        self.remember_position();
        let mut settings = self.settings.borrow_mut();
        settings.auto_clicker = self.clicker.form();
        settings.playback = self.page.playback();
        storage::save(&settings)
    }

    fn close(&self) {
        // A dialog is open: it has to be answered first.
        if self.is_blocked() {
            return;
        }

        if self.settings_page.is_open() {
            self.close_settings();
        }

        // Nothing goes on behind the question about unsaved changes, and a recording is part of what it asks about.
        self.stop_recording(RecordingCut::WindowClose);
        let _ = self.end_run();
        self.apply_typed();
        // The question has to be seen.
        // SAFETY: a window of ours.
        if self.page.document.borrow().is_dirty() && unsafe { IsIconic(self.window) } != 0 {
            self.reveal(true);
        }

        if !self.may_drop_macro() {
            return;
        }

        // Nobody is left to tell, and the next start works without it.
        let _ = self.save();
        // SAFETY: a window of ours.
        unsafe { DestroyWindow(self.window) };
    }

    // ----- Pages

    fn show_tab(&self, tab: Tab) {
        self.apply_typed();
        self.settings.borrow_mut().tab = tab;
        self.title.choose(tab);
        self.clicker.show(tab == Tab::AutoClicker);
        self.page.show(tab == Tab::Macro);
        self.clear_message();
        self.ui.repaint_all();
    }

    /// A hotkey works on any tab, but what it does and what is wrong with it must be in view.
    fn go_to_tab(&self, tab: Tab) {
        if self.settings.borrow().tab != tab {
            self.show_tab(tab);
        }
    }

    /// Whether something goes on: only one thing at a time does.
    fn is_running(&self) -> bool {
        self.run.borrow().is_some() || self.playing.borrow().is_some() || self.recording.borrow().is_some()
    }

    /// Whether something waits for an answer first.
    fn is_blocked(&self) -> bool {
        self.dialogs.get() > 0 || menu::is_open()
    }

    /// Gives the focus back to what had it, when the window comes to the front again.
    fn restore_focus(&self) -> bool {
        let last = self.last_focus.get();
        if !last.is_null() && win::is_visible(last) && win::is_enabled(last) {
            win::focus(last);
            return true;
        }

        if self.is_macro_tab() {
            self.page.focus_list();
        }

        self.is_macro_tab()
    }

    // ----- What the user does

    pub fn run(&self, action: Action) {
        match action {
            Action::ShowTab(tab) => self.show_tab(tab),
            Action::Settings if self.settings_page.is_open() => self.close_settings(),
            Action::Settings => self.open_settings(),
            Action::InSettings(SettingsAction::Cancel) => self.close_settings(),
            Action::InSettings(SettingsAction::Save) => self.save_settings(),
            Action::InSettings(action) => self.settings_page.run(action),
            Action::Pin => {
                let on_top = !self.settings.borrow().always_on_top;
                self.pin(on_top);
                let _ = self.save();
            }
            // SAFETY: a window of ours.
            Action::Minimize => unsafe {
                ShowWindow(self.window, SW_MINIMIZE);
            },
            Action::Close => win::post(self.window, WM_CLOSE, 0, 0),
            Action::StartStop => self.start_or_stop(),
            Action::ClickWith(_) | Action::ClickType(_) | Action::ClickRepeat(_) | Action::ClickPosition(_) => {
                self.clear_message();
                self.clicker.choose(action);
            }
            Action::PickClickPosition => self.pick(Picking::ForClicker),
            _ => self.run_macro_action(action),
        }
    }

    fn pick(&self, picking: Picking) {
        self.picking.set(picking);
        self.dialogs.set(self.dialogs.get() + 1);
        picker::open(self.window, PICKED);
    }

    fn picked(&self, point: Option<ScreenPoint>) {
        self.dialogs.set(self.dialogs.get() - 1);
        // SAFETY: a window of ours.
        unsafe { SetForegroundWindow(self.window) };
        match self.picking.get() {
            Picking::ForClicker => {
                if let Some(point) = point {
                    self.clicker.set_point(point);
                    self.clear_message();
                }

                self.clicker.focus_pick();
            }
            Picking::ForStep => {
                self.after_step_change(point.is_some_and(|point| self.page.panel.set_point(point)));
                self.page.panel.focus_pick();
            }
        }
    }

    /// Enter: presses the button that has the focus, or the main one of the page.
    fn press_enter(&self) {
        match self.ui.button_with(win::focused()) {
            Some(button) if !button.is_choice() => win::click(button.hwnd),
            _ if self.settings_page.is_open() => {
                if self.settings_page.can_save() {
                    self.save_settings();
                }
            }
            _ if self.is_macro_tab() => self.apply_typed(),
            _ if !self.is_running() => self.start_or_stop(),
            _ => {}
        }
    }

    fn hotkey(&self, action: HotkeyAction) {
        match action {
            HotkeyAction::Emergency => {
                if let Some(run) = &*self.run.borrow() {
                    run.stop();
                }

                if let Some(run) = &*self.playing.borrow() {
                    run.stop();
                }
            }
            // Settings is a dialog, too, although it is in the window.
            _ if self.is_blocked() || self.settings_page.is_open() => {}
            HotkeyAction::StartStop => self.start_or_stop(),
            HotkeyAction::Record => self.record_or_stop(RecordingCut::None),
            HotkeyAction::Play => self.play_or_stop(),
        }
    }

    // ----- Runs

    fn start_or_stop(&self) {
        if let Some(run) = &*self.run.borrow() {
            run.stop();
            return;
        }

        if self.is_running() {
            return;
        }

        self.go_to_tab(Tab::AutoClicker);
        match self.clicker.read() {
            Ok(settings) => match ClickerRun::start(settings, self.window, RUN_ENDED) {
                Ok(run) => {
                    self.run.replace(Some(run));
                    self.run_began(true);
                }
                Err(error) => self.show_message(strings::reason(&error), true),
            },
            Err(mistake) => self.show_message(mistake, true),
        }
    }

    fn run_began(&self, sends_input: bool) {
        self.message.replace(None);
        if sends_input {
            self.hotkeys.arm(true);
            self.register_emergency(true);
        }

        // SAFETY: the window handles the timer.
        unsafe { SetTimer(self.window, PROGRESS_TIMER, PROGRESS_MS, None) };
        self.show_running();
    }

    fn run_ended(&self) {
        if self.end_run().is_err() {
            self.tell(strings::INPUT_BLOCKED, strings::INPUT_BLOCKED_WHY);
        }
    }

    /// Stops the clicker or the macro, if one of them runs, and waits for it.
    fn end_run(&self) -> Result<(), InputRejected> {
        let result = if let Some(run) = self.run.take() {
            self.last_run.set(Some((run.clicks(), run.elapsed())));
            run.finish()
        } else if let Some(run) = self.playing.take() {
            let time = run.elapsed();
            run.finish().map(|passes| self.last_play.set(Some((passes, time))))
        } else {
            return Ok(());
        };
        self.stop_timer();
        self.hotkeys.arm(false);
        self.register_emergency(false);
        self.show_running();
        result
    }

    fn stop_timer(&self) {
        // SAFETY: the timer of a run or a recording.
        unsafe { KillTimer(self.window, PROGRESS_TIMER) };
    }

    /// Lets every part of the window follow what goes on, or that nothing does.
    fn show_running(&self) {
        let running = self.is_running();
        self.title.enable_tabs(!running);
        self.title.settings.enable(!running);
        let clicks = self.run.borrow().is_some();
        self.clicker.set_running(clicks, self.hotkeys.hotkeys().get(HotkeyAction::StartStop));
        let busy = if self.playing.borrow().is_some() {
            Busy::Playing
        } else if self.recording.borrow().is_some() {
            Busy::Recording
        } else {
            Busy::No
        };
        self.page.set_busy(busy);
        self.tray.set_status(match busy {
            Busy::Playing => tray::Status::Playing,
            Busy::Recording => tray::Status::Recording,
            Busy::No if clicks => tray::Status::Clicking,
            Busy::No => tray::Status::Idle,
        });
    }

    fn show_progress(&self) {
        if self.recording.borrow().is_some() {
            self.follow_recording();
        } else if let Some(run) = &*self.playing.borrow() {
            self.page.follow_playing(run);
            self.repaint_status();
        } else {
            self.clicker.repaint_progress();
        }
    }

    /// The hook does not see keys while a window of an administrator is in front, but a registered hotkey still
    /// works there. Windows compares the modifiers exactly, also those a macro holds, so all of them are taken.
    /// Some it refuses, like Ctrl+Shift+Esc; the others are enough.
    fn register_emergency(&self, register: bool) {
        let chord = self.hotkeys.hotkeys().get(HotkeyAction::Emergency);
        let Some((Key(key), needed)) = chord.map(|chord| Hotkeys::registration(&chord)) else { return };
        for modifiers in (0..EMERGENCY_IDS).filter(|modifiers| modifiers & needed == needed) {
            let id = EMERGENCY_ID + modifiers as i32;
            // SAFETY: a window of ours, which gets the message.
            unsafe {
                if register {
                    RegisterHotKey(self.window, id, modifiers | MOD_NOREPEAT, key.into());
                } else {
                    UnregisterHotKey(self.window, id);
                }
            }
        }
    }

    /// Precisio sees the keys first, so a hotkey that another program registered no longer reaches that program.
    fn warn_about_shared_hotkeys(&self, hotkeys: &Hotkeys) {
        let ours =
            [HotkeyAction::StartStop, HotkeyAction::Record, HotkeyAction::Play].map(|action| hotkeys.get(action));
        if let Some(shared) = ours.into_iter().flatten().find(|chord| is_taken_elsewhere(self.window, chord)) {
            self.show_message(strings::hotkey_shared(&shared.to_string()), false);
        }
    }

    // ----- The status bar

    fn show_message(&self, text: String, is_error: bool) {
        if is_error {
            self.reveal(false); // What a hotkey could not do must be seen, also from the tray.
        }

        self.message.replace(Some(Message { text, is_error }));
        self.repaint_status();
    }

    fn clear_message(&self) {
        if self.message.take().is_some() {
            self.repaint_status();
        }
    }

    fn repaint_status(&self) {
        self.ui.repaint(Rect::new(0.0, STATUS, WIDTH, HEIGHT - STATUS));
    }

    fn draw_status(&self, c: &Canvas) {
        let p = self.ui.palette();
        let middle = STATUS + 18.5;
        c.fill(Rect::new(0.0, STATUS, WIDTH, HEIGHT - STATUS), p.pane);
        c.horizontal_line(0.0, STATUS, WIDTH, p.line);
        // While something goes on, how to stop it is what matters.
        if let Some((text, is_error)) = self.shown_message().filter(|_| !self.is_running()) {
            let ink = if is_error { p.red } else { p.warning };
            Icon::Warning.draw(c, 24.0, middle - 8.0, 16.0, ink);
            c.text(&text, Rect::new(48.0, middle - 12.0, WIDTH - 72.0, 24.0), Type::SMALL, ink, Align::Left);
            return;
        }

        let recording = self.recording.borrow().is_some();
        let (word, details) = self.status();
        c.circle(28.0, middle, 4.0, if recording { p.red } else { p.green });
        let end = c.text_at(word, 40.0, middle, Type::SMALL_STRONG, p.ink);
        c.text_at(&details, end + 12.0, middle, Type::SMALL, p.muted);

        let (action, label) = if recording {
            (HotkeyAction::Record, strings::STOP_RECORDING)
        } else {
            (HotkeyAction::Emergency, strings::EMERGENCY_STOP)
        };
        let Some(hotkey) = self.hotkeys.hotkeys().get(action) else { return };
        let left = draw_keys(c, &hotkey, WIDTH - 24.0, middle, &p.cap);
        let room = Rect::new(left - 208.0, middle - 12.0, 200.0, 24.0);
        c.text(label, room, Type::SMALL, p.muted, Align::Right);
    }

    /// The last message, or what is worth knowing about the macro, and whether it is a mistake.
    fn shown_message(&self) -> Option<(String, bool)> {
        let message = self.message.borrow().as_ref().map(|message| (message.text.clone(), message.is_error));
        message.or_else(|| self.page.warning().filter(|_| self.is_macro_tab()).map(|warning| (warning, false)))
    }

    /// What goes on, and more about it, or about the last run of this tab.
    fn status(&self) -> (&'static str, String) {
        if self.recording.borrow().is_some() {
            return (strings::RECORDING, String::new());
        }

        if let Some(run) = &*self.playing.borrow() {
            let (of, limit) = match run.options.repeat {
                Repeat::Times(times) => (Some(times), None),
                Repeat::For(time) => (None, Some(text::clock(time.as_micros()))),
                Repeat::UntilStopped => (None, None),
            };
            let pass = run.position().map_or(1, |position| position.pass);
            let time = text::clock(run.elapsed().as_micros() / 1_000_000 * 1_000_000);
            return (strings::PLAYING, strings::pass(pass, of, &time, limit.as_deref()));
        }

        if self.run.borrow().is_some() {
            return (strings::RUNNING, String::new());
        }

        let (last, one, several) = if self.is_macro_tab() {
            (self.last_play.get(), "pass", "passes")
        } else {
            (self.last_run.get(), "click", "clicks")
        };
        let details = last.map(|(number, time)| {
            let done = text::count(number.into(), one, several);
            strings::last_run(&done, &text::duration(rough(time).as_micros()))
        });
        (strings::READY, details.unwrap_or_default())
    }

    // ----- Messages

    fn paint(&self) {
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: a window of ours, and `paint` is ours.
        let dc = unsafe { BeginPaint(self.window, &mut paint) };
        let area = paint.rcPaint;
        Canvas::buffered(dc, &area, (area.left, area.top), self.ui.scale(), &self.ui.fonts(), |c| self.draw(c));
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(self.window, &paint) };
    }

    fn draw(&self, c: &Canvas) {
        let p = self.ui.palette();
        let in_settings = self.settings_page.is_open();
        let bottom = if in_settings { settings_page::FOOT } else { STATUS };
        let height = bottom - title_bar::HEIGHT;
        c.fill(Rect::new(0.0, title_bar::HEIGHT, PANE, height), p.page);
        c.fill(Rect::new(PANE, title_bar::HEIGHT, WIDTH - PANE, height), p.pane);
        c.vertical_line(PANE, title_bar::HEIGHT, height, p.line);
        self.title.draw(c, WIDTH);
        if in_settings {
            self.settings_page.draw(c);
            c.fill(Rect::new(0.0, settings_page::FOOT, WIDTH, HEIGHT - settings_page::FOOT), p.pane);
            c.horizontal_line(0.0, settings_page::FOOT, WIDTH, p.line);
            self.ui.draw(c);
            return;
        }

        if self.settings.borrow().tab == Tab::AutoClicker {
            self.clicker.draw(c, self.run.borrow().as_ref());
        } else {
            self.page.draw(c, self.recording.borrow().as_ref());
        }

        self.draw_status(c);
        self.ui.draw(c);
    }

    fn command(&self, id: u32, notification: u32, control: HWND) {
        if control.is_null() || id == IDOK as u32 || id == IDCANCEL as u32 {
            match id as i32 {
                IDOK => self.press_enter(),
                IDCANCEL => self.press_escape(),
                _ => {}
            }
        } else if control == self.page.list.hwnd {
            self.list_told(notification);
        } else if self.ui.key_field_with(control).is_some() {
            if notification == KEYS_CHOSEN {
                self.after_step_change(self.page.panel.key_pressed());
            }
        } else if let Some(field) = self.ui.hotkey_field_with(control) {
            self.hotkey_field_told(field, notification);
        } else if let Some(button) = self.ui.button_with(control) {
            self.button_told(button, notification);
        } else if let Some(field) = self.ui.field_with(control) {
            self.field_told(field, notification);
        }
    }

    fn button_told(&self, button: &Button, notification: u32) {
        match notification {
            BN_CLICKED => {
                self.run(button.action);
                if button.action == Action::ClickRepeat(RepeatMode::Count) {
                    self.clicker.focus_count();
                }
            }
            BN_SETFOCUS | BN_KILLFOCUS => {
                if let Some(action) = self.ui.button_focus_changed(button, notification == BN_SETFOCUS) {
                    self.run(action);
                }
            }
            _ => {}
        }
    }

    fn hotkey_field_told(&self, field: &HotkeyField, notification: u32) {
        match notification {
            HOTKEY_CHOSEN => self.settings_page.hotkey_chosen(field),
            HOTKEY_LISTENING if field.is_listening() && self.keyboard.is_none() => {
                field.cancel();
                self.tell(strings::HOTKEYS_FAILED, strings::NO_KEYBOARD);
            }
            HOTKEY_LISTENING => self.hotkeys.capture(field.is_listening()),
            _ => {}
        }
    }

    fn field_told(&self, field: &Field, notification: u32) {
        match notification {
            EN_SETFOCUS => {
                field.select_all();
                field.repaint();
            }
            EN_KILLFOCUS => {
                match field.role {
                    FieldRole::Clicker(part) => self.clicker.left(part),
                    FieldRole::Step(_) => self.after_step_change(self.page.panel.commit()),
                    FieldRole::Playback(_) => {}
                }
                field.repaint();
            }
            EN_UPDATE => field.fit(),
            EN_CHANGE if !self.ui.is_quiet() => {
                self.clear_message();
                match field.role {
                    FieldRole::Clicker(part) => self.clicker.typed(part),
                    FieldRole::Step(part) => self.page.panel.typed(part),
                    FieldRole::Playback(part) => self.page.playback_typed(part),
                }
            }
            _ => {}
        }
    }

    fn handle(&self, message: u32, wparam: WPARAM, lparam: LPARAM) -> Option<LRESULT> {
        if message == self.tray.taskbar_created {
            self.taskbar_started();
            return Some(0);
        }

        match message {
            WM_NCCALCSIZE if wparam != 0 => return Some(TitleBar::frame_size(self.window, wparam, lparam)),
            WM_NCHITTEST => return Some(TitleBar::hit_test(self.window, wparam, lparam)),
            WM_ACTIVATE => {
                let is_active = win::low_word(wparam) != WA_INACTIVE;
                let is_minimized = win::high_word(wparam) != 0;
                // A menu belongs to the window: while one is open, the title does not fade.
                self.ui.set_active(is_active || menu::is_menu(lparam as HWND));
                if !is_active {
                    self.last_focus.set(win::focused());
                } else if !is_minimized && self.restore_focus() {
                    return Some(0);
                }

                return None;
            }
            WM_UPDATEUISTATE => {
                self.ui.repaint_all();
                return None;
            }
            WM_ERASEBKGND => return Some(1),
            WM_PAINT => self.paint(),
            WM_DRAWITEM => {
                // SAFETY: with this message, Windows passes the address of this structure, valid during the call.
                self.ui.draw_item(unsafe { &*(lparam as *const DRAWITEMSTRUCT) });
                return Some(1);
            }
            WM_CTLCOLOREDIT | WM_CTLCOLORSTATIC => return self.ui.color_edit(wparam as _, lparam as HWND),
            WM_COMMAND => self.command(win::low_word(wparam), win::high_word(wparam), lparam as HWND),
            WM_HSCROLL if self.clicker.is_slider(lparam as HWND) => {
                self.clear_message();
                self.clicker.slid();
            }
            WM_LBUTTONDOWN => {
                self.page.panel.stop_listening();
                let (x, y) = win::point_of(lparam);
                if let Some(field) = self.ui.field_at(x, y) {
                    win::focus(field.edit);
                }
            }
            WM_TIMER if wparam == ANIMATION_TIMER => self.ui.frame(self.title.frame()),
            WM_TIMER if wparam == PROGRESS_TIMER => self.show_progress(),
            RUN_ENDED => self.run_ended(),
            HOTKEY => self.hotkey(HotkeyAction::ALL[wparam]),
            PICKED => self.picked(picker::picked(wparam, lparam)),
            CAPTURED => self.settings_page.key(Key(wparam as u16), lparam != 0),
            HIDE => self.hide(),
            TRAY => self.tray_told(Tray::event(wparam, lparam)),
            WM_SIZE if wparam == SIZE_MINIMIZED as usize && self.settings.borrow().minimize_to_tray => {
                // Not at once: Windows is still busy minimizing.
                win::post(self.window, HIDE, 0, 0);
            }
            WM_WINDOWPOSCHANGED => {
                // SAFETY: with this message, Windows passes the address of this structure, valid during the call.
                if unsafe { (*(lparam as *const WINDOWPOS)).flags } & SWP_SHOWWINDOW != 0 {
                    self.tray.hide(); // Shown again, whichever way, and its button on the taskbar with it.
                }

                return None;
            }
            WM_HOTKEY => {
                // SAFETY: no arguments.
                if self.hotkeys.is_emergency(unsafe { GetMessageTime() } as u32) {
                    self.hotkey(HotkeyAction::Emergency);
                }
            }
            WM_MOVE => self.remember_position(),
            WM_DISPLAYCHANGE => {
                self.tray.refresh();
                return None;
            }
            WM_SETTINGCHANGE => {
                self.tray.refresh();
                if self.settings.borrow().theme == Theme::Windows {
                    self.apply_theme();
                }

                return None;
            }
            WM_DPICHANGED => {
                self.ui.set_scale(win::low_word(wparam) as f32 / 96.0);
                self.title.place();
                self.clicker.place();
                self.page.place();
                let (width, height) = self.size();
                // SAFETY: with this message, Windows passes the address of a rectangle, valid during the call.
                unsafe {
                    let RECT { left, top, .. } = *(lparam as *const RECT);
                    let flags = SWP_NOZORDER | SWP_NOACTIVATE;
                    SetWindowPos(self.window, null_mut(), left, top, width, height, flags);
                }
            }
            WM_ENDSESSION if wparam != 0 => {
                // Windows ends the process next, without closing the window.
                let _ = self.save();
            }
            WM_CLOSE => self.close(),
            WM_DESTROY => {
                self.tray.hide();
                // SAFETY: no arguments that matter.
                unsafe { PostQuitMessage(0) };
            }
            _ => return None,
        }

        Some(0)
    }

    /// Hands out messages until the window is gone.
    pub fn work(&self) {
        let mut message = MSG::default();
        // SAFETY: `message` is ours.
        unsafe {
            while GetMessageW(&mut message, null_mut(), 0, 0) > 0 {
                if win::is_own_input(message.message) {
                    continue;
                }

                if matches!(message.message, WM_LBUTTONDOWN | WM_NCLBUTTONDOWN | WM_RBUTTONDOWN) {
                    self.ui.hide_focus();
                    self.settings_page.clicked(message.hwnd);
                }

                // Tab, Enter, and the arrow keys within a row of choices. Not for the picker, which reads Esc.
                let root = GetAncestor(message.hwnd, GA_ROOT);
                if root == self.window && (self.takes_shortcut(&message) || IsDialogMessageW(root, &message) != 0) {
                    continue;
                }

                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
        }
    }
}

/// A time as exact as somebody wants to know it afterwards: tenths of a second, and from a minute on whole seconds.
fn rough(time: Time) -> Time {
    let step = if time < Time::from_secs(60) { 100 } else { 1000 };
    Time::from_millis((time.as_millis() + step / 2) / step * step)
}

/// Draws a hotkey as keycaps that end at `right`. Gives back where they begin.
fn draw_keys(c: &Canvas, hotkey: &KeyChord, right: f32, middle: f32, colors: &Cap) -> f32 {
    let size = CapSize { height: 23.0, least: 26.0, padding: 14.0, text: Type::TINY_STRONG };
    let mut x = right + 4.0;
    for key in hotkey.keys().iter().rev() {
        let name = key.name();
        x -= size.width(c, &name) + 4.0;
        draw_cap(c, &name, x, middle - 11.0, size, colors);
    }

    x
}

fn run_keys(hotkeys: &Hotkeys) -> RunKeys {
    RunKeys { record: hotkeys.get(HotkeyAction::Record), play: hotkeys.get(HotkeyAction::Play) }
}

/// Follows the hotkeys on a thread of its own, which only decides and posts: all input waits for it.
fn watch_keyboard(window: HWND, control: Arc<HotkeyControl>, keys: KeyTap) -> std::io::Result<KeyboardHook> {
    let mut filter = HotkeyFilter::new(control);
    let window = window as usize;
    KeyboardHook::new(move |event, time| match filter.handle(event, is_key_down) {
        KeyDecision::Pass => {
            keys.pass(|| {
                let direction = if event.down { Direction::Down } else { Direction::Up };
                RecordedEvent { time, own: event.own, input: RecordedInput::Key { key: event.key, direction } }
            });
            false
        }
        KeyDecision::Swallow => true,
        KeyDecision::Capture => {
            win::post(window as HWND, CAPTURED, event.key.0.into(), event.down.into());
            true
        }
        KeyDecision::Fire(action) => {
            let number = HotkeyAction::ALL.iter().position(|&known| known == action).unwrap_or_default();
            win::post(window as HWND, HOTKEY, number, 0);
            true
        }
    })
}

unsafe extern "system" fn procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let app = APP.get().filter(|app| app.window == hwnd);
    app.and_then(|app| app.handle(message, wparam, lparam)).unwrap_or_else(|| {
        // SAFETY: passes the message on as it came.
        unsafe { DefWindowProcW(hwnd, message, wparam, lparam) }
    })
}
