use std::cell::{Cell, RefCell};

use precisio_core::input::{KeyChord, MouseButton};
use precisio_core::settings::Theme;
use precisio_core::time::Time;
use precisio_core::view::Tween;
use precisio_win32::now;
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::UI::Controls::{
    BST_CHECKED, DRAWITEMSTRUCT, ODS_DISABLED, ODS_FOCUS, ODS_NOFOCUSRECT, ODS_SELECTED, WM_MOUSELEAVE,
};
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{TME_LEAVE, TRACKMOUSEEVENT, TrackMouseEvent};
use windows_sys::Win32::UI::Shell::{DefSubclassProc, SetWindowSubclass};
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use super::access::{self, Role};
use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::hotkey_field::Edge;
use super::icons::{CapSize, Icon, MousePart, Sign, chord_width, draw_chord, draw_mouse};
use super::palette::{Palette, Rgb};
use super::track::Track;
use super::{Surface, ui, win};
use crate::action::Action;
use crate::strings;

/// How a button is drawn, and what it is to a screen reader.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Look {
    /// A tab in the title bar. The window draws the line under the current one.
    Tab,
    /// One of a row of choices in a [`Track`].
    Segment,
    /// One of the pictures to choose a mouse button from, with or without its name below.
    Mouse { button: MouseButton, named: bool },
    /// One of the pictures to choose a theme from.
    Theme(Theme),
    /// The button the page is about: blue to start, red to stop.
    Run { icon: Icon, key: Option<KeyChord>, stop: bool },
    /// The blue button of a dialog.
    Primary,
    /// A button with an edge, maybe with an icon before the label and a hotkey after it.
    Plain { icon: Option<Icon>, key: Option<KeyChord> },
    /// A button with an edge, and what a step works with before the label.
    Sign(Sign),
    /// An icon alone. Its name shows as a tooltip.
    Tool { icon: Icon, on: bool },
    /// Shows the current choice and opens a menu of them.
    Select,
    /// The end of a [`super::KeyField`], which opens the list of keys. `strong` while the field has the focus.
    KeyList { strong: bool },
    /// The end of a [`super::HotkeyField`], which clears it.
    ClearKeys(Edge),
    /// A label with a switch at the end of its row. All of the row switches it.
    Switch,
}

const HOVER: Time = Time::from_millis(150);
const SWITCH: Time = Time::from_millis(250);

/// A native button that Precisio draws. Windows takes care of the focus, the keyboard and screen readers.
pub struct Button {
    pub hwnd: HWND,
    pub action: Action,
    rect: Cell<Rect>,
    surface: Surface,
    look: Cell<Look>,
    text: RefCell<String>,
    checked: Cell<bool>,
    track: Cell<Option<&'static Track>>,
    hot: Cell<bool>,
    /// 0 with the pointer elsewhere, 1 with it on the button.
    hover: Cell<Tween>,
    /// 0 off, 1 on.
    knob: Cell<Tween>,
}

/// What the drawing of a button depends on right now.
struct State {
    hover: f32,
    pressed: bool,
    disabled: bool,
    ring: bool,
}

impl Look {
    fn role(self) -> Option<Role> {
        match self {
            Look::Tab | Look::Segment | Look::Mouse { .. } | Look::Theme(_) => Some(Role::Radio),
            Look::Switch => Some(Role::Checkbox),
            _ => None,
        }
    }

    /// Whether the ring of the focus goes around the button. Where it has no room there, the button draws it inside.
    fn corner_outside(self) -> Option<f32> {
        match self {
            Look::Tab | Look::Segment | Look::Tool { .. } | Look::KeyList { .. } | Look::ClearKeys(_) => None,
            Look::Run { .. } => Some(10.0),
            _ => Some(8.0),
        }
    }
}

impl Button {
    pub(super) fn new(hwnd: HWND, action: Action, look: Look, rect: Rect, surface: Surface, text: &str) -> Button {
        Button {
            hwnd,
            action,
            rect: Cell::new(rect),
            surface,
            look: Cell::new(look),
            text: RefCell::new(text.to_string()),
            checked: Cell::new(false),
            track: Cell::new(None),
            hot: Cell::new(false),
            hover: Cell::new(Tween::at(0.0)),
            knob: Cell::new(Tween::at(0.0)),
        }
    }

