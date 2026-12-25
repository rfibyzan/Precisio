use std::cell::{Cell, RefCell};

use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::UI::Controls::{EM_SETMARGINS, EM_SETSEL, SetWindowTheme};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{VK_ESCAPE, VK_TAB};
use windows_sys::Win32::UI::Shell::{DefSubclassProc, SetWindowSubclass};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    DLGC_HASSETSEL, DLGC_WANTALLKEYS, DLGC_WANTTAB, EC_LEFTMARGIN, EC_RIGHTMARGIN, MSG, WM_GETDLGCODE, WM_SETFONT,
};

use super::access;
use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::palette::Palette;
use super::{Surface, ui, win};
use crate::action::FieldRole;

#[derive(Clone, Copy, Debug, PartialEq)]
pub enum FieldLook {
    /// A framed field, with a word before the value or a unit at the end.
    Box { prefix: &'static str, unit: &'static str },
    /// A large number with a line under it. Its unit follows it as it grows, up to `room` wide.
    Number { unit: &'static str, room: f32 },
    /// A framed field of several lines.
    Lines,
}

/// A native EDIT. The window draws what is around it.
pub struct Field {
    pub edit: HWND,
    /// A STATIC that never shows, created right before the EDIT: where screen readers take its name from.
    label: HWND,
    pub role: FieldRole,
    look: FieldLook,
    name: &'static str,
    rect: Cell<Rect>,
    surface: Surface,
    /// What is wrong with the value; empty when nothing is.
    error: RefCell<String>,
}

impl Field {
    pub(super) fn new(
        edit: HWND,
        label: HWND,
        role: FieldRole,
        look: FieldLook,
        name: &'static str,
        rect: Rect,
        surface: Surface,
    ) -> Field {
        let field = Field { edit, label, role, look, name, rect: Cell::new(rect), surface, error: RefCell::default() };
        field.relabel();
        if look == FieldLook::Lines {
            // SAFETY: no data goes with it.
            unsafe { SetWindowSubclass(edit, Some(lines_procedure), 1, 0) };
            field.follow_theme();
        }

        field
    }

    /// The scroll bar in a field of several lines is drawn by Windows, which has one for the dark theme.
    pub(super) fn follow_theme(&self) {
        if self.look == FieldLook::Lines {
            let theme = win::wide(if ui().palette().dark { "DarkMode_Explorer" } else { "Explorer" });
            // SAFETY: the name ends with a zero.
            unsafe { SetWindowTheme(self.edit, theme.as_ptr(), std::ptr::null()) };
        }
    }

    pub fn rect(&self) -> Rect {
        self.rect.get()
    }

    pub fn set_rect(&self, rect: Rect) {
        if self.rect.replace(rect) != rect {
            self.place();
        }
    }

    pub fn show(&self, visible: bool) {
        if win::is_visible(self.edit) != visible {
            win::show(self.edit, visible);
        }
    }

    pub fn text(&self) -> String {
        win::text_of(self.edit)
    }

    /// Shows a value that did not come from the keyboard.
    pub fn set_text(&self, text: &str) {
        if self.text() != text {
            ui().quietly(|| win::set_text(self.edit, text));
            self.fit();
        }
    }

    pub fn error(&self) -> String {
        self.error.borrow().clone()
    }

    pub fn has_error(&self) -> bool {
        !self.error.borrow().is_empty()
    }

    pub fn set_error(&self, error: &str) {
        if *self.error.borrow() != error {
            error.clone_into(&mut self.error.borrow_mut());
            self.relabel();
            self.repaint();
        }
    }

    fn unit(&self) -> &'static str {
        match self.look {
            FieldLook::Box { unit, .. } | FieldLook::Number { unit, .. } => unit,
            FieldLook::Lines => "",
        }
    }

    fn relabel(&self) {
        let mut name = self.name.to_string();
        if !self.unit().is_empty() {
            name = format!("{name}, {}", self.unit());
        }

        if self.has_error() {
            name = format!("{name}. {}", self.error.borrow());
        }

        win::set_text(self.label, &name);
        access::name_changed(self.edit);
    }

    /// Selects the value, so that typing replaces it. Not a text of several lines.
    pub fn select_all(&self) {
        if self.look != FieldLook::Lines {
            win::send(self.edit, EM_SETSEL, 0, -1);
        }
    }

    fn style(&self) -> Type {
        if matches!(self.look, FieldLook::Number { .. }) { Type::NUMBER } else { Type::BODY }
    }

    /// Everything the window draws for the field, with the ring of an error or the focus.
    pub fn repaint(&self) {
        let mut area = self.rect.get().inset(-2.0);
        if let FieldLook::Number { room, .. } = self.look {
            area.w = area.w.max(room + 40.0);
        }

        ui().repaint(area);
        win::invalidate(self.edit);
    }

