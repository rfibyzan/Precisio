//! The title bar: the logo, the tabs and the buttons at its end. The window keeps its native frame and only gives
//! up the caption, so dragging, snapping, the system menu, the shadow and the corners still come from Windows.

use std::cell::Cell;

use precisio_core::settings::Tab;
use precisio_core::time::Time;
use precisio_core::view::Tween;
use precisio_win32::now;
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::action::Action;
use crate::strings;
use crate::ui::{Button, Canvas, Icon, Look, Rect, Surface, Type, Ui, draw_logo, ui, win};

pub const HEIGHT: f32 = 48.0;
const NAME_LEFT: f32 = 58.0;
const TABS_LEFT: f32 = 66.0;
const TAB_GAP: f32 = 32.0;
/// How far a tab reaches past its text on both sides.
const TAB_MARGIN: f32 = 10.0;
const SLIDE: Time = Time::from_millis(250);

pub struct TitleBar {
    tabs: [&'static Button; 2],
    pub settings: &'static Button,
    pub pin: &'static Button,
    minimize: &'static Button,
    close: &'static Button,
    /// The two ends of the line under the current tab.
    line: Cell<[Tween; 2]>,
    in_settings: Cell<bool>,
}

impl TitleBar {
    pub fn new(ui: &Ui, width: f32) -> TitleBar {
        let tab = |tab, text| (Action::ShowTab(tab), Look::Tab, Rect::default(), text);
        let tabs =
            ui.choices(Surface::Pane, [tab(Tab::AutoClicker, strings::AUTO_CLICKER), tab(Tab::Macro, strings::MACRO)]);
        let tool = |place: f32, action, icon, name| {
            let rect = Rect::new(width - 164.0 + 38.0 * place, 8.0, 32.0, 32.0);
            let button = ui.button(action, Look::Tool { icon, on: false }, rect, Surface::Pane, name);
            ui.add_tooltip(button, name);
            button
        };
        let bar = TitleBar {
            tabs,
            settings: tool(0.0, Action::Settings, Icon::Settings, strings::SETTINGS),
            pin: tool(1.0, Action::Pin, Icon::Pin, strings::PIN_OFF),
            minimize: tool(2.0, Action::Minimize, Icon::Minimize, strings::MINIMIZE),
            close: tool(3.0, Action::Close, Icon::Close, strings::CLOSE),
            line: Cell::new([Tween::at(0.0); 2]),
            in_settings: Cell::new(false),
        };
        [bar.settings, bar.pin, bar.minimize, bar.close].iter().for_each(|button| button.show(true));
        bar.tabs.iter().for_each(|button| button.show(true));
        bar.place();
        bar
    }

    /// Puts the tabs after each other. Each has the width of its bold name, so choosing one moves nothing.
    pub fn place(&self) {
        let mut x = TABS_LEFT;
        for (tab, name) in self.tabs.iter().zip([strings::AUTO_CLICKER, strings::MACRO]) {
            let width = ui().measure(|c| c.width(name, Type::TITLE)).ceil();
            tab.set_rect(Rect::new(x - TAB_MARGIN, 6.0, width + 2.0 * TAB_MARGIN, 36.0));
            x += width + TAB_GAP;
        }

        if let Some(chosen) = self.tabs.iter().find(|tab| tab.is_checked()) {
            self.move_line(chosen, false);
        }
    }

    pub fn choose(&self, tab: Tab) {
        for button in self.tabs {
            let chosen = button.action == Action::ShowTab(tab);
            if chosen && !button.is_checked() {
                self.move_line(button, win::focused() == button.hwnd && ui().animates());
            }

            button.check(chosen);
        }
    }

    /// In Settings, their name takes the place of the tabs. Pin waits, because "Always on top" is set there.
    pub fn show_settings(&self, open: bool) {
        self.in_settings.set(open);
        self.tabs.iter().for_each(|tab| tab.show(!open));
        self.settings.set_look(Look::Tool { icon: Icon::Settings, on: open });
        self.pin.enable(!open);
    }

    pub fn enable_tabs(&self, enabled: bool) {
        self.tabs.iter().for_each(|tab| tab.enable(enabled));
    }

    fn move_line(&self, tab: &Button, moves: bool) {
        let rect = tab.rect().inset(TAB_MARGIN);
        let mut line = self.line.get();
        let duration = if moves { SLIDE } else { Time::ZERO };
        line[0].head_for(rect.x.into(), now(), duration);
        line[1].head_for(rect.right().into(), now(), duration);
        self.line.set(line);
        self.repaint_line();
        if moves {
            ui().animate();
        }
    }

    /// Repaints the line while it moves, and tells whether it does.
    pub fn frame(&self) -> bool {
        let moving = self.line.get()[0].is_moving(now());
        if moving {
            self.repaint_line();
        }

        moving
    }

    fn repaint_line(&self) {
        ui().repaint(Rect::new(0.0, HEIGHT - 4.0, 300.0, 4.0));
    }

    pub fn set_pinned(&self, pinned: bool) {
        let name = if pinned { strings::PIN_ON } else { strings::PIN_OFF };
        self.pin.set_look(Look::Tool { icon: Icon::Pin, on: pinned });
        self.pin.set_text(name);
        ui().set_tooltip(self.pin, name);
    }

    /// Says where the window goes when it is minimized.
    pub fn set_minimizes_to_tray(&self, to_tray: bool) {
        let name = if to_tray { strings::MINIMIZE_INTO_TRAY } else { strings::MINIMIZE };
        self.minimize.set_text(name);
        ui().set_tooltip(self.minimize, name);
    }

    pub fn draw(&self, c: &Canvas, width: f32) {
        let ui = ui();
        let p = ui.palette();
        c.fill(Rect::new(0.0, 0.0, width, HEIGHT), p.pane);
        c.horizontal_line(0.0, HEIGHT - 1.0, width, p.line);
        draw_logo(c, 24.0, 13.0, 22.0);
        if self.in_settings.get() {
            let ink = if ui.is_active() { p.ink } else { p.muted };
            c.text_at(strings::SETTINGS, NAME_LEFT, HEIGHT / 2.0, Type::TITLE, ink);
            return;
        }

        let [left, right] = self.line.get().map(|end| end.value(now()) as f32);
        // Rounded at the top, where the clip leaves the corners.
        let line = Rect::new(left, HEIGHT - 3.0, right - left, 3.0);
        let color = if ui.is_active() { p.blue } else { p.control };
        c.round_within(Rect { h: 6.0, ..line }, 2.0, line, color);
    }

    /// Answers `WM_NCCALCSIZE`: the caption becomes a part of the window that Precisio draws.
    pub fn frame_size(window: HWND, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
        // SAFETY: with a `wparam` that is not 0, Windows passes this structure, which nothing else uses meanwhile.
        unsafe {
            let sizes = lparam as *mut NCCALCSIZE_PARAMS;
            let top = (*sizes).rgrc[0].top;
            DefWindowProcW(window, WM_NCCALCSIZE, wparam, lparam);
            (*sizes).rgrc[0].top = top;
        }
        0
    }

    /// Answers `WM_NCHITTEST`: the window is dragged by everything in the bar that is not a button.
    pub fn hit_test(window: HWND, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
        // SAFETY: passes the message on as it came.
        let hit = unsafe { DefWindowProcW(window, WM_NCHITTEST, wparam, lparam) };
        let (_, y) = win::from_screen(window, lparam);
        if hit == HTCLIENT as LRESULT && (y as f32) < HEIGHT * ui().scale() { HTCAPTION as LRESULT } else { hit }
    }
}
