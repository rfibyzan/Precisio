//! The parts the window is made of: native controls that Precisio draws, and what is needed to draw them.
//!
//! Everything here belongs to the one thread that has the window. Nothing holds a borrow while it calls Windows,
//! because most calls send messages that come right back here.

use std::cell::{Cell, RefCell};
use std::ptr::null_mut;
use std::rc::Rc;

use precisio_core::hotkeys::HotkeyAction;
use precisio_core::settings::Theme;
use precisio_win32::now;
use windows_sys::Win32::Foundation::{ERROR_SUCCESS, HWND, LRESULT};
use windows_sys::Win32::Graphics::Gdi::{DC_BRUSH, GetStockObject, HDC, SetBkColor, SetDCBrushColor, SetTextColor};
use windows_sys::Win32::System::Registry::{HKEY_CURRENT_USER, RRF_RT_REG_DWORD, RegGetValueW};
use windows_sys::Win32::UI::Controls::{
    DRAWITEMSTRUCT, EM_SETLIMITTEXT, TOOLTIPS_CLASSW, TTF_IDISHWND, TTF_SUBCLASS, TTM_ADDTOOLW, TTM_DELTOOLW,
    TTM_UPDATETIPTEXTW, TTS_ALWAYSTIP, TTS_NOPREFIX, TTTOOLINFOW,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{GetKeyState, VK_DOWN, VK_LEFT, VK_RIGHT, VK_UP};
use windows_sys::Win32::UI::WindowsAndMessaging::*;
use windows_sys::core::BOOL;

mod access;
mod button;
mod canvas;
mod field;
mod fonts;
mod geometry;
mod hotkey_field;
mod icons;
mod key_field;
pub mod menu;
mod palette;
mod picture;
mod slider;
mod track;
pub mod win;

pub use access::name_changed;
pub use button::{Button, Look};
pub use canvas::{Align, Canvas, GdiPlus};
pub use field::{Field, FieldLook};
pub use fonts::{Fonts, Type};
pub use geometry::Rect;
pub use hotkey_field::{HOTKEY_CHOSEN, HOTKEY_LISTENING, HotkeyField, Tone};
pub use icons::{CapSize, Icon, MousePart, Sign, draw_cap, draw_chord, draw_logo, draw_mouse};
pub use key_field::{KEYS_CHOSEN, KeyField};
pub use palette::{Cap, Palette, Rgb};
pub use picture::Picture;
pub use slider::Slider;
pub use track::Track;

use crate::action::{Action, FieldRole};
use crate::strings;
use access::Access;

/// What a control stands on.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Surface {
    Page,
    Pane,
}

impl Surface {
    pub fn color(self, palette: &Palette) -> Rgb {
        match self {
            Surface::Page => palette.page,
            Surface::Pane => palette.pane,
        }
    }
}

/// The timer that runs while something moves.
pub const ANIMATION_TIMER: usize = 1;
const FRAME_MS: u32 = 10;

/// The controls in the window and how they look now.
pub struct Ui {
    pub window: HWND,
    pub(self) access: Access,
    scale: Cell<f32>,
    fonts: RefCell<Rc<Fonts>>,
    palette: Cell<Palette>,
    buttons: RefCell<Vec<&'static Button>>,
    tracks: RefCell<Vec<&'static Track>>,
    fields: RefCell<Vec<&'static Field>>,
    key_fields: RefCell<Vec<&'static KeyField>>,
    hotkey_fields: RefCell<Vec<&'static HotkeyField>>,
    /// How many controls were made, for the id of the next one.
    made: Cell<u16>,
    tooltip: HWND,
    /// Whether the window is the one the user works in.
    active: Cell<bool>,
    animating: Cell<bool>,
    quiet: Cell<bool>,
}

thread_local!(static UI: Cell<Option<&'static Ui>> = const { Cell::new(None) });

pub fn ui() -> &'static Ui {
    UI.get().expect("the window makes the Ui before any control")
}

/// The palette of a theme; the one for [`Theme::Windows`] follows the app mode the user picked in Windows.
pub fn palette_of(theme: Theme) -> Palette {
    match theme {
        Theme::Light => Palette::LIGHT,
        Theme::Dark => Palette::DARK,
        Theme::Windows if windows_mode("AppsUseLightTheme") == Some(0) => Palette::DARK,
        Theme::Windows => Palette::LIGHT,
    }
}

