//! "Pick on screen": every monitor goes dim, the coordinates follow the pointer, and a click chooses the point.

use std::cell::{Cell, RefCell};
use std::ptr::null_mut;

use precisio_core::input::ScreenPoint;
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, WPARAM};
use windows_sys::Win32::Graphics::Dwm::{DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUNDSMALL, DwmSetWindowAttribute};
use windows_sys::Win32::Graphics::Gdi::{
    BeginPaint, EndPaint, GetMonitorInfoW, MONITOR_DEFAULTTONEAREST, MONITORINFO, MonitorFromPoint, PAINTSTRUCT,
};
use windows_sys::Win32::UI::HiDpi::GetDpiForWindow;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::VK_ESCAPE;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::strings;
use crate::ui::{Align, Canvas, Fonts, Rect, Rgb, Type, win};

const DIM: &str = "Precisio.Picker";
const LABEL: &str = "Precisio.PickerLabel";
/// How dark the screen gets, out of 255.
const DIM_ALPHA: u8 = 96;
const BLACK: Rgb = Rgb(0x0C1017);
const LABEL_BACK: Rgb = Rgb(0x151B25);
const LABEL_INK: Rgb = Rgb(0xF1F4FA);
const LABEL_HINT: Rgb = Rgb(0xA0ABBE);

thread_local! {
    static PICKER: RefCell<Option<Picker>> = const { RefCell::new(None) };
    static REGISTERED: Cell<bool> = const { Cell::new(false) };
}

#[derive(Clone, Copy)]
struct Picker {
    dim: HWND,
    label: HWND,
    owner: HWND,
    message: u32,
}

/// Lets the user pick a point. `owner` gets `message` with it, to read with [`picked`].
pub fn open(owner: HWND, message: u32) {
    if !REGISTERED.replace(true) {
        win::register_class(DIM, IDC_CROSS, Some(dim_procedure));
        win::register_class(LABEL, IDC_ARROW, Some(label_procedure));
    }

    // SAFETY: takes and returns plain numbers.
    let metric = |index| unsafe { GetSystemMetrics(index) };
    let screen = [SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN, SM_CXVIRTUALSCREEN, SM_CYVIRTUALSCREEN].map(metric);
    let layered = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
    let dim = win::create_popup(DIM, layered, null_mut(), screen);
    let label = win::create_popup(LABEL, layered | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT, null_mut(), [0, 0, 1, 1]);
    PICKER.set(Some(Picker { dim, label, owner, message }));
    // SAFETY: both windows are ours, and `corners` has the size that goes with it.
    unsafe {
        SetLayeredWindowAttributes(dim, 0, DIM_ALPHA, LWA_ALPHA);
        SetLayeredWindowAttributes(label, 0, 255, LWA_ALPHA);
        let (attribute, corners) = (DWMWA_WINDOW_CORNER_PREFERENCE as u32, DWMWCP_ROUNDSMALL);
        DwmSetWindowAttribute(label, attribute, (&raw const corners).cast(), size_of_val(&corners) as u32);
        ShowWindow(dim, SW_SHOW);
        SetForegroundWindow(dim);
    }
    follow_pointer();
}

/// The point in the message that the picker sent; `None` when the user cancelled.
pub fn picked(wparam: WPARAM, lparam: LPARAM) -> Option<ScreenPoint> {
    (wparam != 0).then(|| ScreenPoint::new(lparam as i32, (lparam >> 32) as i32))
}

fn finish(point: Option<POINT>) {
    // Taken first: closing the windows sends messages that end up here again.
    let Some(picker) = PICKER.take() else { return };
    // SAFETY: both windows are ours.
    unsafe {
        DestroyWindow(picker.label);
        DestroyWindow(picker.dim);
    }
    let place = point.map_or(0, |at| (at.y as isize) << 32 | at.x as u32 as isize);
    win::post(picker.owner, picker.message, point.is_some().into(), place);
}

