//! A menu in the colours of the window; those of Windows stay light in the dark theme. Its entries are in a native
//! LISTBOX that Precisio draws, so the focus and screen readers find a real list. Its own message loop moves the
//! highlight as the menus of Windows do, and ends with a choice, Esc, Alt, a click elsewhere, or another window.

use std::cell::{Cell, OnceCell};
use std::ptr::{null, null_mut};
use std::rc::Rc;

use precisio_core::view::{NavigationKey, letter_target, menu_target};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, RECT, WPARAM};
use windows_sys::Win32::Graphics::Dwm::{
    DWMWA_BORDER_COLOR, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND, DwmSetWindowAttribute,
};
use windows_sys::Win32::Graphics::Gdi::{
    BeginPaint, DC_BRUSH, EndPaint, GetMonitorInfoW, GetStockObject, HDC, MONITOR_DEFAULTTONEAREST, MONITORINFO,
    MonitorFromPoint, PAINTSTRUCT, SetDCBrushColor,
};
use windows_sys::Win32::UI::Controls::{DRAWITEMSTRUCT, MEASUREITEMSTRUCT, ODS_SELECTED, SetWindowTheme};
use windows_sys::Win32::UI::HiDpi::GetSystemMetricsForDpi;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::*;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::icons::{Icon, Sign};
use super::{ui, win};

const CLASS: &str = "Precisio.Menu";
const PADDING: f32 = 5.0;
/// The space a line between two entries takes.
const LINE: f32 = 9.0;
/// A longer menu scrolls.
const MOST: f32 = 400.0;
/// Between the menu and the button it belongs to.
const GAP: f32 = 4.0;

#[derive(Clone, Debug)]
pub struct Entry {
    text: String,
    sign: Option<Sign>,
    shortcut: &'static str,
    enabled: bool,
    checked: bool,
    line_above: bool,
}

impl Entry {
    pub fn new(text: impl Into<String>) -> Entry {
        Entry { text: text.into(), sign: None, shortcut: "", enabled: true, checked: false, line_above: false }
    }

    pub fn sign(self, sign: Sign) -> Entry {
        Entry { sign: Some(sign), ..self }
    }

    /// The keys that do the same, at the right edge.
    pub fn shortcut(self, shortcut: &'static str) -> Entry {
        Entry { shortcut, ..self }
    }

    pub fn enabled(self, enabled: bool) -> Entry {
        Entry { enabled, ..self }
    }

    pub fn checked(self, checked: bool) -> Entry {
        Entry { checked, ..self }
    }

    /// Parts it from the entry before.
    pub fn line_above(self, line_above: bool) -> Entry {
        Entry { line_above, ..self }
    }

    fn row_height(&self) -> f32 {
        if self.sign.is_some() { 36.0 } else { 32.0 }
    }

    fn height(&self) -> f32 {
        self.row_height() + if self.line_above { LINE } else { 0.0 }
    }
}

/// Where a menu opens. It goes to the other side where it does not fit.
#[derive(Clone, Copy, Debug)]
pub enum Place {
    /// Below a button, given in design pixels of the window, and at least as wide.
    Below(Rect),
    Above(Rect),
    /// With its corner at a point of the screen.
    At((i32, i32)),
}

struct Menu {
    hwnd: Cell<HWND>,
    list: Cell<HWND>,
    entries: Vec<Entry>,
    enabled: Vec<bool>,
    has_checks: bool,
    /// Whether Windows draws no border, as before Windows 11.
    own_border: Cell<bool>,
    /// How many entries fit in view.
    page: Cell<usize>,
    done: Cell<bool>,
    chosen: Cell<Option<usize>>,
}

thread_local! {
    static REGISTERED: OnceCell<()> = const { OnceCell::new() };
    static OPEN: Cell<Option<Rc<Menu>>> = const { Cell::new(None) };
}

fn open_menu() -> Option<Rc<Menu>> {
    let menu = OPEN.take();
    OPEN.set(menu.clone());
    menu
}

pub fn is_open() -> bool {
    open_menu().is_some()
}

/// Whether a window is the open menu: while it is, the main window keeps looking active.
pub fn is_menu(hwnd: HWND) -> bool {
    open_menu().is_some_and(|menu| menu.hwnd.get() == hwnd)
}

