use precisio_core::input::{
    Direction, INPUT_TAG, InputAction, InputRejected, InputSimulator, Key, MouseButton, VirtualScreen,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::*;
use windows_sys::Win32::UI::WindowsAndMessaging::{
    GetSystemMetrics, SM_CXVIRTUALSCREEN, SM_CYVIRTUALSCREEN, SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN, XBUTTON1, XBUTTON2,
};

/// The real mouse and keyboard, through `SendInput`.
#[derive(Clone, Copy, Debug)]
pub struct SystemInput;

impl InputSimulator for SystemInput {
    fn send(&self, batch: &[InputAction]) -> Result<(), InputRejected> {
        if batch.is_empty() {
            return Ok(());
        }

        let screen = virtual_screen();
        let inputs: Vec<INPUT> = batch.iter().map(|action| to_input(action, &screen)).collect();
        // SAFETY: the pointer and count describe the inputs, which outlive the call.
        let sent = unsafe { SendInput(inputs.len() as u32, inputs.as_ptr(), size_of::<INPUT>() as i32) };
        if sent as usize == inputs.len() { Ok(()) } else { Err(InputRejected) }
    }
}

fn virtual_screen() -> VirtualScreen {
    // SAFETY: takes and returns plain numbers.
    let metric = |index| unsafe { GetSystemMetrics(index) };
    VirtualScreen {
        left: metric(SM_XVIRTUALSCREEN),
        top: metric(SM_YVIRTUALSCREEN),
        width: metric(SM_CXVIRTUALSCREEN),
        height: metric(SM_CYVIRTUALSCREEN),
    }
}

fn to_input(action: &InputAction, screen: &VirtualScreen) -> INPUT {
    match *action {
        InputAction::MoveTo(to) => {
            let to = screen.normalize(to);
            let flags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
            mouse(MOUSEINPUT { dx: to.x, dy: to.y, dwFlags: flags, ..Default::default() })
        }
        InputAction::Button(button, direction) => {
            let (down, up, data) = match button {
                MouseButton::Left => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP, 0),
                MouseButton::Right => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP, 0),
                MouseButton::Middle => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP, 0),
                MouseButton::X1 => (MOUSEEVENTF_XDOWN, MOUSEEVENTF_XUP, XBUTTON1),
                MouseButton::X2 => (MOUSEEVENTF_XDOWN, MOUSEEVENTF_XUP, XBUTTON2),
            };
            let flags = if direction == Direction::Down { down } else { up };
            mouse(MOUSEINPUT { dwFlags: flags, mouseData: data.into(), ..Default::default() })
        }
        InputAction::Wheel { horizontal, delta } => {
            let flags = if horizontal { MOUSEEVENTF_HWHEEL } else { MOUSEEVENTF_WHEEL };
            mouse(MOUSEINPUT { dwFlags: flags, mouseData: delta as u32, ..Default::default() })
        }
        InputAction::Key(key, direction) => {
            // SAFETY: takes and returns plain numbers.
            let scan = unsafe { MapVirtualKeyW(key.0.into(), MAPVK_VK_TO_VSC) } as u16;
            keyboard(key, scan, if key.is_extended() { KEYEVENTF_EXTENDEDKEY } else { 0 }, direction)
        }
        InputAction::Char(unit, direction) => keyboard(Key(0), unit, KEYEVENTF_UNICODE, direction),
    }
}

fn mouse(input: MOUSEINPUT) -> INPUT {
    INPUT { r#type: INPUT_MOUSE, Anonymous: INPUT_0 { mi: MOUSEINPUT { dwExtraInfo: INPUT_TAG, ..input } } }
}

fn keyboard(key: Key, scan: u16, flags: KEYBD_EVENT_FLAGS, direction: Direction) -> INPUT {
    let up = if direction == Direction::Up { KEYEVENTF_KEYUP } else { 0 };
    let ki = KEYBDINPUT { wVk: key.0, wScan: scan, dwFlags: flags | up, time: 0, dwExtraInfo: INPUT_TAG };
    INPUT { r#type: INPUT_KEYBOARD, Anonymous: INPUT_0 { ki } }
}

/// What would be sent, without sending it.
#[cfg(test)]
mod tests {
    use precisio_core::input::{ScreenPoint, keys};

    use super::*;

    const SCREEN: VirtualScreen = VirtualScreen { left: 0, top: 0, width: 1920, height: 1080 };

    fn mouse_of(action: InputAction) -> (i32, i32, u32, u32) {
        let input = to_input(&action, &SCREEN);
        assert_eq!(input.r#type, INPUT_MOUSE);
        // SAFETY: the type says which part of the union is set.
        let mi = unsafe { input.Anonymous.mi };
        assert_eq!(mi.dwExtraInfo, INPUT_TAG);
        (mi.dx, mi.dy, mi.mouseData, mi.dwFlags)
    }

    fn key_of(action: InputAction) -> (u16, u16, u32) {
        let input = to_input(&action, &SCREEN);
        assert_eq!(input.r#type, INPUT_KEYBOARD);
        // SAFETY: the type says which part of the union is set.
        let ki = unsafe { input.Anonymous.ki };
        assert_eq!(ki.dwExtraInfo, INPUT_TAG);
        (ki.wVk, ki.wScan, ki.dwFlags)
    }

    #[test]
    fn moves_are_absolute_on_the_whole_desktop() {
        assert_eq!(mouse_of(InputAction::MoveTo(ScreenPoint::new(960, 540))), (32768, 32768, 0, 0xC001));
    }

    #[test]
    fn buttons_and_wheels_have_their_flags() {
        use Direction::{Down, Up};
        assert_eq!(mouse_of(InputAction::Button(MouseButton::Left, Down)), (0, 0, 0, 0x2));
        assert_eq!(mouse_of(InputAction::Button(MouseButton::Right, Up)), (0, 0, 0, 0x10));
        assert_eq!(mouse_of(InputAction::Button(MouseButton::Middle, Down)), (0, 0, 0, 0x20));
        assert_eq!(mouse_of(InputAction::Button(MouseButton::X2, Up)), (0, 0, 2, 0x100));
        let wheel = InputAction::Wheel { horizontal: false, delta: -120 };
        assert_eq!(mouse_of(wheel), (0, 0, -120i32 as u32, 0x800));
        let sideways = InputAction::Wheel { horizontal: true, delta: 120 };
        assert_eq!(mouse_of(sideways), (0, 0, 120, 0x1000));
    }

    #[test]
    fn keys_carry_their_scan_code_and_characters_do_not_need_a_key() {
        assert_eq!(key_of(InputAction::Key(keys::ESCAPE, Direction::Down)), (0x1B, 1, 0));
        let (key, _, flags) = key_of(InputAction::Key(Key(0x25), Direction::Up));
        assert_eq!((key, flags), (0x25, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP));
        assert_eq!(key_of(InputAction::Char(0xE9, Direction::Down)), (0, 0xE9, KEYEVENTF_UNICODE));
    }
}