    pub(super) fn attach(&'static self) {
        if let Some(role) = self.look.get().role() {
            ui().access.set_role(self.hwnd, role);
        }

        // SAFETY: the button lives as long as the program, so the pointer stays valid.
        unsafe { SetWindowSubclass(self.hwnd, Some(procedure), 1, self as *const Button as usize) };
    }

    pub(super) fn join(&self, track: &'static Track) {
        self.track.set(Some(track));
    }

    pub fn rect(&self) -> Rect {
        self.rect.get()
    }

    pub fn set_rect(&self, rect: Rect) {
        if self.rect.replace(rect) != rect {
            self.place();
        }
    }

    pub(super) fn place(&self) {
        win::place(self.hwnd, &self.rect.get().physical(ui().scale()));
        win::invalidate(self.hwnd);
    }

    pub fn show(&self, visible: bool) {
        if win::is_visible(self.hwnd) != visible {
            win::show(self.hwnd, visible);
        }
    }

    pub fn enable(&self, enabled: bool) {
        if !enabled {
            self.set_hot(false);
        }

        win::enable(self.hwnd, enabled);
    }

    pub fn is_checked(&self) -> bool {
        self.checked.get()
    }

    /// Whether one key press reaches it: with others in a group, only the chosen one is a stop for Tab.
    pub fn is_choice(&self) -> bool {
        self.look.get().role() == Some(Role::Radio)
    }

    pub fn check(&self, checked: bool) {
        if self.checked.replace(checked) == checked {
            return;
        }

        if self.is_choice() {
            // SAFETY: changes one flag of a window of ours.
            unsafe {
                let style = GetWindowLongPtrW(self.hwnd, GWL_STYLE) & !(WS_TABSTOP as isize);
                let stop = if checked { WS_TABSTOP as isize } else { 0 };
                SetWindowLongPtrW(self.hwnd, GWL_STYLE, style | stop);
            }
        }

        let mut knob = self.knob.get();
        // Only what the user switches here moves; a value from elsewhere is just there.
        let moves = win::focused() == self.hwnd && ui().animates();
        knob.head_for(f64::from(checked), now(), if moves { SWITCH } else { Time::ZERO });
        self.knob.set(knob);
        if checked && let Some(track) = self.track.get() {
            track.choose(self.rect.get(), moves);
        }

        access::state_changed(self.hwnd);
        self.repaint();
    }

    pub fn set_look(&self, look: Look) {
        if self.look.replace(look) != look {
            win::invalidate(self.hwnd);
        }
    }

    /// The label, which screen readers read too.
    pub fn set_text(&self, text: &str) {
        self.set_text_and_name(text, text);
    }

    /// The label, and the fuller name for who cannot see what is around the button.
    pub fn set_text_and_name(&self, text: &str, name: &str) {
        if *self.text.borrow() != text {
            text.clone_into(&mut self.text.borrow_mut());
            win::invalidate(self.hwnd);
        }

        if win::text_of(self.hwnd) != name {
            win::set_text(self.hwnd, name);
        }
    }

    /// Lets screen readers say what the button is a choice of: "Mouse button: Left".
    pub fn set_name_of_choice(&self, of: &str) {
        win::set_text(self.hwnd, &strings::choice(of, &self.text.borrow()));
    }

    fn set_hot(&self, hot: bool) {
        if self.hot.replace(hot) == hot {
            return;
        }

        let mut hover = self.hover.get();
        hover.head_for(f64::from(hot), now(), if ui().animates() { HOVER } else { Time::ZERO });
        self.hover.set(hover);
        self.repaint();
    }

    pub(super) fn is_moving(&self, now: Time) -> bool {
        self.hover.get().is_moving(now) || self.knob.get().is_moving(now)
    }

    fn repaint(&self) {
        win::invalidate(self.hwnd);
        if self.is_moving(now()) {
            ui().animate();
        }
    }

    /// The box of the ring around a button that has the focus, and its corner.
    pub(super) fn ring(&self) -> Option<(Rect, f32)> {
        let corner = self.look.get().corner_outside()?;
        Some((self.rect.get().inset(-4.0), corner + 3.0))
    }

