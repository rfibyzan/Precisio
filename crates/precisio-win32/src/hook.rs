use std::cell::RefCell;
use std::io;
use std::ptr::{null, null_mut};
use std::sync::mpsc;
use std::thread::{self, JoinHandle};

use precisio_core::hotkeys::KeyEvent;
use precisio_core::input::{Direction, INPUT_TAG, Key, MouseButton, ScreenPoint};
use precisio_core::recording::{RecordedEvent, RecordedInput};
use precisio_core::time::Time;
use windows_sys::Win32::Foundation::{LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::System::LibraryLoader::GetModuleHandleW;
use windows_sys::Win32::System::Threading::{
    GetCurrentThread, GetCurrentThreadId, SetThreadPriority, THREAD_PRIORITY_HIGHEST,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::GetAsyncKeyState;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::now;

/// Sees every key event before other programs do.
#[derive(Debug)]
pub struct KeyboardHook {
    _thread: HookThread,
}

impl KeyboardHook {
    /// `on_key` gets each event with the time it was seen, and returns whether to keep it from other programs. It
    /// runs on the hook's own thread and must return at once: all input waits for it.
    pub fn new(mut on_key: impl FnMut(&KeyEvent, Time) -> bool + Send + 'static) -> io::Result<KeyboardHook> {
        let thread = HookThread::new(WH_KEYBOARD_LL, "keyboard hook", move |message, data, time| {
            // SAFETY: for this hook, Windows passes the address of this structure, valid during the call.
            let info = unsafe { &*(data as *const KBDLLHOOKSTRUCT) };
            let event = KeyEvent {
                key: Key(info.vkCode as u16),
                down: matches!(message, WM_KEYDOWN | WM_SYSKEYDOWN),
                own: info.dwExtraInfo == INPUT_TAG,
                tick: info.time,
            };
            on_key(&event, time)
        })?;
        Ok(KeyboardHook { _thread: thread })
    }
}

/// Watches the mouse for a recording, and never keeps anything from other programs. It costs time on every move,
/// so it exists only while recording.
#[derive(Debug)]
pub struct MouseHook {
    _thread: HookThread,
}

impl MouseHook {
    /// `on_event` runs on the hook's own thread and must return at once: all input waits for it.
    pub fn new(mut on_event: impl FnMut(RecordedEvent) + Send + 'static) -> io::Result<MouseHook> {
        let thread = HookThread::new(WH_MOUSE_LL, "mouse hook", move |message, data, time| {
            // SAFETY: for this hook, Windows passes the address of this structure, valid during the call.
            let info = unsafe { &*(data as *const MSLLHOOKSTRUCT) };
            // Physical pixels, because Precisio is aware of the DPI of each monitor.
            let at = ScreenPoint::new(info.pt.x, info.pt.y);
            if let Some(input) = mouse_input(message, info.mouseData, at) {
                on_event(RecordedEvent { time, own: info.dwExtraInfo == INPUT_TAG, input });
            }

            false
        })?;
        Ok(MouseHook { _thread: thread })
    }
}

/// `data` holds the X button or the wheel's movement in its upper half.
fn mouse_input(message: u32, data: u32, at: ScreenPoint) -> Option<RecordedInput> {
    use Direction::{Down, Up};
    let upper = (data >> 16) as u16;
    let x_button = if upper == XBUTTON2 { MouseButton::X2 } else { MouseButton::X1 };
    let wheel = |horizontal| RecordedInput::Wheel { horizontal, delta: (upper as i16).into(), at };
    let (button, direction) = match message {
        WM_MOUSEMOVE => return Some(RecordedInput::Move(at)),
        WM_MOUSEWHEEL => return Some(wheel(false)),
        WM_MOUSEHWHEEL => return Some(wheel(true)),
        WM_LBUTTONDOWN => (MouseButton::Left, Down),
        WM_LBUTTONUP => (MouseButton::Left, Up),
        WM_RBUTTONDOWN => (MouseButton::Right, Down),
        WM_RBUTTONUP => (MouseButton::Right, Up),
        WM_MBUTTONDOWN => (MouseButton::Middle, Down),
        WM_MBUTTONUP => (MouseButton::Middle, Up),
        WM_XBUTTONDOWN => (x_button, Down),
        WM_XBUTTONUP => (x_button, Up),
        _ => return None,
    };
    Some(RecordedInput::Button { button, direction, at })
}

/// Whether Windows considers a key down right now, whoever pressed it.
pub fn is_key_down(key: Key) -> bool {
    // SAFETY: takes and returns plain numbers.
    unsafe { GetAsyncKeyState(key.0.into()) < 0 }
}

/// Gets each event's message, the address of its data, and the time it was seen, and returns whether to swallow it.
type Handler = Box<dyn FnMut(u32, LPARAM, Time) -> bool>;

thread_local! {
    static HANDLER: RefCell<Option<Handler>> = const { RefCell::new(None) };
}

/// A low-level hook on a thread that does nothing else, so it answers while the window is busy. Windows passes
/// input on, and may drop the hook, when it does not answer in time.
#[derive(Debug)]
struct HookThread {
    id: u32,
    thread: Option<JoinHandle<()>>,
}

impl HookThread {
    fn new(
        hook: WINDOWS_HOOK_ID,
        name: &str,
        handler: impl FnMut(u32, LPARAM, Time) -> bool + Send + 'static,
    ) -> io::Result<HookThread> {
        let (started, start) = mpsc::channel();
        let thread = thread::Builder::new().name(name.to_string()).spawn(move || {
            HANDLER.set(Some(Box::new(handler)));
            let mut message = MSG::default();
            // SAFETY: the message outlives every call that writes it, and Windows calls the hook only from
            // GetMessageW on this thread, while its handler is set.
            unsafe {
                SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
                // Gives the thread its message queue, so that it can be told to quit from now on.
                PeekMessageW(&mut message, null_mut(), 0, 0, PM_NOREMOVE);
                let installed = SetWindowsHookExW(hook, Some(on_event), GetModuleHandleW(null()), 0);
                if installed.is_null() {
                    _ = started.send(Err(io::Error::last_os_error()));
                    return;
                }

                _ = started.send(Ok(GetCurrentThreadId()));
                // There is nothing to dispatch.
                while GetMessageW(&mut message, null_mut(), 0, 0) > 0 {}
                UnhookWindowsHookEx(installed);
            }
        })?;
        let id = start.recv().map_err(io::Error::other)??;
        Ok(HookThread { id, thread: Some(thread) })
    }
}

impl Drop for HookThread {
    fn drop(&mut self) {
        // SAFETY: takes plain numbers. The thread runs until it is told to quit, so the id is still its own.
        unsafe { PostThreadMessageW(self.id, WM_QUIT, 0, 0) };
        if let Some(thread) = self.thread.take() {
            _ = thread.join();
        }
    }
}

unsafe extern "system" fn on_event(code: i32, message: WPARAM, data: LPARAM) -> LRESULT {
    // Taken first: a recording needs the time the input happened, not the time it was looked at.
    let time = now();
    let swallow = code == HC_ACTION as i32
        && HANDLER
            .with_borrow_mut(|handler| handler.as_mut().is_some_and(|handler| handler(message as u32, data, time)));
    if swallow {
        return 1;
    }

    // SAFETY: passes on what Windows gave.
    unsafe { CallNextHookEx(null_mut(), code, message, data) }
}

#[cfg(test)]
mod tests {
    use super::*;

    const AT: ScreenPoint = ScreenPoint::new(3, 4);

    #[test]
    fn every_mouse_message_is_recorded_as_what_it_is() {
        let text = |message, data| format!("{:?}", mouse_input(message, data, AT).unwrap());
        assert!(text(WM_MOUSEMOVE, 0).starts_with("Move"));
        for (message, data, expected) in [
            (WM_LBUTTONDOWN, 0, "button: Left, direction: Down"),
            (WM_RBUTTONUP, 0, "button: Right, direction: Up"),
            (WM_MBUTTONDOWN, 0, "button: Middle, direction: Down"),
            (WM_XBUTTONDOWN, 1 << 16, "button: X1, direction: Down"),
            (WM_XBUTTONUP, 2 << 16, "button: X2, direction: Up"),
            (WM_MOUSEWHEEL, 0xFF88 << 16, "horizontal: false, delta: -120"),
            (WM_MOUSEHWHEEL, 15 << 16, "horizontal: true, delta: 15"),
        ] {
            assert!(text(message, data).contains(expected), "{}", text(message, data));
        }

        assert!(mouse_input(WM_KEYDOWN, 0, AT).is_none());
    }

    /// Installs both hooks and removes them, without sending any input.
    #[test]
    fn hooks_come_and_go() {
        drop(KeyboardHook::new(|_, _| false).unwrap());
        drop(MouseHook::new(|_| {}).unwrap());
    }
}
