//! The icon in the notification area, there only while the window is hidden. It is drawn at the size the taskbar
//! wants, with a dot while something goes on.

use std::cell::Cell;
use std::ptr::{null, null_mut};

use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::UI::HiDpi::{GetDpiForSystem, GetSystemMetricsForDpi};
use windows_sys::Win32::UI::Shell::*;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::strings;
use crate::ui::{Fonts, Palette, Picture, draw_logo, taskbar_palette, ui, win};

/// What the icon shows besides the logo.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Status {
    Idle,
    Clicking,
    Playing,
    Recording,
}

/// What the user picked in the menu of the icon.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Choice {
    Show,
    Stop,
    Exit,
}

const ICON_ID: u32 = 1;

/// What the taskbar tells about the icon.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Event {
    Opened,
    /// With the point of the screen where its menu belongs.
    Menu(i32, i32),
}

pub struct Tray {
    window: HWND,
    /// The message to the window about the icon.
    message: u32,
    /// What Windows sends to all windows when the taskbar starts again.
    pub taskbar_created: u32,
    is_shown: Cell<bool>,
    icon: Cell<HICON>,
    status: Cell<Status>,
}

impl Tray {
    pub fn new(window: HWND, message: u32) -> Tray {
        let name = win::wide("TaskbarCreated");
        // SAFETY: the name ends with a zero.
        let taskbar_created = unsafe { RegisterWindowMessageW(name.as_ptr()) };
        Tray {
            window,
            message,
            taskbar_created,
            is_shown: Cell::new(false),
            icon: Cell::new(null_mut()),
            status: Cell::new(Status::Idle),
        }
    }

    /// Adds the icon. Not possible while there is no taskbar.
    pub fn show(&self) -> bool {
        if self.is_shown.get() {
            return true;
        }

        self.draw_icon();
        let mut data = self.data();
        if !notify(NIM_ADD, &data) {
            self.drop_icon();
            return false;
        }

        // One message for each thing the user does, with the point it is about.
        data.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        notify(NIM_SETVERSION, &data);
        self.is_shown.set(true);
        true
    }

    pub fn hide(&self) {
        if self.is_shown.replace(false) {
            notify(NIM_DELETE, &self.data());
            self.drop_icon();
        }
    }

    pub fn set_status(&self, status: Status) {
        if self.status.replace(status) != status {
            self.refresh();
        }
    }

    /// Draws the icon again: what it says, or the taskbar, changed.
    pub fn refresh(&self) {
        if self.is_shown.get() {
            let old = self.icon.replace(null_mut());
            self.draw_icon();
            notify(NIM_MODIFY, &self.data());
            destroy(old);
        }
    }

    /// Adds the icon again after the taskbar started. It also says so when only its scale changed, and then it still
    /// has the icon.
    pub fn restore(&self) -> bool {
        if !self.is_shown.get() {
            return true;
        }

        self.hide();
        self.show()
    }

    fn data(&self) -> NOTIFYICONDATAW {
        let mut data = NOTIFYICONDATAW {
            cbSize: size_of::<NOTIFYICONDATAW>() as u32,
            hWnd: self.window,
            uID: ICON_ID,
            uFlags: NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
            uCallbackMessage: self.message,
            hIcon: self.icon.get(),
            ..Default::default()
        };
        let tip = win::wide(strings::tray_tip(self.status.get()));
        data.szTip[..tip.len()].copy_from_slice(&tip);
        data
    }