fn pointer() -> POINT {
    let mut point = POINT::default();
    // SAFETY: `point` is ours.
    unsafe { GetCursorPos(&mut point) };
    point
}

/// Puts the label beside the pointer, on the other side of it near the edge of a monitor.
fn follow_pointer() {
    let Some(Picker { label, .. }) = PICKER.with_borrow(|picker| *picker) else { return };
    let at = pointer();
    let mut monitor = MONITORINFO { cbSize: size_of::<MONITORINFO>() as u32, ..Default::default() };
    // SAFETY: `monitor` is ours, and has its size in it.
    unsafe { GetMonitorInfoW(MonitorFromPoint(at, MONITOR_DEFAULTTONEAREST), &mut monitor) };
    let scale = scale_of(label);
    let width = Canvas::measuring(scale, &Fonts::new(scale), |c| {
        c.width(&coordinates(at), Type::SMALL_STRONG) + c.width(strings::PICK_HINT, Type::SMALL) + 36.0
    });
    let size = Rect::new(0.0, 0.0, width.ceil(), 30.0).physical(scale);
    let gap = (16.0 * scale) as i32;
    let beside = |at: i32, size: i32, end: i32| if at + gap + size <= end { at + gap } else { at - gap - size };
    let (x, y) = (beside(at.x, size.right, monitor.rcWork.right), beside(at.y, size.bottom, monitor.rcWork.bottom));
    // SAFETY: a window of ours.
    unsafe { SetWindowPos(label, HWND_TOPMOST, x, y, size.right, size.bottom, SWP_NOACTIVATE | SWP_SHOWWINDOW) };
    win::invalidate(label);
}

fn coordinates(at: POINT) -> String {
    format!("{}, {}", at.x, at.y)
}

fn scale_of(hwnd: HWND) -> f32 {
    // SAFETY: a window of ours.
    unsafe { GetDpiForWindow(hwnd) as f32 / 96.0 }
}

fn paint(hwnd: HWND, draw: impl FnOnce(&Canvas, Rect)) {
    let scale = scale_of(hwnd);
    let mut paint = PAINTSTRUCT::default();
    let area = win::client_rect(hwnd);
    let whole = Rect::new(0.0, 0.0, area.right as f32 / scale, area.bottom as f32 / scale);
    // SAFETY: `paint` is ours, and the painting ends where it began.
    unsafe {
        let dc = BeginPaint(hwnd, &mut paint);
        let part = paint.rcPaint;
        Canvas::buffered(dc, &part, (part.left, part.top), scale, &Fonts::new(scale), |c| draw(c, whole));
        EndPaint(hwnd, &paint);
    }
}

unsafe extern "system" fn dim_procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        WM_PAINT => paint(hwnd, |c, whole| c.fill(whole, BLACK)),
        WM_MOUSEMOVE => follow_pointer(),
        WM_LBUTTONDOWN => finish(Some(pointer())),
        WM_RBUTTONDOWN => finish(None),
        WM_KEYDOWN if wparam == VK_ESCAPE as usize => finish(None),
        WM_ACTIVATE if win::low_word(wparam) == WA_INACTIVE => finish(None),
        WM_ERASEBKGND => return 1,
        // SAFETY: passes the message on as it came.
        _ => return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) },
    }

    0
}

unsafe extern "system" fn label_procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match message {
        WM_PAINT => paint(hwnd, |c, whole| {
            c.fill(whole, LABEL_BACK);
            let (_, y) = whole.center();
            let end = c.text_at(&coordinates(pointer()), 12.0, y, Type::SMALL_STRONG, LABEL_INK);
            let rest = Rect::new(end + 12.0, 0.0, whole.w - end - 12.0, whole.h);
            c.text(strings::PICK_HINT, rest, Type::SMALL, LABEL_HINT, Align::Left);
        }),
        WM_ERASEBKGND => return 1,
        WM_NCHITTEST => return HTTRANSPARENT as LRESULT,
        // SAFETY: passes the message on as it came.
        _ => return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) },
    }

    0
}