    /// Answers `WM_DRAWITEM`.
    pub(super) fn draw(&self, item: &DRAWITEMSTRUCT) {
        let (ui, now) = (ui(), now());
        let palette = ui.palette();
        let state = State {
            hover: self.hover.get().value(now) as f32,
            pressed: item.itemState & ODS_SELECTED != 0,
            disabled: item.itemState & ODS_DISABLED != 0,
            ring: item.itemState & ODS_FOCUS != 0 && item.itemState & ODS_NOFOCUSRECT == 0,
        };
        let surface = self.surface.color(&palette);
        // The tab the user is on stays readable while a run keeps the tabs from changing.
        let is_title = self.look.get() == Look::Tab && self.checked.get();
        let colors = if state.disabled && !is_title { palette.dimmed(surface) } else { palette };
        let area = self.rect.get().physical(ui.scale());
        let fonts = ui.fonts();
        Canvas::buffered(item.hDC, &area, (item.rcItem.left, item.rcItem.top), ui.scale(), &fonts, |c| {
            c.fill(self.rect.get(), surface);
            self.paint(c, &colors, surface, &state, now);
        });
    }

    fn paint(&self, c: &Canvas, p: &Palette, surface: Rgb, state: &State, now: Time) {
        let rect = self.rect.get();
        let (x, y) = rect.center();
        let text = self.text.borrow();
        let checked = self.checked.get();
        let hover = state.hover;
        let label = |ink: Rgb| {
            let style = if checked { Type::STRONG } else { Type::BODY };
            c.text(&text, rect, style, ink, Align::Center);
        };

        // The face of a button with an edge.
        let face = if state.pressed { p.track } else { p.pane.toward(p.track, 0.7 * hover) };
        match self.look.get() {
            Look::Tab => {
                let ink = if checked && ui().is_active() { p.ink } else { p.muted.toward(p.ink, hover) };
                c.text(&text, rect, if checked { Type::TITLE } else { Type::TAB }, ink, Align::Center);
            }
            Look::Segment => {
                c.fill(rect, p.track);
                if let Some(track) = self.track.get() {
                    let edge = if p.dark { p.raised } else { p.line };
                    c.round_box(track.pill(now), 6.0, p.raised, 1.0, edge);
                }

                label(if checked { p.ink } else { p.muted.toward(p.ink, hover) });
            }
            Look::Mouse { button, named } => {
                self.paint_tile(c, p, face);
                let ink = if checked { p.blue } else { p.muted.toward(p.ink, hover) };
                if matches!(button, MouseButton::X1 | MouseButton::X2) {
                    c.text(&text, rect, Type::SMALL_STRONG, ink, Align::Center);
                } else if named {
                    draw_mouse(c, x, rect.y + 29.0, 36.0, MousePart::Button(button), 1.5, ink);
                    self.paint_tile_name(c, p, 61.0, &text);
                } else {
                    draw_mouse(c, x, y, 24.0, MousePart::Button(button), 1.5, ink);
                }
            }
            Look::Theme(theme) => {
                self.paint_tile(c, p, face);
                paint_window_picture(c, p, x - 24.0, rect.y + 12.0, theme);
                self.paint_tile_name(c, p, 67.0, &text);
            }
            Look::Run { icon, key, stop } => {
                let (base, ink) = if stop { (p.stop, Rgb::WHITE) } else { (p.blue, p.on_blue) };
                let ink = if state.disabled { p.on_blue } else { ink };
                let fill = base.toward(p.ink, if state.pressed { 0.22 } else { 0.12 * hover });
                c.round(rect, if rect.h > 50.0 { 10.0 } else { 8.0 }, fill);
                let style = if rect.h > 50.0 { Type::ACTION } else { Type::STRONG };
                self.paint_run_label(c, p, &text, style, icon, key, stop, ink);
            }
            Look::Primary => {
                c.round(rect, 8.0, p.blue.toward(p.ink, if state.pressed { 0.22 } else { 0.12 * hover }));
                c.text(&text, rect, Type::STRONG, p.on_blue, Align::Center);
            }
            Look::Plain { icon, key } => {
                c.round_box(rect, 8.0, face, 1.0, p.line);
                let ink = if icon == Some(Icon::Record) { p.red } else { p.ink };
                let Some(icon) = icon else {
                    c.text(&text, rect, Type::BODY, p.ink, Align::Center);
                    return;
                };
                // A button with a hotkey is one of the main ones: its label is stronger.
                let style = if key.is_some() { Type::STRONG } else { Type::BODY };
                icon.draw(c, rect.x + 12.0, y - 8.0, 16.0, ink);
                let end = c.text_at(&text, rect.x + 34.0, y, style, p.ink);
                let room = rect.right() - 10.0 - (end + 10.0);
                if let Some(key) = key.filter(|key| chord_width(c, key, CapSize::HINT) <= room) {
                    draw_chord(c, &key, end + 10.0, y - 12.5, rect.right(), CapSize::HINT, &p.cap);
                }
            }
            Look::Sign(sign) => {
                c.round_box(rect, 8.0, face, 1.0, p.line);
                sign.draw(c, rect.x + 8.0, y - 13.0, &p.cap);
                c.text_at(&text, rect.x + 46.0, y, Type::BODY, p.ink);
            }
            Look::Tool { icon, on } => {
                let close = self.action == Action::Close;
                let mut back = if on { p.track } else { surface.toward(p.track, hover) };
                let mut ink = if on { p.ink } else { p.muted.toward(p.ink, hover) };
                if icon == Icon::Trash {
                    ink = p.red;
                }

                if state.pressed {
                    back = p.track.toward(p.ink, 0.12);
                } else if close {
                    back = surface.toward(p.stop, hover);
                    ink = p.muted.toward(Rgb::WHITE, hover);
                }

                if state.pressed && close {
                    (back, ink) = (p.stop.toward(p.ink, 0.22), Rgb::WHITE);
                }

                c.round(rect, 7.0, back);
                icon.draw(c, x - 8.0, y - 8.0, 16.0, ink);
            }
            Look::Select => {
                c.round_box(rect, 7.0, p.field.toward(p.track, 0.7 * hover), 1.0, p.control);
                let room = Rect::new(rect.x + 12.0, rect.y, rect.w - 40.0, rect.h);
                c.text(&text, room, Type::BODY, p.ink, Align::Left);
                Icon::ChevronDown.draw(c, rect.right() - 26.0, y - 8.0, 16.0, p.muted);
            }
            Look::KeyList { strong } => {
                let (width, line) = if strong { (2.0, p.ink) } else { (1.0, p.control) };
                let whole = Rect::new(rect.x - 20.0, rect.y, rect.w + 20.0, rect.h);
                c.round_box(whole, 7.0, p.field.toward(p.track, 0.7 * hover), width, line);
                c.vertical_line(rect.x, rect.y + width, rect.h - 2.0 * width, p.line);
                Icon::ChevronDown.draw(c, x - 8.0, y - 8.0, 16.0, p.muted);
            }
            Look::ClearKeys(edge) => {
                edge.draw(c, p, Rect::new(rect.x - 20.0, rect.y, rect.w + 20.0, rect.h));
                Icon::Close.draw(c, x - 8.0, y - 7.0, 14.0, p.muted.toward(p.ink, hover));
            }
            Look::Switch => {
                c.text_at(&text, rect.x, y, Type::BODY, p.ink);
                let on = self.knob.get().value(now) as f32;
                let back = p.control.toward(p.blue, on);
                let strip = Rect::new(rect.right() - 38.0, y - 11.0, 38.0, 22.0);
                c.round(strip, 11.0, back.toward(p.ink, 0.12 * hover));
                c.circle(strip.x + 11.0 + 16.0 * on, y, 8.0, Rgb::WHITE.toward(p.on_blue, on));
            }
        }

        if state.ring && self.look.get().corner_outside().is_none() {
            c.outline(rect, 6.0, 2.0, p.ink);
        }
    }

