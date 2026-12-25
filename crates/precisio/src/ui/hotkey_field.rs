use std::cell::{Cell, RefCell};

use precisio_core::hotkeys::{HotkeyAction, Hotkeys};
use precisio_core::input::{ChordBuilder, Key, KeyChord};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{BeginPaint, EndPaint, PAINTSTRUCT};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{VK_BACK, VK_DELETE, VK_RETURN, VK_SPACE};
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::button::{Button, Look};
use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::icons::{CapSize, draw_chord};
use super::palette::Palette;
use super::{access, ui, win};
use crate::strings;

pub(super) const CLASS: &str = "Precisio.HotkeyField";

/// The notifications in `WM_COMMAND`: the hotkey is another one or none, and the field began or stopped waiting.
pub const HOTKEY_CHOSEN: u32 = 0x100;
pub const HOTKEY_LISTENING: u32 = 0x101;

/// What a remark about a hotkey means.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Tone {
    Warning,
    Error,
}

/// The edge of the field, which the button at its end draws a part of.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Edge {
    focused: bool,
    tone: Option<Tone>,
}

impl Edge {
    pub(super) fn draw(self, c: &Canvas, p: &Palette, whole: Rect) {
        let tone = self.tone.map(|tone| if tone == Tone::Error { p.red } else { p.warning });
        let (width, line) = match tone {
            _ if self.focused => (2.0, p.ink),
            Some(tone) => (2.0, tone),
            None => (1.0, p.control),
        };
        c.round_box(whole, 7.0, p.field, width, line);
        if let Some(tone) = tone.filter(|_| self.focused) {
            // The remark keeps its colour inside the line of the focus, so neither hides the other.
            c.outline(whole.inset(2.0), 5.0, 2.0, tone);
        }
    }
}

/// Takes a hotkey: a click, Space or Enter makes it wait, and once all keys are up again it has them. The keys come
/// from the keyboard hook, so also those that Windows or another program would act on can be taken.
pub struct HotkeyField {
    pub hwnd: HWND,
    pub action: HotkeyAction,
    /// Leaves the action without a hotkey. The emergency stop has none.
    clear: Option<&'static Button>,
    name: &'static str,
    whole: Rect,
    chord: Cell<Option<KeyChord>>,
    remark: RefCell<Option<(Tone, String)>>,
    builder: RefCell<ChordBuilder>,
    is_listening: Cell<bool>,
    visible: Cell<bool>,
}

impl HotkeyField {
    pub(super) const CLEAR_WIDTH: f32 = 30.0;

    pub(super) fn new(
        hwnd: HWND,
        action: HotkeyAction,
        clear: Option<&'static Button>,
        name: &'static str,
        whole: Rect,
    ) -> HotkeyField {
        HotkeyField {
            hwnd,
            action,
            clear,
            name,
            whole,
            chord: Cell::new(None),
            remark: RefCell::new(None),
            builder: RefCell::new(ChordBuilder::new()),
            is_listening: Cell::new(false),
            visible: Cell::new(false),
        }
    }

    /// The part without the button at the end, which only shows while there is something to clear.
    fn rect(&self) -> Rect {
        let width = if self.shows_clear() { Self::CLEAR_WIDTH } else { 0.0 };
        Rect { w: self.whole.w - width, ..self.whole }
    }

    fn shows_clear(&self) -> bool {
        self.clear.is_some() && self.chord.get().is_some() && !self.is_listening()
    }

    pub(super) fn place(&self) {
        win::place(self.hwnd, &self.rect().physical(ui().scale()));
        win::invalidate(self.hwnd);
    }

    pub fn show(&self, visible: bool) {
        self.visible.set(visible);
        if !visible {
            self.cancel();
        }

        win::show(self.hwnd, visible);
        self.refresh();
    }

    pub fn chord(&self) -> Option<KeyChord> {
        self.chord.get()
    }

    /// Shows a hotkey that did not come from here.
    pub fn set_chord(&self, chord: Option<KeyChord>) {
        self.cancel();
        self.chord.set(chord);
        self.refresh();
    }

    /// Marks the field; screen readers hear the text with its name.
    pub fn set_remark(&self, remark: Option<(Tone, String)>) {
        if *self.remark.borrow() != remark {
            self.remark.replace(remark);
            self.refresh();
        }
    }

    /// Leaves the action without a hotkey, where that is allowed.
    pub fn clear(&self) {
        if self.shows_clear() {
            // The button that was clicked goes away.
            win::focus(self.hwnd);
            self.chord.set(None);
            self.refresh();
            self.tell(HOTKEY_CHOSEN);
        }
    }

    pub fn is_listening(&self) -> bool {
        self.is_listening.get()
    }