/// Opens a menu, with the entry `current` highlighted, and waits for a choice.
pub fn open(place: Place, entries: Vec<Entry>, current: Option<usize>) -> Option<usize> {
    if entries.is_empty() || is_open() {
        return None;
    }

    REGISTERED.with(|registered| {
        registered.get_or_init(|| win::register_class_with(CLASS, IDC_ARROW, Some(procedure), CS_DROPSHADOW));
    });
    let focus = win::focused();
    let menu = Rc::new(Menu {
        hwnd: Cell::new(null_mut()),
        list: Cell::new(null_mut()),
        enabled: entries.iter().map(|entry| entry.enabled).collect(),
        has_checks: entries.iter().any(|entry| entry.checked),
        entries,
        own_border: Cell::new(false),
        page: Cell::new(1),
        done: Cell::new(false),
        chosen: Cell::new(None),
    });
    OPEN.set(Some(menu.clone()));
    menu.create(place, current);
    menu.work();
    OPEN.set(None);
    // SAFETY: a window of ours.
    unsafe { DestroyWindow(menu.hwnd.get()) };
    // The menus of Windows leave the focus where it was; this one took it for its list.
    if win::is_visible(focus) {
        win::focus(focus);
    }

    menu.chosen.get()
}

impl Menu {
    fn text_left(&self) -> f32 {
        if self.entries.iter().any(|entry| entry.sign.is_some()) {
            49.0
        } else if self.has_checks {
            32.0
        } else {
            10.0
        }
    }

    fn create(&self, place: Place, current: Option<usize>) {
        let ui = ui();
        let scale = ui.scale();
        let px = |value: f32| (value * scale).round() as i32;
        let widest = ui.measure(|c| {
            let width = |entry: &Entry| {
                let shortcut =
                    if entry.shortcut.is_empty() { 0.0 } else { 24.0 + c.width(entry.shortcut, Type::SMALL) };
                self.text_left() + c.width(&entry.text, Type::BODY) + shortcut + 14.0
            };
            self.entries.iter().map(width).fold(0.0, f32::max)
        });
        // Each entry is rounded on its own, so the list is exactly as high as they are.
        let content: i32 = self.entries.iter().map(|entry| px(entry.height())).sum();
        let frame = 2 * px(PADDING);
        let whole = (content + frame).min(px(MOST));

        let corner = |x: f32, y: f32| win::to_screen(ui.window, (px(x), px(y)));
        let (left, above, below, least) = match place {
            Place::Below(rect) | Place::Above(rect) => {
                let (left, above) = corner(rect.x, rect.y - GAP);
                (left, above, corner(rect.x, rect.bottom() + GAP).1, rect.w)
            }
            Place::At((x, y)) => (x, y, y, 0.0),
        };
        let mut monitor = MONITORINFO { cbSize: size_of::<MONITORINFO>() as u32, ..Default::default() };
        // SAFETY: `monitor` is ours, and has its size in it.
        unsafe {
            let at = MonitorFromPoint(POINT { x: left, y: above }, MONITOR_DEFAULTTONEAREST);
            GetMonitorInfoW(at, &mut monitor);
        }
        let work = monitor.rcWork;
        let (room_above, room_below) = (above - work.top, work.bottom - below);
        let goes_below = match place {
            Place::Above(_) => whole > room_above && room_below > room_above,
            _ => whole <= room_below || room_below >= room_above,
        };
        let height = whole.min(if goes_below { room_below } else { room_above });
        let top = if goes_below { below } else { above - height };
        let scrolls = height - frame < content;
        // SAFETY: takes and returns plain numbers.
        let bar = unsafe { GetSystemMetricsForDpi(SM_CXVSCROLL, (scale * 96.0).round() as u32) };
        let width = px(least).max(px(widest.ceil()) + frame + if scrolls { bar } else { 0 });
        let left = left.min(work.right - width).max(work.left);
        self.page.set(((height - frame) / px(self.entries[0].row_height())).max(1) as usize);

        let hwnd = win::create_popup(CLASS, WS_EX_TOOLWINDOW, ui.window, [left, top, width, height]);
        self.hwnd.set(hwnd);
        self.round_corners();
        let style = WS_VISIBLE | WS_VSCROLL | (LBS_OWNERDRAWVARIABLE | LBS_HASSTRINGS | LBS_NOINTEGRALHEIGHT) as u32;
        let list = win::create_child(hwnd, "LISTBOX", "", style, 1);
        self.list.set(list);
        let theme = win::wide(if ui.palette().dark { "DarkMode_Explorer" } else { "Explorer" });
        // SAFETY: the name ends with a zero.
        unsafe { SetWindowTheme(list, theme.as_ptr(), null()) };
        let inside = px(PADDING);
        win::place(list, &RECT { left: inside, top: inside, right: width - inside, bottom: height - inside });
        for entry in &self.entries {
            win::send(list, LB_ADDSTRING, 0, win::wide(&entry.text).as_ptr() as LPARAM);
        }

        // As in the menus of Windows, nothing is highlighted before the pointer or a key moves, except a value.
        self.highlight(current.filter(|&current| self.enabled[current]));
        // SAFETY: a window of ours.
        unsafe {
            ShowWindow(hwnd, SW_SHOW);
            SetForegroundWindow(hwnd);
        }
        win::focus(list);
    }