    fn paint_tile(&self, c: &Canvas, p: &Palette, face: Rgb) {
        if self.checked.get() {
            c.round_box(self.rect.get(), 9.0, p.soft, 2.0, p.blue);
        } else {
            c.round_box(self.rect.get(), 9.0, face, 1.0, p.line);
        }
    }

    fn paint_tile_name(&self, c: &Canvas, p: &Palette, middle: f32, text: &str) {
        let rect = self.rect.get();
        let (style, ink) = if self.checked.get() { (Type::SMALL_STRONG, p.ink) } else { (Type::SMALL, p.muted) };
        c.text(text, Rect::new(rect.x, rect.y + middle - 12.0, rect.w, 24.0), style, ink, Align::Center);
    }

    /// An icon, the label and a key, together in the middle. The key goes first when there is no room.
    #[expect(clippy::too_many_arguments, reason = "all of it belongs to one line of text")]
    fn paint_run_label(
        &self,
        c: &Canvas,
        p: &Palette,
        text: &str,
        style: Type,
        icon: Icon,
        key: Option<KeyChord>,
        stop: bool,
        ink: Rgb,
    ) {
        let rect = self.rect.get();
        let (_, y) = rect.center();
        let start = 16.0 + 8.0 + c.width(text, style);
        let key = key.map(|key| (key, chord_width(c, &key, CapSize::HINT)));
        let key = key.filter(|(_, width)| start + 10.0 + width <= rect.w - 16.0);
        let width = start + key.map_or(0.0, |(_, width)| 10.0 + width);
        let left = rect.x + (rect.w - width) / 2.0;
        icon.draw(c, left, y - 8.0, 16.0, ink);
        let end = c.text_at(text, left + 24.0, y, style, ink);
        if let Some((key, _)) = key {
            draw_chord(c, &key, end + 10.0, y - 12.5, rect.right(), CapSize::HINT, &p.cap_on_run(stop));
        }
    }
}

