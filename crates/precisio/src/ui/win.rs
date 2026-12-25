//! The Win32 calls every part of the window needs, without pointers in their signatures.

use std::ptr::{null, null_mut};

use precisio_core::input::{INPUT_TAG, ScreenPoint};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, RECT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{InvalidateRect, MapWindowPoints};
use windows_sys::Win32::System::Diagnostics::Debug::MessageBeep;
use windows_sys::Win32::System::LibraryLoader::GetModuleHandleW;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{
    EnableWindow, GetFocus, GetKeyState, IsWindowEnabled, SetFocus, VIRTUAL_KEY,
};
use windows_sys::Win32::UI::WindowsAndMessaging::*;
use windows_sys::core::PCWSTR;

/// Text as Windows takes it: UTF-16 with a zero at the end.
pub fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain([0]).collect()
}

/// Creates a child window of a class that Windows or Precisio registered. It is hidden and has no size yet.
pub fn create_child(parent: HWND, class: &str, text: &str, style: u32, id: u16) -> HWND {
    let (class, text) = (wide(class), wide(text));
    // SAFETY: both texts end with a zero and outlive the call.
    let hwnd = unsafe {
        CreateWindowExW(
            0,
            class.as_ptr(),
            text.as_ptr(),
            WS_CHILD | style,
            0,
            0,
            0,
            0,
            parent,
            id as usize as HMENU,
            GetModuleHandleW(null()),
            null(),
        )
    };
    assert!(!hwnd.is_null(), "Windows could not create a control: {}", std::io::Error::last_os_error());
    hwnd
}

/// Registers a class of windows that Precisio draws. `cursor` is one of the cursors of Windows.
pub fn register_class(name: &str, cursor: PCWSTR, procedure: WNDPROC) {
    register_class_with(name, cursor, procedure, 0);
}

pub fn register_class_with(name: &str, cursor: PCWSTR, procedure: WNDPROC, style: WNDCLASS_STYLES) {
    let name = wide(name);
    // SAFETY: Windows copies the structure and the name; the procedure lives as long as the program.
    unsafe {
        let class = WNDCLASSEXW {
            cbSize: size_of::<WNDCLASSEXW>() as u32,
            style,
            lpfnWndProc: procedure,
            hInstance: GetModuleHandleW(null()),
            hIcon: LoadIconW(GetModuleHandleW(null()), 1 as PCWSTR),
            hCursor: LoadCursorW(null_mut(), cursor),
            lpszClassName: name.as_ptr(),
            ..Default::default()
        };
        assert!(RegisterClassExW(&class) != 0, "Windows could not register {}", std::io::Error::last_os_error());
    }
}

/// Creates a hidden window where Windows likes, without a size yet.
pub fn create_window(class: &str, title: &str, style: WINDOW_STYLE) -> HWND {
    let (class, title) = (wide(class), wide(title));
    // SAFETY: both texts end with a zero and outlive the call.
    let hwnd = unsafe {
        let instance = GetModuleHandleW(null());
        let (owner, menu, at) = (null_mut(), null_mut(), CW_USEDEFAULT);
        CreateWindowExW(0, class.as_ptr(), title.as_ptr(), style, at, at, 0, 0, owner, menu, instance, null())
    };
    assert!(!hwnd.is_null(), "Windows could not create the window: {}", std::io::Error::last_os_error());
    hwnd
}

/// Presses a button as a click would.
pub fn click(hwnd: HWND) {
    send(hwnd, BM_CLICK, 0, 0);
}

/// Creates a hidden window without a frame at `[x, y, width, height]`, in pixels of the screen. It stays in front
/// of its owner, if it has one.
pub fn create_popup(class: &str, extended: u32, owner: HWND, [x, y, width, height]: [i32; 4]) -> HWND {
    let class = wide(class);
    // SAFETY: the class name ends with a zero and outlives the call.
    let hwnd = unsafe {
        let (instance, menu) = (GetModuleHandleW(null()), null_mut());
        CreateWindowExW(extended, class.as_ptr(), null(), WS_POPUP, x, y, width, height, owner, menu, instance, null())
    };
    assert!(!hwnd.is_null(), "Windows could not create a window: {}", std::io::Error::last_os_error());
    hwnd
}

/// A message box in front of `owner`, with an OK button.
pub fn message_box(owner: HWND, title: &str, text: &str, icon: MESSAGEBOX_STYLE) {
    let (title, text) = (wide(title), wide(text));
    // SAFETY: both texts end with a zero and outlive the call.
    unsafe { MessageBoxW(owner, text.as_ptr(), title.as_ptr(), MB_OK | icon) };
}

/// The sound for a command that cannot do anything now.
pub fn beep() {
    // SAFETY: no pointers.
    unsafe { MessageBeep(MB_OK) };
}

pub fn send(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    // SAFETY: callers pass a pointer in `lparam` only to messages that read it during the call.
    unsafe { SendMessageW(hwnd, message, wparam, lparam) }
}

pub fn post(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) {
    // SAFETY: no pointers; a window that is gone makes the call fail, which is fine.
    unsafe { PostMessageW(hwnd, message, wparam, lparam) };
}