    fn round_corners(&self) {
        let (corners, border) = (DWMWCP_ROUND, ui().palette().line.colorref());
        // SAFETY: each value goes with its size.
        unsafe {
            let hwnd = self.hwnd.get();
            let size = size_of::<u32>() as u32;
            let attribute = DWMWA_WINDOW_CORNER_PREFERENCE as u32;
            let refused = DwmSetWindowAttribute(hwnd, attribute, (&raw const corners).cast(), size) < 0;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR as u32, (&raw const border).cast(), size);
            self.own_border.set(refused);
        }
    }

    fn work(&self) {
        let mut message = MSG::default();
        while !self.done.get() {
            // SAFETY: `message` is ours.
            unsafe {
                if GetMessageW(&mut message, null_mut(), 0, 0) <= 0 {
                    // The program ends: the main loop has to hear it too.
                    PostQuitMessage(message.wParam as i32);
                    return;
                }

                if !win::is_own_input(message.message) && !self.takes(&message) {
                    TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
            }
        }
    }

    fn close(&self, chosen: Option<usize>) {
        if !self.done.replace(true) {
            self.chosen.set(chosen);
        }
    }

    /// Whether the menu took care of a message, which then goes nowhere else.
    fn takes(&self, message: &MSG) -> bool {
        let on_list = message.hwnd == self.list.get();
        let inside = on_list || message.hwnd == self.hwnd.get();
        match message.message {
            WM_LBUTTONDOWN | WM_RBUTTONDOWN | WM_MBUTTONDOWN | WM_XBUTTONDOWN | WM_LBUTTONDBLCLK | WM_RBUTTONDBLCLK => {
                // A choice counts when the button comes up. A click elsewhere closes the menu and does nothing else.
                if !inside {
                    self.close(None);
                }

                true
            }
            WM_NCLBUTTONDOWN | WM_NCRBUTTONDOWN | WM_NCMBUTTONDOWN if !inside => {
                self.close(None);
                true
            }
            WM_LBUTTONUP | WM_RBUTTONUP => {
                if let Some(entry) = self.entry_at(message.lParam).filter(|_| on_list) {
                    self.close(Some(entry));
                }

                inside
            }
            WM_MOUSEMOVE if on_list => {
                self.highlight(self.entry_at(message.lParam));
                true
            }
            WM_KEYDOWN if inside => self.key(message.wParam as VIRTUAL_KEY),
            WM_SYSKEYDOWN => {
                self.close(None);
                true
            }
            WM_CHAR if inside => {
                let texts: Vec<&str> = self.entries.iter().map(|entry| entry.text.as_str()).collect();
                if let Some(letter) = char::from_u32(message.wParam as u32) {
                    self.highlight(letter_target(letter, self.current(), &texts, &self.enabled));
                }

                true
            }
            _ => false,
        }
    }

    /// Keys that are not for the menu go on, so that letters become `WM_CHAR`.
    fn key(&self, key: VIRTUAL_KEY) -> bool {
        let target = match key {
            VK_ESCAPE => {
                self.close(None);
                return true;
            }
            VK_RETURN | VK_SPACE => {
                if let Some(current) = self.current().filter(|&current| self.enabled[current]) {
                    self.close(Some(current));
                }

                return true;
            }
            VK_TAB | VK_LEFT | VK_RIGHT => return true,
            VK_UP => NavigationKey::Up,
            VK_DOWN => NavigationKey::Down,
            VK_HOME => NavigationKey::Home,
            VK_END => NavigationKey::End,
            VK_PRIOR => NavigationKey::PageUp,
            VK_NEXT => NavigationKey::PageDown,
            _ => return false,
        };
        self.highlight(menu_target(target, self.current(), &self.enabled, self.page.get()));
        true
    }

    fn current(&self) -> Option<usize> {
        usize::try_from(win::send(self.list.get(), LB_GETCURSEL, 0, 0)).ok()
    }

    fn highlight(&self, entry: Option<usize>) {
        if let Some(entry) = entry.filter(|_| entry != self.current()) {
            win::send(self.list.get(), LB_SETCURSEL, entry, 0);
        }
    }

    /// The entry at a point of the list, if it can be chosen. A line between entries belongs to none.
    fn entry_at(&self, point: LPARAM) -> Option<usize> {
        let found = win::send(self.list.get(), LB_ITEMFROMPOINT, 0, point) as usize;
        let index = win::low_word(found) as usize;
        if win::high_word(found) != 0 || !*self.enabled.get(index)? {
            return None;
        }

        let mut row = RECT::default();
        win::send(self.list.get(), LB_GETITEMRECT, index, &raw mut row as LPARAM);
        let line = if self.entries[index].line_above { (LINE * ui().scale()) as i32 } else { 0 };
        (win::point_of(point).1 >= row.top + line).then_some(index)
    }

    fn paint(&self) {
        let hwnd = self.hwnd.get();
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: `paint` is ours, and the painting ends below.
        let dc = unsafe { BeginPaint(hwnd, &mut paint) };
        let (ui, area) = (ui(), win::client_rect(hwnd));
        let p = ui.palette();
        Canvas::buffered(dc, &area, (0, 0), ui.scale(), &ui.fonts(), |c| {
            let whole = Rect::new(0.0, 0.0, area.right as f32 / ui.scale(), area.bottom as f32 / ui.scale());
            c.fill(whole, p.pane);
            if self.own_border.get() {
                c.outline(whole, 0.0, 1.0, p.line);
            }
        });
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(hwnd, &paint) };
    }

    fn draw_entry(&self, item: &DRAWITEMSTRUCT) {
        let Some(entry) = self.entries.get(item.itemID as usize) else { return };
        let ui = ui();
        let (scale, area) = (ui.scale(), item.rcItem);
        let px = |value: i32| value as f32 / scale;
        let mut row = Rect::new(px(area.left), px(area.top), px(area.right - area.left), px(area.bottom - area.top));
        Canvas::buffered(item.hDC, &area, (area.left, area.top), scale, &ui.fonts(), |c| {
            let palette = ui.palette();
            let p = if entry.enabled { palette } else { palette.dimmed(palette.pane) };
            c.fill(row, p.pane);
            if entry.line_above {
                c.horizontal_line(row.x + 7.0, row.y + 4.0, row.w - 14.0, p.line);
                row = Rect::new(row.x, row.y + LINE, row.w, row.h - LINE);
            }

            if item.itemState & ODS_SELECTED != 0 && entry.enabled {
                c.round(row, 6.0, p.soft);
            }

            let (_, middle) = row.center();
            if let Some(sign) = entry.sign {
                sign.draw(c, row.x + 7.0, middle - 13.5, &p.cap);
            }

            if entry.checked {
                Icon::Check.draw(c, row.x + 9.0, middle - 8.0, 16.0, p.ink);
            }

            let room = Rect::new(row.x + self.text_left(), row.y, row.w - self.text_left() - 10.0, row.h);
            c.text(entry.shortcut, room, Type::SMALL, p.muted, Align::Right);
            c.text(&entry.text, room, Type::BODY, p.ink, Align::Left);
        });
    }
}