/// A small window in the colours of a theme; half and half for the one that follows Windows.
fn paint_window_picture(c: &Canvas, p: &Palette, x: f32, y: f32, theme: Theme) {
    let (light, dark) = ((Rgb(0xF1F4F9), Rgb(0x1F57E7), Rgb(0xB4BECD)), (Rgb(0x151B25), Rgb(0x75A4FF), Rgb(0x4A566B)));
    let whole = Rect::new(x, y, 48.0, 34.0);
    let half = Rect::new(x + 24.0, y, 24.0, 34.0);
    let draw = |(page, bar, text): (Rgb, Rgb, Rgb), part: Rect| {
        c.round_within(whole, 5.0, part, page);
        let left = part.x + if part.x == x { 6.0 } else { 3.0 };
        let room = part.right() - left;
        c.round(Rect::new(left, y + 7.0, room - 6.0, 3.0), 1.5, bar);
        c.round(Rect::new(left, y + 15.0, room - 9.0, 3.0), 1.5, text);
        c.round(Rect::new(left, y + 23.0, room - 7.0, 3.0), 1.5, text);
    };
    match theme {
        Theme::Light => draw(light, whole),
        Theme::Dark => draw(dark, whole),
        Theme::Windows => {
            draw(light, Rect::new(x, y, 24.0, 34.0));
            draw(dark, half);
        }
    }

    c.outline(whole, 5.0, 1.0, p.control);
}

unsafe extern "system" fn procedure(
    hwnd: HWND,
    message: u32,
    wparam: WPARAM,
    lparam: LPARAM,
    _id: usize,
    data: usize,
) -> LRESULT {
    // SAFETY: `attach` passed a button that lives as long as the program.
    let button = unsafe { &*(data as *const Button) };
    // SAFETY: passes the message on as it came.
    let default = |message| unsafe { DefSubclassProc(hwnd, message, wparam, lparam) };
    match message {
        WM_MOUSEMOVE => {
            // While it is held down, the button hears about the pointer outside it too. And after a tap, touch
            // leaves the pointer where it was, where the hover colour would stay.
            let (x, y) = win::point_of(lparam);
            let area = win::client_rect(hwnd);
            // SAFETY: no arguments.
            let touch = unsafe { GetMessageExtraInfo() } as usize & 0xFFFF_FF00 == 0xFF51_5700;
            let over = x >= 0 && y >= 0 && x < area.right && y < area.bottom;
            if over && !touch && !button.hot.get() {
                let mut track = TRACKMOUSEEVENT {
                    cbSize: size_of::<TRACKMOUSEEVENT>() as u32,
                    dwFlags: TME_LEAVE,
                    hwndTrack: hwnd,
                    dwHoverTime: 0,
                };
                // SAFETY: `track` is ours.
                unsafe { TrackMouseEvent(&mut track) };
            }

            button.set_hot(over && !touch);
        }
        WM_MOUSELEAVE => button.set_hot(false),
        // Every click counts as one, however fast they come.
        WM_LBUTTONDBLCLK => return default(WM_LBUTTONDOWN),
        // Lets the arrow keys move within a row of choices.
        WM_GETDLGCODE if button.is_choice() => return (DLGC_BUTTON | DLGC_RADIOBUTTON) as LRESULT,
        // Where screen readers look for the check mark.
        BM_GETSTATE if button.checked.get() => return default(message) | BST_CHECKED as LRESULT,
        BM_GETCHECK => return LRESULT::from(button.checked.get()),
        // Drawn in one go, so there is nothing to erase.
        WM_ERASEBKGND => return 1,
        _ => {}
    }

    default(message)
}

/// Whether a window handle is that of `button`.
impl PartialEq<HWND> for Button {
    fn eq(&self, hwnd: &HWND) -> bool {
        self.hwnd == *hwnd && !hwnd.is_null()
    }
}