    /// Puts the EDIT where it belongs, with the font of the current scale.
    pub(super) fn place(&self) {
        let ui = ui();
        win::send(self.edit, WM_SETFONT, ui.fonts().get(self.style()) as usize, 0);
        win::send(self.edit, EM_SETMARGINS, (EC_LEFTMARGIN | EC_RIGHTMARGIN) as usize, 0);
        let rect = self.rect.get();
        let edit = ui.measure(|c| {
            let line = c.line_height(self.style());
            match self.look {
                FieldLook::Box { prefix, unit } => {
                    let before = if prefix.is_empty() { 0.0 } else { c.width(prefix, Type::BODY) + 6.0 };
                    let after = if unit.is_empty() { 0.0 } else { c.width(unit, Type::BODY) + 6.0 };
                    let padding = self.padding();
                    let width = rect.w - 2.0 * padding - before - after;
                    Rect::new(rect.x + padding + before, rect.y + (rect.h - line) / 2.0, width, line)
                }
                FieldLook::Number { .. } => {
                    Rect::new(rect.x, rect.bottom() - 38.0 - line / 2.0, self.number_width(c), line)
                }
                FieldLook::Lines => rect.inset(10.0),
            }
        });
        win::place(self.edit, &edit.physical(ui.scale()));
        self.repaint();
    }

    /// Narrow fields give their value more room.
    fn padding(&self) -> f32 {
        if self.rect.get().w < 88.0 { 9.0 } else { 12.0 }
    }

    /// Lets a large number take the width it needs, so its unit stands right behind it.
    pub fn fit(&self) {
        if matches!(self.look, FieldLook::Number { .. }) {
            self.place();
        }
    }

    fn number_width(&self, c: &Canvas) -> f32 {
        let FieldLook::Number { room, .. } = self.look else { return 0.0 };
        let text = self.text();
        // The caret stands behind the last figure.
        (c.width(if text.is_empty() { "0" } else { &text }, Type::NUMBER) + 2.0).min(room)
    }

    pub(super) fn draw(&self, c: &Canvas) {
        if !win::is_visible(self.edit) {
            return;
        }

        let palette = ui().palette();
        let enabled = win::is_enabled(self.edit);
        let p = &if enabled { palette } else { palette.dimmed(self.surface.color(&palette)) };
        let rect = self.rect.get();
        let focused = win::focused() == self.edit;
        let (_, middle) = rect.center();
        match self.look {
            FieldLook::Box { prefix, unit } => {
                self.draw_frame(c, p, focused);
                c.text_at(prefix, rect.x + self.padding(), middle, Type::BODY, p.muted);
                let room = Rect::new(rect.x, rect.y, rect.w - self.padding(), rect.h);
                c.text(unit, room, Type::BODY, p.muted, Align::Right);
            }
            FieldLook::Number { unit, .. } => {
                let ink = if self.is_zero() { p.muted } else { p.ink };
                c.text_at(unit, rect.x + self.number_width(c) + 3.0, rect.bottom() - 24.0, Type::TAB, ink);
                let line = if self.has_error() {
                    p.red
                } else if focused {
                    p.blue
                } else {
                    p.control
                };
                c.round(Rect::new(rect.x, rect.bottom() - 2.0, rect.w, 2.0), 1.0, line);
            }
            FieldLook::Lines => self.draw_frame(c, p, focused),
        }
    }

    fn draw_frame(&self, c: &Canvas, p: &Palette, focused: bool) {
        let (width, line) = match (self.has_error(), focused) {
            (true, _) => (2.0, p.red),
            (false, true) => (2.0, p.ink),
            (false, false) => (1.0, p.control),
        };
        c.round_box(self.rect.get(), 7.0, p.field, width, line);
    }

    fn is_zero(&self) -> bool {
        self.text().bytes().all(|b| b == b'0')
    }

    /// The colours of the text and of what is behind it.
    pub(super) fn colors(&self) -> (super::palette::Rgb, super::palette::Rgb) {
        let palette = ui().palette();
        let surface = self.surface.color(&palette);
        let enabled = win::is_enabled(self.edit);
        let p = if enabled { palette } else { palette.dimmed(surface) };
        match self.look {
            // A part of the interval that is 0 stands back.
            FieldLook::Number { .. } if self.is_zero() && win::focused() != self.edit => (p.faint, surface),
            FieldLook::Number { .. } => (p.ink, surface),
            _ => (p.ink, p.field),
        }
    }
}

/// In a field of several lines, Tab and Esc still belong to the window.
unsafe extern "system" fn lines_procedure(
    hwnd: HWND,
    message: u32,
    wparam: WPARAM,
    lparam: LPARAM,
    _id: usize,
    _data: usize,
) -> LRESULT {
    // SAFETY: passes the message on as it came.
    let result = unsafe { DefSubclassProc(hwnd, message, wparam, lparam) };
    if message == WM_GETDLGCODE {
        // SAFETY: Windows passes the key message that this is about, or nothing.
        let asked = unsafe { (lparam as *const MSG).as_ref() }.map(|message| message.wParam as u16);
        if matches!(asked, Some(VK_TAB | VK_ESCAPE)) {
            return result & !((DLGC_WANTALLKEYS | DLGC_WANTTAB) as LRESULT);
        }

        // Tab would select all of a long text, which the next key replaces.
        return result & !(DLGC_HASSETSEL as LRESULT);
    }

    result
}
