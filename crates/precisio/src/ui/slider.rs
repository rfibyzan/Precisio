use std::cell::Cell;

use precisio_core::clicking::IntervalScale;
use precisio_core::time::Time;
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{BeginPaint, EndPaint, PAINTSTRUCT};
use windows_sys::Win32::UI::Controls::{
    TB_ENDTRACK, TB_THUMBTRACK, TBM_SETPAGESIZE, TBM_SETPOS, TBM_SETRANGEMAX, TBS_NOTICKS,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{GetCapture, ReleaseCapture, SetCapture};
use windows_sys::Win32::UI::Shell::{DefSubclassProc, SetWindowSubclass};
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::palette::Palette;
use super::{ui, win};

const TBM_GETPOS: u32 = WM_USER;

/// The interval as a place on a logarithmic ruler. A native slider that Precisio draws: Windows takes care of the
/// keys and of screen readers.
pub struct Slider {
    pub hwnd: HWND,
    /// The ruler, without the handle that reaches past its ends.
    track: Rect,
    /// The exact place of the handle, from 0 to 1: a typed interval may lie between two stops.
    place: Cell<f64>,
}

const HANDLE: f32 = 9.0;
/// Room for the handle and its ring past the ends of the ruler.
const MARGIN: f32 = 14.0;
const HEIGHT: f32 = 62.0;

impl Slider {
    /// `track` is the ruler's line; what is below it is part of the slider too.
    pub fn new(parent: HWND, name: &str, track: Rect) -> &'static Slider {
        let label = win::create_child(parent, "STATIC", name, 0, 0xFFFF);
        win::show(label, false);
        let hwnd = win::create_child(parent, "msctls_trackbar32", name, WS_TABSTOP | WS_GROUP | TBS_NOTICKS, 0xFFFE);
        win::send(hwnd, TBM_SETRANGEMAX, 0, IntervalScale::LAST_STOP as isize);
        win::send(hwnd, TBM_SETPAGESIZE, 0, 9);
        let slider = Box::leak(Box::new(Slider { hwnd, track, place: Cell::new(0.0) }));
        // SAFETY: the slider lives as long as the program, so the pointer stays valid.
        unsafe { SetWindowSubclass(hwnd, Some(procedure), 1, slider as *const Slider as usize) };
        slider
    }

    fn rect(&self) -> Rect {
        Rect::new(self.track.x - MARGIN, self.track.y - MARGIN, self.track.w + 2.0 * MARGIN, HEIGHT)
    }

    pub fn place(&self) {
        win::place(self.hwnd, &self.rect().physical(ui().scale()));
        win::invalidate(self.hwnd);
    }

    /// The interval at the stop the user moved to.
    pub fn interval(&self) -> Time {
        IntervalScale::at_stop(win::send(self.hwnd, TBM_GETPOS, 0, 0) as usize)
    }

    /// Moves the handle to `interval`, which screen readers hear as `value`.
    pub fn set(&self, interval: Time, value: &str) {
        let place = IntervalScale::place(interval);
        if self.place.replace(place) != place {
            win::send(self.hwnd, TBM_SETPOS, 0, IntervalScale::stop_near(interval) as isize);
            ui().access.set_value(self.hwnd, value);
            win::invalidate(self.hwnd);
        }
    }

    fn drag_to(&self, x: i32) {
        let x = x as f32 / ui().scale() + self.rect().x;
        let stop = IntervalScale::stop_at(f64::from((x - self.track.x) / self.track.w));
        if stop as isize != win::send(self.hwnd, TBM_GETPOS, 0, 0)
            || IntervalScale::place(self.interval()) != self.place.get()
        {
            win::send(self.hwnd, TBM_SETPOS, 0, stop as isize);
            self.tell(TB_THUMBTRACK);
        }
    }

    /// Reports a move the way the native slider does.
    fn tell(&self, code: u32) {
        // SAFETY: no pointers.
        let parent = unsafe { GetParent(self.hwnd) };
        win::send(parent, WM_HSCROLL, code as usize, self.hwnd as isize);
    }

    fn paint(&self) {
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: `paint` is ours, and the painting ends below.
        let dc = unsafe { BeginPaint(self.hwnd, &mut paint) };
        let ui = ui();
        let fonts = ui.fonts();
        Canvas::buffered(dc, &self.rect().physical(ui.scale()), (0, 0), ui.scale(), &fonts, |c| {
            self.draw(c, &ui.palette());
        });
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(self.hwnd, &paint) };
    }

    fn draw(&self, c: &Canvas, p: &Palette) {
        let Rect { x, y, w, .. } = self.track;
        let at = |place: f64| x + w * place as f32;
        let handle = at(self.place.get());
        c.fill(self.rect(), p.page);
        c.round(Rect::new(x, y, w, 3.0), 1.5, p.rest);
        c.round(Rect::new(x, y, handle - x, 3.0), 1.5, p.blue);

        // A tick at 1, 2, 3, … of each unit: a ruler that shows the scale is not even.
        let mut unit = 1;
        let mut value = 1;
        while value <= 60_000 {
            let label = value == unit || value == 60_000;
            let height = if label { 10.0 } else { 4.0 };
            let ink = if label { p.muted } else { p.faint };
            c.vertical_line(at(IntervalScale::place(Time::from_millis(value))), y + 12.0, height, ink);
            value += unit;
            if value == unit * 10 {
                unit *= 10;
            }
        }

        let last = IntervalScale::LABELS.len() - 1;
        for (i, label) in IntervalScale::LABELS.into_iter().enumerate() {
            let place = i as f64 / last as f64;
            let here = (place - self.place.get()).abs() < 1e-6;
            let (style, ink) = if here { (Type::TINY_STRONG, p.ink) } else { (Type::TINY, p.muted) };
            let (left, align) = match i {
                0 => (x, Align::Left),
                _ if i == last => (x + w - 60.0, Align::Right),
                _ => (at(place) - 30.0, Align::Center),
            };
            c.text(label, Rect::new(left, y + 24.0, 60.0, 20.0), style, ink, align);
        }

        let middle = y + 1.5;
        c.circle(handle, middle, HANDLE, p.page);
        c.ring(handle, middle, HANDLE, 2.5, p.blue);
        c.circle(handle, middle, 3.0, p.blue);
        if win::focused() == self.hwnd && ui().shows_focus() {
            c.ring(handle, middle, HANDLE + 4.0, 2.0, p.ink);
        }
    }
}

