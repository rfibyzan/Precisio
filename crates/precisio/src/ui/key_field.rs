use std::cell::{Cell, RefCell};

use precisio_core::input::{ChordBuilder, Key, KeyChord};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{BeginPaint, EndPaint, PAINTSTRUCT};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{VK_ESCAPE, VK_RETURN, VK_SPACE, VK_TAB};
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::button::{Button, Look};
use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::icons::{CapSize, draw_chord};
use super::{access, ui, win};
use crate::strings;

pub(super) const CLASS: &str = "Precisio.KeyField";

/// The notification in `WM_COMMAND` when the user pressed another key or combination.
pub const KEYS_CHOSEN: u32 = 0x100;

/// Set in a key message for a key that is held and repeats.
const REPEATS: LPARAM = 1 << 30;

/// Takes a key or a combination from the keyboard: a click, Space or Enter makes it listen, and once all keys are
/// up again it has them. Tab and Esc keep their meaning. The button at its end lists the keys it cannot take.
pub struct KeyField {
    pub hwnd: HWND,
    pub list: &'static Button,
    name: &'static str,
    /// Without the button that opens the list.
    rect: Cell<Rect>,
    chord: Cell<Option<KeyChord>>,
    builder: RefCell<ChordBuilder>,
    is_listening: Cell<bool>,
}

impl KeyField {
    /// The part of the field that opens the list.
    pub const LIST_WIDTH: f32 = 32.0;

    pub(super) fn new(hwnd: HWND, list: &'static Button, name: &'static str, rect: Rect) -> KeyField {
        let builder = RefCell::new(ChordBuilder::new());
        KeyField {
            hwnd,
            list,
            name,
            rect: Cell::new(rect),
            chord: Cell::new(None),
            builder,
            is_listening: Cell::new(false),
        }
    }

    pub(super) fn place(&self) {
        win::place(self.hwnd, &self.rect.get().physical(ui().scale()));
        win::invalidate(self.hwnd);
    }

    /// Moves the whole field, with its button.
    pub fn set_rect(&self, whole: Rect) {
        let rect = Rect { w: whole.w - Self::LIST_WIDTH, ..whole };
        self.list.set_rect(Rect { x: rect.right(), w: Self::LIST_WIDTH, ..whole });
        if self.rect.replace(rect) != rect {
            self.place();
        }
    }

    pub fn chord(&self) -> Option<KeyChord> {
        self.chord.get()
    }

    /// Shows a combination that did not come from here.
    pub fn set_chord(&self, chord: KeyChord) {
        self.builder.borrow_mut().reset();
        self.is_listening.set(false);
        if self.chord.replace(Some(chord)) != Some(chord) {
            win::set_text(self.hwnd, &strings::choice(self.name, &chord.to_string()));
            access::name_changed(self.hwnd);
        }

        self.repaint();
    }

    pub fn show(&self, visible: bool) {
        if win::is_visible(self.hwnd) != visible {
            win::show(self.hwnd, visible);
        }

        self.list.show(visible);
    }

    pub fn is_listening(&self) -> bool {
        self.is_listening.get()
    }

    fn listen(&self) {
        if !self.is_listening.replace(true) {
            self.builder.borrow_mut().reset();
            self.repaint();
        }
    }

    /// Keeps the combination from before.
    pub fn cancel(&self) {
        if self.is_listening.replace(false) {
            self.builder.borrow_mut().reset();
            self.repaint();
        }
    }

    fn repaint(&self) {
        self.list.set_look(Look::KeyList { strong: win::focused() == self.hwnd });
        win::invalidate(self.hwnd);
    }

    fn key_down(&self, key: Key, repeats: bool) {
        if !self.is_listening() {
            if key.0 == VK_SPACE || key.0 == VK_RETURN {
                self.listen();
            }
        } else if !repeats && ChordBuilder::is_capturable(key) {
            // The Enter that made the field listen may still be down; it is not part of the combination.
            self.builder.borrow_mut().key_down(key);
        }
    }

    fn key_up(&self, key: Key) {
        let chord = if self.is_listening() { self.builder.borrow_mut().key_up(key) } else { None };
        if let Some(chord) = chord {
            self.set_chord(chord);
            win::send(ui().window, WM_COMMAND, (KEYS_CHOSEN as usize) << 16 | 0xFFFD, self.hwnd as LPARAM);
        }
    }

    fn paint(&self) {
        let ui = ui();
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: `paint` is ours, and the painting ends below.
        let dc = unsafe { BeginPaint(self.hwnd, &mut paint) };
        Canvas::buffered(dc, &self.rect.get().physical(ui.scale()), (0, 0), ui.scale(), &ui.fonts(), |c| self.draw(c));
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(self.hwnd, &paint) };
    }

    fn draw(&self, c: &Canvas) {
        let p = ui().palette();
        let Rect { x, y, w, h } = self.rect.get();
        c.fill(self.rect.get(), p.pane);
        let (width, line) = if win::focused() == self.hwnd { (2.0, p.ink) } else { (1.0, p.control) };
        // The frame goes on under the button at the end.
        c.round_box(Rect::new(x, y, w + 20.0, h), 7.0, p.field, width, line);
        if self.is_listening() {
            let room = Rect::new(x + 12.0, y, w - 14.0, h);
            c.text(strings::WAITING_FOR_KEY, room, Type::BODY, p.muted, Align::Left);
        } else if let Some(chord) = self.chord.get() {
            let size = CapSize::fitting(c, &chord, w - 10.0);
            draw_chord(c, &chord, x + 6.0, y + (h - size.height) / 2.0, x + w - 4.0, size, &p.cap);
        }
    }
}

pub(super) unsafe extern "system" fn procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    if let Some(field) = ui().key_field_with(hwnd) {
        let key = Key(wparam as u16);
        match message {
            WM_PAINT => field.paint(),
            WM_ERASEBKGND => return 1,
            WM_GETDLGCODE => {
                // SAFETY: Windows passes the key message that this is about, or nothing.
                let asked = unsafe { (lparam as *const MSG).as_ref() }.map(|message| message.wParam as u16);
                let is_free = matches!(asked, Some(VK_TAB | VK_ESCAPE));
                return if is_free { 0 } else { (DLGC_WANTALLKEYS | DLGC_WANTCHARS) as LRESULT };
            }
            WM_SETFOCUS => field.repaint(),
            WM_KILLFOCUS => {
                field.cancel();
                field.repaint();
            }
            WM_LBUTTONDOWN => {
                win::focus(hwnd);
                field.listen();
            }
            WM_KEYDOWN | WM_SYSKEYDOWN => field.key_down(key, lparam & REPEATS != 0),
            WM_KEYUP | WM_SYSKEYUP => field.key_up(key),
            // Alt and F10 would open the menu of the window, and letters would beep.
            WM_CHAR | WM_SYSCHAR => {}
            // SAFETY: passes the message on as it came.
            _ => return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) },
        }

        return 0;
    }

    // SAFETY: as above.
    unsafe { DefWindowProcW(hwnd, message, wparam, lparam) }
}