/// The palette of the taskbar, which has a mode of its own in Windows.
pub fn taskbar_palette() -> Palette {
    if windows_mode("SystemUsesLightTheme") == Some(1) { Palette::LIGHT } else { Palette::DARK }
}

fn windows_mode(name: &str) -> Option<u32> {
    let key = win::wide(r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
    let name = win::wide(name);
    let (mut mode, mut size) = (0u32, size_of::<u32>() as u32);
    // SAFETY: the texts end with zeros, and `size` is the size of `mode`.
    let result = unsafe {
        RegGetValueW(
            HKEY_CURRENT_USER,
            key.as_ptr(),
            name.as_ptr(),
            RRF_RT_REG_DWORD,
            null_mut(),
            (&raw mut mode).cast(),
            &mut size,
        )
    };
    (result == ERROR_SUCCESS).then_some(mode)
}

impl Ui {
    pub fn install(window: HWND, scale: f32, palette: Palette) -> &'static Ui {
        let ui = Box::leak(Box::new(Ui {
            window,
            access: Access::new(),
            scale: Cell::new(scale),
            fonts: RefCell::new(Rc::new(Fonts::new(scale))),
            palette: Cell::new(palette),
            buttons: RefCell::default(),
            tracks: RefCell::default(),
            fields: RefCell::default(),
            key_fields: RefCell::default(),
            hotkey_fields: RefCell::default(),
            made: Cell::new(0),
            tooltip: create_tooltip(window),
            active: Cell::new(true),
            animating: Cell::new(false),
            quiet: Cell::new(false),
        }));
        UI.set(Some(ui));
        win::register_class(key_field::CLASS, IDC_ARROW, Some(key_field::procedure));
        win::register_class(hotkey_field::CLASS, IDC_ARROW, Some(hotkey_field::procedure));
        ui
    }

    // ----- Making controls. They live as long as the program. The order they are made in is the order of Tab.

    pub fn button(&self, action: Action, look: Look, rect: Rect, surface: Surface, text: &str) -> &'static Button {
        self.button_in_group(action, look, rect, surface, text, true)
    }

    fn button_in_group(
        &self,
        action: Action,
        look: Look,
        rect: Rect,
        surface: Surface,
        text: &str,
        first: bool,
    ) -> &'static Button {
        let id = self.next_id();
        let style = (BS_OWNERDRAW | BS_NOTIFY) as u32 | if first { WS_GROUP } else { 0 };
        let hwnd = win::create_child(self.window, "BUTTON", text, style, id);
        let button = Box::leak(Box::new(Button::new(hwnd, action, look, rect, surface, text)));
        button.attach();
        if !button.is_choice() {
            // SAFETY: adds one flag to a window of ours. Of a row of choices, only the chosen one gets it.
            unsafe { SetWindowLongPtrW(hwnd, GWL_STYLE, GetWindowLongPtrW(hwnd, GWL_STYLE) | WS_TABSTOP as isize) };
        }

        self.buttons.borrow_mut().push(button);
        button
    }

    /// Buttons of which one is chosen. The arrow keys move among them.
    pub fn choices<const N: usize>(
        &self,
        surface: Surface,
        choices: [(Action, Look, Rect, &str); N],
    ) -> [&'static Button; N] {
        let mut first = true;
        choices.map(|(action, look, rect, text)| {
            self.button_in_group(action, look, rect, surface, text, std::mem::take(&mut first))
        })
    }

    /// A row of choices on one strip. `shares` says how the width is divided.
    pub fn segments<const N: usize>(
        &self,
        surface: Surface,
        rect: Rect,
        choices: [(Action, &str, f32); N],
    ) -> [&'static Button; N] {
        let inside = rect.inset(Track::PADDING);
        let whole: f32 = choices.iter().map(|(_, _, share)| share).sum();
        let mut x = inside.x;
        let buttons = self.choices(
            surface,
            choices.map(|(action, text, share)| {
                let width = inside.w * share / whole;
                x += width;
                (action, Look::Segment, Rect::new(x - width, inside.y, width, inside.h), text)
            }),
        );
        let track = Box::leak(Box::new(Track::new(rect, surface, buttons.to_vec())));
        buttons.iter().for_each(|button| button.join(track));
        self.tracks.borrow_mut().push(track);
        buttons
    }

    /// A text field for at most `limit` characters.
    #[expect(clippy::too_many_arguments, reason = "every field differs in all of them")]
    pub fn field(
        &self,
        role: FieldRole,
        look: FieldLook,
        name: &'static str,
        rect: Rect,
        surface: Surface,
        style: i32,
        limit: usize,
    ) -> &'static Field {
        let label = win::create_child(self.window, "STATIC", "", 0, 0xFFFF);
        let style = style as u32 | WS_TABSTOP | WS_GROUP;
        let edit = win::create_child(self.window, "EDIT", "", style, self.next_id());
        win::send(edit, EM_SETLIMITTEXT, limit, 0);
        let field = Box::leak(Box::new(Field::new(edit, label, role, look, name, rect, surface)));
        self.fields.borrow_mut().push(field);
        field
    }

    /// A field that takes a key from the keyboard. `list` is what its button does, which lists the other keys.
    pub fn key_field(&self, list: Action, name: &'static str, rect: Rect, surface: Surface) -> &'static KeyField {
        let hwnd = win::create_child(self.window, key_field::CLASS, name, WS_TABSTOP | WS_GROUP, self.next_id());
        let list = self.button(list, Look::KeyList { strong: false }, rect, surface, strings::CHOOSE_KEY);
        let field = Box::leak(Box::new(KeyField::new(hwnd, list, name, rect)));
        self.key_fields.borrow_mut().push(field);
        field.set_rect(rect);
        field
    }

    /// A field that takes a hotkey for `action`. `clear` is what its button does, where the hotkey may be left out.
    pub fn hotkey_field(
        &self,
        action: HotkeyAction,
        clear: Option<Action>,
        name: &'static str,
        rect: Rect,
    ) -> &'static HotkeyField {
        let hwnd = win::create_child(self.window, hotkey_field::CLASS, name, WS_TABSTOP | WS_GROUP, self.next_id());
        let clear = clear.map(|clear| {
            let end = Rect { x: rect.right() - HotkeyField::CLEAR_WIDTH, w: HotkeyField::CLEAR_WIDTH, ..rect };
            let look = Look::ClearKeys(Default::default());
            let button = self.button(clear, look, end, Surface::Page, &strings::choice(strings::CLEAR_HOTKEY, name));
            self.add_tooltip(button, strings::CLEAR_HOTKEY_TIP);
            button
        });
        let field = Box::leak(Box::new(HotkeyField::new(hwnd, action, clear, name, rect)));
        self.hotkey_fields.borrow_mut().push(field);
        field
    }

    fn next_id(&self) -> u16 {
        let made = self.made.get();
        self.made.set(made + 1);
        100 + made
    }

    /// Shows a tooltip over a part of the window that is no control, such as a name that was cut. No text, no
    /// tooltip. `id` tells such parts apart.
    pub fn set_area_tooltip(&self, id: usize, rect: Rect, text: &str) {
        let mut text = win::wide(text);
        let tool = TTTOOLINFOW {
            cbSize: size_of::<TTTOOLINFOW>() as u32,
            uFlags: TTF_SUBCLASS,
            hwnd: self.window,
            uId: id,
            rect: rect.physical(self.scale()),
            lpszText: text.as_mut_ptr(),
            ..Default::default()
        };
        win::send(self.tooltip, TTM_DELTOOLW, 0, &raw const tool as isize);
        if text.len() > 1 {
            win::send(self.tooltip, TTM_ADDTOOLW, 0, &raw const tool as isize);
        }
    }

    /// The tooltip of a button without a label is its name.
    pub fn add_tooltip(&self, button: &Button, text: &str) {
        self.tooltip_message(TTM_ADDTOOLW, button, text);
    }

    pub fn set_tooltip(&self, button: &Button, text: &str) {
        self.tooltip_message(TTM_UPDATETIPTEXTW, button, text);
    }

    fn tooltip_message(&self, message: u32, button: &Button, text: &str) {
        let mut text = win::wide(text);
        let tool = TTTOOLINFOW {
            cbSize: size_of::<TTTOOLINFOW>() as u32,
            uFlags: TTF_IDISHWND | TTF_SUBCLASS,
            hwnd: self.window,
            uId: button.hwnd as usize,
            lpszText: text.as_mut_ptr(),
            ..Default::default()
        };
        win::send(self.tooltip, message, 0, &raw const tool as isize);
    }

    // ----- Finding controls again

    pub fn button_with(&self, hwnd: HWND) -> Option<&'static Button> {
        self.buttons.borrow().iter().copied().find(|button| button.hwnd == hwnd)
    }

    pub fn field_with(&self, hwnd: HWND) -> Option<&'static Field> {
        self.fields.borrow().iter().copied().find(|field| field.edit == hwnd)
    }

    pub fn key_field_with(&self, hwnd: HWND) -> Option<&'static KeyField> {
        self.key_fields.borrow().iter().copied().find(|field| field.hwnd == hwnd)
    }

    pub fn hotkey_field_with(&self, hwnd: HWND) -> Option<&'static HotkeyField> {
        self.hotkey_fields.borrow().iter().copied().find(|field| field.hwnd == hwnd)
    }

    /// The field whose frame or number is at a point of the window: the frame is larger than the EDIT in it.
    pub fn field_at(&self, x: i32, y: i32) -> Option<&'static Field> {
        let (x, y) = (x as f32 / self.scale(), y as f32 / self.scale());
        self.fields
            .borrow()
            .iter()
            .copied()
            .find(|field| field.rect().contains(x, y) && win::is_visible(field.edit) && win::is_enabled(field.edit))
    }

    // ----- How things look

    pub fn scale(&self) -> f32 {
        self.scale.get()
    }

    pub fn fonts(&self) -> Rc<Fonts> {
        self.fonts.borrow().clone()
    }

    pub fn palette(&self) -> Palette {
        self.palette.get()
    }

    pub fn measure<T>(&self, measure: impl FnOnce(&Canvas) -> T) -> T {
        Canvas::measuring(self.scale(), &self.fonts(), measure)
    }

    pub fn is_active(&self) -> bool {
        self.active.get()
    }

    pub fn set_active(&self, active: bool) {
        self.active.set(active);
        self.repaint_all();
    }

    pub fn set_palette(&self, palette: Palette) {
        self.palette.set(palette);
        let fields = self.fields.borrow().clone();
        fields.iter().for_each(|field| field.follow_theme());
        self.repaint_all();
    }

    /// Makes everything as large as another monitor needs it.
    pub fn set_scale(&self, scale: f32) {
        self.scale.set(scale);
        self.fonts.replace(Rc::new(Fonts::new(scale)));
        self.place_all();
    }

    pub fn place_all(&self) {
        self.buttons.borrow().iter().for_each(|button| button.place());
        // A field sends messages when its font changes, so the list is not kept borrowed meanwhile.
        let fields = self.fields.borrow().clone();
        fields.iter().for_each(|field| field.place());
        self.key_fields.borrow().iter().for_each(|field| field.place());
        self.hotkey_fields.borrow().iter().for_each(|field| field.place());
        self.repaint_all();
    }

    /// Repaints a part of the window, given in design pixels.
    pub fn repaint(&self, area: Rect) {
        win::invalidate_part(self.window, &area.physical(self.scale()));
    }

    pub fn repaint_all(&self) {
        win::invalidate(self.window);
        self.buttons.borrow().iter().for_each(|button| win::invalidate(button.hwnd));
        self.fields.borrow().iter().for_each(|field| win::invalidate(field.edit));
        self.key_fields.borrow().iter().for_each(|field| win::invalidate(field.hwnd));
        self.hotkey_fields.borrow().iter().for_each(|field| win::invalidate(field.hwnd));
    }

    /// What the window draws for its controls: strips, frames and the ring around the button with the focus.
    pub fn draw(&self, c: &Canvas) {
        self.tracks.borrow().iter().for_each(|track| track.draw(c));
        self.fields.borrow().iter().for_each(|field| field.draw(c));
        if self.shows_focus()
            && let Some((ring, corner)) = self.button_with(win::focused()).and_then(Button::ring)
        {
            c.outline(ring, corner, 2.0, self.palette().ink);
        }
    }

    // ----- Messages of the window that are about controls

    pub fn draw_item(&self, item: &DRAWITEMSTRUCT) {
        if let Some(button) = self.button_with(item.hwndItem) {
            button.draw(item);
        }
    }

    /// Answers `WM_CTLCOLOREDIT` and `WM_CTLCOLORSTATIC`.
    pub fn color_edit(&self, dc: HDC, hwnd: HWND) -> Option<LRESULT> {
        let (ink, back) = self.field_with(hwnd)?.colors();
        // SAFETY: the brush is a stock object.
        unsafe {
            SetTextColor(dc, ink.colorref());
            SetBkColor(dc, back.colorref());
            SetDCBrushColor(dc, back.colorref());
            Some(GetStockObject(DC_BRUSH) as LRESULT)
        }
    }

    /// Follows the focus of a button. Gives back what to do when an arrow key brought it to another choice.
    pub fn button_focus_changed(&self, button: &Button, focused: bool) -> Option<Action> {
        if let Some((ring, _)) = button.ring() {
            self.repaint(ring.inset(-1.0));
        }

        // SAFETY: no pointers.
        let arrow = [VK_LEFT, VK_RIGHT, VK_UP, VK_DOWN].iter().any(|&key| unsafe { GetKeyState(key.into()) } < 0);
        (focused && arrow && button.is_choice() && !button.is_checked()).then_some(button.action)
    }

    /// Whether the focus shows: it does once the keyboard is used, and no longer after a click.
    pub fn shows_focus(&self) -> bool {
        win::send(self.window, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS as isize == 0
    }

    pub fn hide_focus(&self) {
        if self.shows_focus() {
            win::send(self.window, WM_CHANGEUISTATE, (UISF_HIDEFOCUS << 16 | UIS_SET) as usize, 0);
        }
    }

    /// Runs `change` without telling the program that fields changed.
    fn quietly(&self, change: impl FnOnce()) {
        let before = self.quiet.replace(true);
        change();
        self.quiet.set(before);
    }

    pub fn is_quiet(&self) -> bool {
        self.quiet.get()
    }

    // ----- Motion

    /// Whether Windows shows animations. When it does not, nothing here moves either.
    pub fn animates(&self) -> bool {
        let mut enabled: BOOL = 1;
        // SAFETY: `enabled` is what this setting is written to.
        unsafe { SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, (&raw mut enabled).cast(), 0) };
        enabled != 0
    }

    /// Paints frame after frame for as long as something moves.
    pub fn animate(&self) {
        if !self.animating.replace(true) {
            // SAFETY: the window handles the timer.
            unsafe { SetTimer(self.window, ANIMATION_TIMER, FRAME_MS, None) };
        }
    }

    /// One frame. `more` tells whether something outside the controls still moves.
    pub fn frame(&self, more: bool) {
        // Checked before painting, so the frame after the last movement shows where everything ends up.
        let now = now();
        let mut moving = more;
        for button in self.buttons.borrow().iter().filter(|button| button.is_moving(now)) {
            moving = true;
            win::invalidate(button.hwnd);
        }

        for track in self.tracks.borrow().iter().filter(|track| track.is_moving(now)) {
            moving = true;
            track.repaint();
        }

        if !moving {
            self.animating.set(false);
            // SAFETY: the timer set above.
            unsafe { KillTimer(self.window, ANIMATION_TIMER) };
            self.buttons.borrow().iter().for_each(|button| win::invalidate(button.hwnd));
        }
    }
}

fn create_tooltip(owner: HWND) -> HWND {
    let style = WS_POPUP | TTS_ALWAYSTIP | TTS_NOPREFIX;
    // SAFETY: a class of Windows, without a text.
    unsafe {
        CreateWindowExW(
            WS_EX_TOPMOST,
            TOOLTIPS_CLASSW,
            std::ptr::null(),
            style,
            CW_USEDEFAULT,
            CW_USEDEFAULT,
            CW_USEDEFAULT,
            CW_USEDEFAULT,
            owner,
            null_mut(),
            null_mut(),
            std::ptr::null(),
        )
    }
}