unsafe extern "system" fn procedure(
    hwnd: HWND,
    message: u32,
    wparam: WPARAM,
    lparam: LPARAM,
    _id: usize,
    data: usize,
) -> LRESULT {
    // SAFETY: `new` passed a slider that lives as long as the program.
    let slider = unsafe { &*(data as *const Slider) };
    match message {
        WM_PAINT => slider.paint(),
        WM_ERASEBKGND => return 1,
        WM_LBUTTONDOWN | WM_LBUTTONDBLCLK => {
            win::focus(hwnd);
            // SAFETY: no pointers.
            unsafe { SetCapture(hwnd) };
            slider.drag_to(win::point_of(lparam).0);
        }
        // SAFETY: no arguments.
        WM_MOUSEMOVE if unsafe { GetCapture() } == hwnd => slider.drag_to(win::point_of(lparam).0),
        WM_MOUSEMOVE => {}
        // SAFETY: no arguments.
        WM_LBUTTONUP if unsafe { GetCapture() } == hwnd => {
            // SAFETY: no arguments.
            unsafe { ReleaseCapture() };
            slider.tell(TB_ENDTRACK);
        }
        WM_LBUTTONUP => {}
        _ => {
            // SAFETY: passes the message on as it came.
            let result = unsafe { DefSubclassProc(hwnd, message, wparam, lparam) };
            if matches!(message, WM_SETFOCUS | WM_KILLFOCUS | WM_KEYDOWN | WM_UPDATEUISTATE) {
                win::invalidate(hwnd);
            }

            return result;
        }
    }

    0
}