    fn listen(&self) {
        if !self.is_listening.replace(true) {
            self.builder.borrow_mut().reset();
            self.refresh();
            self.tell(HOTKEY_LISTENING);
        }
    }

    /// Keeps the hotkey from before.
    pub fn cancel(&self) {
        if self.is_listening.replace(false) {
            self.builder.borrow_mut().reset();
            self.refresh();
            self.tell(HOTKEY_LISTENING);
        }
    }

    /// A key from the hook while the field waits.
    pub fn key(&self, key: Key, down: bool) {
        if !self.is_listening() {
            return;
        }

        if down {
            self.builder.borrow_mut().key_down(key);
            return;
        }

        let chord = self.builder.borrow_mut().key_up(key);
        if let Some(chord) = chord {
            self.set_chord(Some(Hotkeys::as_hotkey(&chord)));
            self.tell(HOTKEY_CHOSEN);
        }
    }

    fn tell(&self, notification: u32) {
        win::send(ui().window, WM_COMMAND, (notification as usize) << 16 | 0xFFFB, self.hwnd as LPARAM);
    }

    /// Lets the field, its button and its name follow what changed.
    fn refresh(&self) {
        if let Some(clear) = self.clear {
            clear.set_look(Look::ClearKeys(self.edge()));
            clear.show(self.visible.get() && self.shows_clear());
        }

        let value = match self.chord.get() {
            _ if self.is_listening() => strings::PRESS_A_KEY.to_string(),
            Some(chord) => chord.to_string(),
            None => strings::NO_HOTKEY.to_string(),
        };
        let mut name = strings::choice(self.name, &value);
        if let Some((_, remark)) = &*self.remark.borrow() {
            name = format!("{name}. {remark}");
        }

        if win::text_of(self.hwnd) != name {
            win::set_text(self.hwnd, &name);
            access::name_changed(self.hwnd);
        }

        self.place();
    }

    fn edge(&self) -> Edge {
        let tone = self.remark.borrow().as_ref().map(|(tone, _)| *tone);
        Edge { focused: win::focused() == self.hwnd, tone }
    }

    fn paint(&self) {
        let ui = ui();
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: `paint` is ours, and the painting ends below.
        let dc = unsafe { BeginPaint(self.hwnd, &mut paint) };
        Canvas::buffered(dc, &self.rect().physical(ui.scale()), (0, 0), ui.scale(), &ui.fonts(), |c| self.draw(c));
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(self.hwnd, &paint) };
    }

    fn draw(&self, c: &Canvas) {
        let p = ui().palette();
        let rect = self.rect();
        c.fill(rect, p.page);
        self.edge().draw(c, &p, self.whole);
        let words = Rect::new(rect.x + 12.0, rect.y, rect.w - 24.0, rect.h);
        match self.chord.get() {
            _ if self.is_listening() => c.text(strings::PRESS_A_KEY, words, Type::BODY, p.muted, Align::Left),
            None => c.text(strings::NO_HOTKEY, words, Type::BODY, p.muted, Align::Left),
            Some(chord) => {
                let left = rect.x + 7.0;
                let right = self.whole.right() - Self::CLEAR_WIDTH;
                let size = CapSize::fitting(c, &chord, right - left);
                draw_chord(c, &chord, left, rect.y + (rect.h - size.height) / 2.0, right, size, &p.cap);
            }
        }
    }
}

pub(super) unsafe extern "system" fn procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    if let Some(field) = ui().hotkey_field_with(hwnd) {
        match message {
            WM_PAINT => field.paint(),
            WM_ERASEBKGND => return 1,
            WM_GETDLGCODE => {
                // SAFETY: Windows passes the key message that this is about, or nothing.
                let asked = unsafe { (lparam as *const MSG).as_ref() }.map(|message| message.wParam as u16);
                let is_ours = matches!(asked, Some(VK_SPACE | VK_RETURN | VK_DELETE | VK_BACK));
                return if is_ours { DLGC_WANTALLKEYS as LRESULT } else { 0 };
            }
            WM_SETFOCUS => field.refresh(),
            WM_KILLFOCUS => {
                field.cancel();
                field.refresh();
            }
            WM_LBUTTONDOWN => {
                win::focus(hwnd);
                field.listen();
            }
            WM_KEYDOWN => match wparam as u16 {
                VK_SPACE | VK_RETURN => field.listen(),
                VK_DELETE | VK_BACK => field.clear(),
                _ => {}
            },
            // Space would beep.
            WM_CHAR => {}
            // SAFETY: passes the message on as it came.
            _ => return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) },
        }

        return 0;
    }

    // SAFETY: as above.
    unsafe { DefWindowProcW(hwnd, message, wparam, lparam) }
}