pub fn set_text(hwnd: HWND, text: &str) {
    let text = wide(text);
    // SAFETY: the text ends with a zero.
    unsafe { SetWindowTextW(hwnd, text.as_ptr()) };
}

pub fn text_of(hwnd: HWND) -> String {
    // SAFETY: the buffer has room for the length passed with it.
    unsafe {
        let mut text = vec![0; GetWindowTextLengthW(hwnd) as usize + 1];
        let length = GetWindowTextW(hwnd, text.as_mut_ptr(), text.len() as i32);
        String::from_utf16_lossy(&text[..length as usize])
    }
}

pub fn show(hwnd: HWND, visible: bool) {
    // SAFETY: no pointers.
    unsafe { ShowWindow(hwnd, if visible { SW_SHOWNA } else { SW_HIDE }) };
}

pub fn is_visible(hwnd: HWND) -> bool {
    // SAFETY: no pointers.
    unsafe { IsWindowVisible(hwnd) != 0 }
}

pub fn enable(hwnd: HWND, enabled: bool) {
    if is_enabled(hwnd) != enabled {
        // SAFETY: no pointers.
        unsafe { EnableWindow(hwnd, enabled.into()) };
        invalidate(hwnd);
    }
}

pub fn is_enabled(hwnd: HWND) -> bool {
    // SAFETY: no pointers.
    unsafe { IsWindowEnabled(hwnd) != 0 }
}

pub fn focus(hwnd: HWND) {
    // SAFETY: no pointers.
    unsafe { SetFocus(hwnd) };
}

pub fn focused() -> HWND {
    // SAFETY: no arguments.
    unsafe { GetFocus() }
}

pub fn place(hwnd: HWND, rect: &RECT) {
    let (width, height) = (rect.right - rect.left, rect.bottom - rect.top);
    // SAFETY: no pointers.
    unsafe { SetWindowPos(hwnd, null_mut(), rect.left, rect.top, width, height, SWP_NOZORDER | SWP_NOACTIVATE) };
}

pub fn client_rect(hwnd: HWND) -> RECT {
    let mut rect = RECT::default();
    // SAFETY: `rect` is ours.
    unsafe { GetClientRect(hwnd, &mut rect) };
    rect
}

/// Repaints a whole window at the next chance.
pub fn invalidate(hwnd: HWND) {
    // SAFETY: a null rectangle means all of the window.
    unsafe { InvalidateRect(hwnd, null(), 0) };
}

pub fn invalidate_part(hwnd: HWND, part: &RECT) {
    // SAFETY: `part` outlives the call.
    unsafe { InvalidateRect(hwnd, part, 0) };
}

/// The screen point that mouse messages of the title bar carry, in client pixels of `hwnd`.
pub fn from_screen(hwnd: HWND, lparam: LPARAM) -> (i32, i32) {
    let (x, y) = point_of(lparam);
    let mut point = POINT { x, y };
    // SAFETY: `point` is one point.
    unsafe { MapWindowPoints(null_mut(), hwnd, &mut point, 1) };
    (point.x, point.y)
}

/// A point in client pixels of `hwnd` as a point of the screen.
pub fn to_screen(hwnd: HWND, (x, y): (i32, i32)) -> (i32, i32) {
    let mut point = POINT { x, y };
    // SAFETY: `point` is one point.
    unsafe { MapWindowPoints(hwnd, null_mut(), &mut point, 1) };
    (point.x, point.y)
}

/// Whether a key was down when the current message was sent.
pub fn is_down(key: VIRTUAL_KEY) -> bool {
    // SAFETY: no pointers.
    unsafe { GetKeyState(key.into()) < 0 }
}

/// Whether the message is a click or a key that Precisio sent. Dropped, they never press a button of Precisio itself,
/// such as Stop, or change the macro that is playing.
pub fn is_own_input(message: u32) -> bool {
    let is_click = matches!(message, WM_LBUTTONDOWN..=WM_MBUTTONDBLCLK | WM_XBUTTONDOWN..=WM_XBUTTONDBLCLK)
        || matches!(message, WM_NCLBUTTONDOWN..=WM_NCMBUTTONDBLCLK | WM_NCXBUTTONDOWN..=WM_NCXBUTTONDBLCLK);
    let is_key = matches!(message, WM_KEYDOWN | WM_KEYUP | WM_SYSKEYDOWN | WM_SYSKEYUP);
    // SAFETY: no arguments.
    (is_click || is_key) && unsafe { GetMessageExtraInfo() } as usize == INPUT_TAG
}

/// Where the pointer is, in pixels of the screen.
pub fn cursor() -> ScreenPoint {
    let mut point = POINT::default();
    // SAFETY: `point` is ours.
    unsafe { GetCursorPos(&mut point) };
    ScreenPoint::new(point.x, point.y)
}

/// The two signed 16-bit coordinates in the `lparam` of a mouse message.
pub fn point_of(lparam: LPARAM) -> (i32, i32) {
    (lparam as i16 as i32, (lparam >> 16) as i16 as i32)
}

pub fn low_word(value: usize) -> u32 {
    value as u32 & 0xFFFF
}

pub fn high_word(value: usize) -> u32 {
    value as u32 >> 16
}