unsafe extern "system" fn procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    if let Some(menu) = open_menu() {
        match message {
            WM_MEASUREITEM => {
                // SAFETY: with this message, Windows passes the address of this structure, valid during the call.
                let item = unsafe { &mut *(lparam as *mut MEASUREITEMSTRUCT) };
                let height = menu.entries.get(item.itemID as usize).map_or(0.0, Entry::height);
                item.itemHeight = (height * ui().scale()).round() as u32;
                return 1;
            }
            WM_DRAWITEM => {
                // SAFETY: as above.
                menu.draw_entry(unsafe { &*(lparam as *const DRAWITEMSTRUCT) });
                return 1;
            }
            WM_CTLCOLORLISTBOX => {
                // SAFETY: the brush is a stock object.
                return unsafe {
                    SetDCBrushColor(wparam as HDC, ui().palette().pane.colorref());
                    GetStockObject(DC_BRUSH) as LRESULT
                };
            }
            WM_PAINT => {
                menu.paint();
                return 0;
            }
            WM_ERASEBKGND => return 1,
            WM_ACTIVATE if win::low_word(wparam) == WA_INACTIVE => menu.close(None),
            WM_CANCELMODE => menu.close(None),
            _ => {}
        }
    }

    // SAFETY: passes the message on as it came.
    unsafe { DefWindowProcW(hwnd, message, wparam, lparam) }
}