    fn draw_icon(&self) {
        // SAFETY: no pointers.
        let size = unsafe { GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem()) };
        let mut picture = draw(size as usize, self.status.get(), &taskbar_palette(), &ui().fonts());
        self.icon.set(picture.make_icon());
    }

    fn drop_icon(&self) {
        destroy(self.icon.replace(null_mut()));
    }

    /// What a message about the icon means.
    pub fn event(wparam: usize, lparam: isize) -> Option<Event> {
        /// Space or Enter on the icon.
        const NIN_KEYSELECT: u32 = NIN_SELECT | 1;
        match win::low_word(lparam as usize) {
            NIN_SELECT | NIN_KEYSELECT => Some(Event::Opened),
            WM_CONTEXTMENU => {
                let (x, y) = win::point_of(wparam as isize);
                Some(Event::Menu(x, y))
            }
            _ => None,
        }
    }

    /// Opens the menu of the icon and waits for the choice. The one menu that Windows draws: Precisio's own need its
    /// window. `stop` is the entry that ends what goes on.
    pub fn choose(&self, x: i32, y: i32, stop: Option<&str>) -> Option<Choice> {
        let entries =
            [(Choice::Show, Some(strings::SHOW_PRECISIO)), (Choice::Stop, stop), (Choice::Exit, Some(strings::EXIT))];
        // SAFETY: the menu is destroyed here, and Windows copies the texts.
        let chosen = unsafe {
            let menu = CreatePopupMenu();
            for (choice, text) in entries {
                if choice == Choice::Exit {
                    AppendMenuW(menu, MF_SEPARATOR, 0, null());
                }

                if let Some(text) = text {
                    AppendMenuW(menu, MF_STRING, choice as usize + 1, win::wide(text).as_ptr());
                }
            }

            SetMenuDefaultItem(menu, Choice::Show as u32 + 1, 0);
            // The menu closes on a click elsewhere only while its window is in front, hidden or not. The message
            // afterwards makes the next click on the icon work at once.
            SetForegroundWindow(self.window);
            let chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, x, y, self.window, null());
            win::post(self.window, WM_NULL, 0, 0);
            DestroyMenu(menu);
            chosen
        };
        [Choice::Show, Choice::Stop, Choice::Exit].into_iter().find(|&choice| choice as i32 + 1 == chosen)
    }
}

/// The logo, and a dot at its lower right while something goes on.
fn draw(size: usize, status: Status, palette: &Palette, fonts: &Fonts) -> Picture {
    let mut picture = Picture::new(size);
    let size = size as f32;
    picture.draw(fonts, |c| draw_logo(c, 0.0, 0.0, size));
    let color = match status {
        Status::Idle => return picture,
        Status::Recording => palette.red,
        Status::Clicking | Status::Playing => palette.green,
    };
    let radius = size * 7.0 / 32.0;
    let middle = size - radius;
    // A gap sets the dot off the logo.
    picture.cut_circle(middle, middle, radius + size * 1.5 / 16.0);
    picture.draw(fonts, |c| c.circle(middle, middle, radius, color));
    picture
}

fn notify(message: NOTIFY_ICON_MESSAGE, data: &NOTIFYICONDATAW) -> bool {
    // SAFETY: the structure has its size in it.
    unsafe { Shell_NotifyIconW(message, data) != 0 }
}

fn destroy(icon: HICON) {
    if !icon.is_null() {
        // SAFETY: an icon of ours that nothing shows any more.
        unsafe { DestroyIcon(icon) };
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ui::GdiPlus;

    #[test]
    fn the_dot_shows_what_goes_on() {
        let _drawing = GdiPlus::start();
        let fonts = Fonts::new(1.0);
        for palette in [Palette::LIGHT, Palette::DARK] {
            let dot = |status| draw(32, status, &palette, &fonts).pixel(25, 25);
            assert_eq!(dot(Status::Recording), palette.red.argb());
            assert_eq!(dot(Status::Playing), palette.green.argb());
            assert_eq!(dot(Status::Clicking), palette.green.argb());
            assert_ne!(dot(Status::Idle), palette.green.argb());
        }
    }

    #[test]
    fn a_gap_sets_the_dot_off_the_logo() {
        let _drawing = GdiPlus::start();
        let picture = draw(32, Status::Playing, &Palette::DARK, &Fonts::new(1.0));
        assert_eq!(picture.pixel(25, 16) >> 24, 0, "between the logo and the dot");
        assert_eq!(picture.pixel(4, 16) >> 24, 0xFF, "on the logo");
        assert_eq!(picture.pixel(0, 0) >> 24, 0, "outside the rounded corner");
    }
}
