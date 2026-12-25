//! The pictures: icons on a grid of 16, keyboard keys, the mouse, and the logo. All drawn here, so they are sharp at
//! every scale and take the colours of the theme.

use precisio_core::input::{KeyChord, MouseButton, ScrollDirection};
use precisio_core::macros::StepKind;

use super::canvas::{Align, Canvas};
use super::fonts::Type;
use super::geometry::Rect;
use super::palette::{Cap, Palette, Rgb};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Icon {
    Settings,
    Pin,
    Minimize,
    Close,
    Play,
    Stop,
    Record,
    Target,
    ChevronDown,
    ChevronRight,
    Plus,
    Clock,
    Pointer,
    Repeat,
    Shift,
    Text,
    NewFile,
    Folder,
    Save,
    Copy,
    Trash,
    Warning,
    Check,
}

/// The line of icons beside regular text.
const LINE: f32 = 1.5;

impl Icon {
    /// Draws the icon `size` wide with its top left corner at `x`, `y`.
    pub fn draw(self, c: &Canvas, x: f32, y: f32, size: f32, ink: Rgb) {
        let u = size / 16.0;
        let at = |(px, py): (f32, f32)| (x + px * u, y + py * u);
        let line = |points: &[(f32, f32)]| {
            let points: Vec<_> = points.iter().map(|&point| at(point)).collect();
            c.lines(&points, LINE, ink);
        };
        let shape = |points: &[(f32, f32)], soft: f32| {
            let points: Vec<_> = points.iter().map(|&point| at(point)).collect();
            c.polygon(&points, soft * u, ink);
        };
        let ring = |px: f32, py: f32, r: f32| c.arc((x + px * u, y + py * u), r * u, 0.0, 360.0, LINE, ink);
        match self {
            Icon::Settings => {
                line(&[(2.0, 5.0), (4.5, 5.0)]);
                line(&[(7.5, 5.0), (14.0, 5.0)]);
                line(&[(2.0, 11.0), (8.5, 11.0)]);
                line(&[(11.5, 11.0), (14.0, 11.0)]);
                ring(6.0, 5.0, 1.5);
                ring(10.0, 11.0, 1.5);
            }
            Icon::Pin => {
                line(&[(5.0, 2.5), (11.0, 2.5)]);
                line(&[(6.5, 2.5), (6.5, 7.0), (4.5, 9.5), (11.5, 9.5), (9.5, 7.0), (9.5, 2.5)]);
                line(&[(8.0, 9.5), (8.0, 13.5)]);
            }
            Icon::Minimize => line(&[(3.0, 8.0), (13.0, 8.0)]),
            Icon::Close => {
                line(&[(4.0, 4.0), (12.0, 12.0)]);
                line(&[(12.0, 4.0), (4.0, 12.0)]);
            }
            Icon::Play => shape(&[(5.6, 3.7), (12.2, 8.0), (5.6, 12.3)], 0.7),
            Icon::Stop => shape(&[(4.8, 4.8), (11.2, 4.8), (11.2, 11.2), (4.8, 11.2)], 0.8),
            Icon::Record => c.circle(x + 8.0 * u, y + 8.0 * u, 5.0 * u, ink),
            Icon::Target => {
                ring(8.0, 8.0, 5.0);
                line(&[(8.0, 1.0), (8.0, 4.5)]);
                line(&[(8.0, 11.5), (8.0, 15.0)]);
                line(&[(1.0, 8.0), (4.5, 8.0)]);
                line(&[(11.5, 8.0), (15.0, 8.0)]);
            }
            Icon::ChevronDown => line(&[(4.0, 6.0), (8.0, 10.0), (12.0, 6.0)]),
            Icon::ChevronRight => line(&[(6.0, 4.0), (10.0, 8.0), (6.0, 12.0)]),
            Icon::Plus => {
                line(&[(8.0, 3.0), (8.0, 13.0)]);
                line(&[(3.0, 8.0), (13.0, 8.0)]);
            }
            Icon::Clock => {
                ring(8.0, 8.0, 6.0);
                line(&[(8.0, 4.5), (8.0, 8.0), (10.5, 9.5)]);
            }
            Icon::Pointer => line(&[
                (4.0, 2.5),
                (4.0, 12.5),
                (6.7, 10.0),
                (8.5, 14.0),
                (10.2, 13.2),
                (8.5, 9.3),
                (12.0, 9.3),
                (4.0, 2.5),
            ]),
            Icon::Repeat => {
                c.arc((x + 8.0 * u, y + 8.0 * u), 5.5 * u, 0.0, -327.0, LINE, ink);
                line(&[(13.0, 2.0), (13.0, 5.3), (9.7, 5.3)]);
            }
            Icon::Shift => line(&[
                (8.0, 2.5),
                (13.5, 8.0),
                (10.5, 8.0),
                (10.5, 13.0),
                (5.5, 13.0),
                (5.5, 8.0),
                (2.5, 8.0),
                (8.0, 2.5),
            ]),
            Icon::Text => {
                line(&[(3.0, 3.5), (13.0, 3.5)]);
                line(&[(8.0, 3.5), (8.0, 13.0)]);
            }
            Icon::NewFile => {
                line(&[(4.0, 2.0), (9.5, 2.0), (12.5, 5.0), (12.5, 14.0), (4.0, 14.0), (4.0, 2.0)]);
                line(&[(9.5, 2.0), (9.5, 5.0), (12.5, 5.0)]);
            }
            Icon::Folder => {
                line(&[(2.0, 4.0), (6.5, 4.0), (8.0, 5.5), (14.0, 5.5), (14.0, 13.0), (2.0, 13.0), (2.0, 4.0)]);
            }
            Icon::Save => {
                line(&[(3.0, 3.0), (11.0, 3.0), (13.0, 5.0), (13.0, 13.0), (3.0, 13.0), (3.0, 3.0)]);
                line(&[(5.5, 3.0), (5.5, 6.0), (10.0, 6.0)]);
                line(&[(5.5, 13.0), (5.5, 9.5), (10.5, 9.5), (10.5, 13.0)]);
            }
            Icon::Copy => {
                line(&[(6.0, 6.0), (13.0, 6.0), (13.0, 13.0), (6.0, 13.0), (6.0, 6.0)]);
                line(&[(10.0, 6.0), (10.0, 3.0), (3.0, 3.0), (3.0, 10.0), (6.0, 10.0)]);
            }
            Icon::Trash => {
                line(&[(3.0, 4.5), (13.0, 4.5)]);
                line(&[(6.0, 4.5), (6.0, 2.5), (10.0, 2.5), (10.0, 4.5)]);
                line(&[(4.5, 4.5), (5.0, 13.5), (11.0, 13.5), (11.5, 4.5)]);
            }
            Icon::Warning => {
                line(&[(8.0, 2.5), (14.5, 13.5), (1.5, 13.5), (8.0, 2.5)]);
                line(&[(8.0, 6.5), (8.0, 9.5)]);
                c.circle(x + 8.0 * u, y + 11.5 * u, 0.85, ink);
            }
            Icon::Check => line(&[(3.5, 8.5), (6.5, 11.5), (12.5, 4.5)]),
        }
    }
}

/// How large a drawn key is.
#[derive(Clone, Copy, Debug)]
pub struct CapSize {
    pub height: f32,
    /// The key is this wide unless its name needs more.
    pub least: f32,
    /// What the name has beside it, left and right together.
    pub padding: f32,
    pub text: Type,
}

impl CapSize {
    /// Inside a field or a step.
    pub const KEY: CapSize = CapSize { height: 27.0, least: 28.0, padding: 14.0, text: Type::SMALL_STRONG };
    /// Beside a button's label.
    pub const HINT: CapSize = CapSize { height: 25.0, least: 28.0, padding: 14.0, text: Type::TINY_STRONG };
    /// For a combination too long for the others.
    const TIGHT: CapSize = CapSize { height: 25.0, least: 22.0, padding: 8.0, text: Type::TINY_STRONG };

    /// The largest size in which a combination fits: a long one takes smaller keys before it loses some.
    pub fn fitting(c: &Canvas, chord: &KeyChord, room: f32) -> CapSize {
        let fits = |size: &CapSize| chord_width(c, chord, *size) <= room;
        [CapSize::KEY, CapSize::HINT].into_iter().find(fits).unwrap_or(CapSize::TIGHT)
    }

    /// The width of a key with this name.
    pub fn width(&self, c: &Canvas, name: &str) -> f32 {
        (c.width(name, self.text) + self.padding).ceil().max(self.least)
    }
}

/// An empty key: its face, over an edge that shows below it. Gives back the face.
fn draw_blank_cap(c: &Canvas, cap: Rect, colors: &Cap) -> Rect {
    let face = Rect::new(cap.x, cap.y, cap.w, cap.h - 2.0);
    c.round(cap, 5.0, colors.edge);
    c.round_box(face, 5.0, colors.face, 1.0, colors.line);
    face
}

/// Draws one key and gives back its right edge.
pub fn draw_cap(c: &Canvas, name: &str, x: f32, y: f32, size: CapSize, colors: &Cap) -> f32 {
    let width = size.width(c, name);
    let face = draw_blank_cap(c, Rect::new(x, y, width, size.height), colors);
    c.text(name, face, size.text, colors.ink, Align::Center);
    x + width
}

/// The space between two keys of a combination.
const CAP_GAP: f32 = 4.0;

pub fn chord_width(c: &Canvas, chord: &KeyChord, size: CapSize) -> f32 {
    let keys = chord.keys();
    keys.iter().map(|key| size.width(c, &key.name())).sum::<f32>() + CAP_GAP * (keys.len() as f32 - 1.0)
}

/// How many keys stand before the "…" when a combination is wider than `room`; `None` when it needs none. The last
/// key always shows: it is the one that the others change.
fn keys_before_gap(widths: &[f32], gap: f32, room: f32) -> Option<usize> {
    let (last, others) = widths.split_last()?;
    let all = widths.iter().sum::<f32>() + CAP_GAP * others.len() as f32;
    if others.is_empty() || all <= room + 0.5 {
        return None;
    }

    let mut left = room + 0.5 - last - CAP_GAP - gap;
    let fits = |width: &&f32| {
        left -= *width + CAP_GAP;
        left >= 0.0
    };
    Some(others.iter().take_while(fits).count())
}

/// Draws the keys of a combination up to `right`. When they do not all fit, "…" stands for some before the last.
/// Gives back where it ends.
pub fn draw_chord(c: &Canvas, chord: &KeyChord, x: f32, y: f32, right: f32, size: CapSize, colors: &Cap) -> f32 {
    let names: Vec<_> = chord.keys().iter().map(|key| key.name()).collect();
    let widths: Vec<_> = names.iter().map(|name| size.width(c, name)).collect();
    let gap = keys_before_gap(&widths, c.width("…", size.text), right - x);
    let (mut left, mut end) = (x, x);
    for (index, name) in names.iter().enumerate() {
        if gap == Some(index) {
            left = c.text_at("…", left, y + size.height / 2.0, size.text, colors.ink) + CAP_GAP;
        }

        if gap.is_none_or(|gap| index < gap || index + 1 == names.len()) {
            end = draw_cap(c, name, left, y, size, colors);
            left = end + CAP_GAP;
        }
    }

    end
}

/// What a step works with, when it is not a key: drawn on a key of its own, so all steps look alike.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Sign {
    Icon(Icon),
    Mouse(MousePart),
    Letter(&'static str),
}

impl Sign {
    pub const WIDTH: f32 = 30.0;

    /// The sign of a kind of step, where there is no step yet to look at.
    pub fn of(kind: StepKind) -> Sign {
        match kind {
            StepKind::Wait => Sign::Icon(Icon::Clock),
            StepKind::Click => Sign::Mouse(MousePart::Button(MouseButton::Left)),
            StepKind::Scroll => Sign::Mouse(MousePart::Wheel(ScrollDirection::Down)),
            StepKind::Move => Sign::Icon(Icon::Pointer),
            StepKind::Key => Sign::Letter("A"),
            StepKind::Text => Sign::Icon(Icon::Text),
            StepKind::Repeat => Sign::Icon(Icon::Repeat),
            StepKind::HoldWhile => Sign::Icon(Icon::Shift),
        }
    }

    /// A mouse button; the side buttons are easier to read than to draw.
    pub fn button(button: MouseButton) -> Sign {
        match button {
            MouseButton::X1 => Sign::Letter("X1"),
            MouseButton::X2 => Sign::Letter("X2"),
            _ => Sign::Mouse(MousePart::Button(button)),
        }
    }

    /// Draws the sign on a key as large as [`CapSize::KEY`] and gives back its right edge.
    pub fn draw(self, c: &Canvas, x: f32, y: f32, colors: &Cap) -> f32 {
        let face = draw_blank_cap(c, Rect::new(x, y, Sign::WIDTH, CapSize::KEY.height), colors);
        let (middle, center) = face.center();
        match self {
            Sign::Icon(icon) => icon.draw(c, middle - 7.5, center - 7.5, 15.0, colors.ink),
            Sign::Mouse(part) => draw_mouse(c, middle, center, 17.0, part, 1.3, colors.ink),
            Sign::Letter(text) => c.text(text, face, CapSize::KEY.text, colors.ink, Align::Center),
        }

        face.right()
    }
}

/// What is lit on a drawn mouse.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum MousePart {
    Button(MouseButton),
    Wheel(ScrollDirection),
}

/// A mouse `height` tall around a point, with the button that is used filled.
pub fn draw_mouse(c: &Canvas, x: f32, y: f32, height: f32, lit: MousePart, line: f32, ink: Rgb) {
    let width = height * 0.68;
    let body = Rect::new(x - width / 2.0, y - height / 2.0, width, height);
    let split = height * 0.42;
    let half = |left: f32| Rect::new(left, body.y, width / 2.0, split);
    let middle = matches!(lit, MousePart::Button(MouseButton::Middle) | MousePart::Wheel(_));
    match lit {
        MousePart::Button(MouseButton::Left) => c.round_within(body, width / 2.0, half(body.x), ink),
        MousePart::Button(MouseButton::Right) => c.round_within(body, width / 2.0, half(x), ink),
        MousePart::Button(MouseButton::Middle) => {
            let (w, h) = ((height * 0.17).max(3.0), height * 0.2);
            c.round(Rect::new(x - w / 2.0, body.y + split / 2.0 - h / 2.0, w, h), w / 2.0, ink);
        }
        MousePart::Wheel(direction) => {
            // An arrow the way the wheel turns.
            let (cy, r) = (body.y + split / 2.0, height * 0.1);
            let (dx, dy) = match direction {
                ScrollDirection::Up => (0.0, -1.0),
                ScrollDirection::Down => (0.0, 1.0),
                ScrollDirection::Left => (-1.0, 0.0),
                ScrollDirection::Right => (1.0, 0.0),
            };
            let point =
                |along: f32, across: f32| (x + (dx * along - dy * across) * r, cy + (dy * along + dx * across) * r);
            c.polygon(&[point(0.9, 0.0), point(-0.5, 1.2), point(-0.5, -1.2)], 0.3, ink);
        }
        MousePart::Button(MouseButton::X1 | MouseButton::X2) => {}
    }

    c.outline(body, width / 2.0, line, ink);
    if !middle {
        c.lines(&[(x, body.y + 1.0), (x, body.y + split)], line, ink);
    }

    c.lines(&[(body.x + 1.0, body.y + split), (body.right() - 1.0, body.y + split)], line, ink);
}

/// The logo, the same in both themes: a "P" with a square corner and an open bowl, and a target's dot in the bowl. It is
/// 256 units wide; every edge of the "P" is rounded to whole pixels, so its strokes stay
/// sharp at 16 pixels. tools/logo/New-PrecisioIcon.ps1 draws the same for the icon of the program.
pub fn draw_logo(c: &Canvas, x: f32, y: f32, size: f32) {
    let scale = c.scale();
    let box_size = (size * scale).round();
    let pixels = |units: f32| (units * box_size / 256.0).round_ties_even();
    let (stroke, dot) = (pixels(24.0).max(2.0), pixels(18.0).max(1.0));
    let (width, height, bowl) = (2.0 * pixels(69.0), 2.0 * pixels(90.0), 2.0 * pixels(62.0));
    let left = (x * scale).round() + ((box_size - width) / 2.0).trunc();
    let top = (y * scale).round() + ((box_size - height) / 2.0).trunc();

    // The middle of each stroke, in pixels.
    let half = stroke / 2.0;
    let (stem, upper, lower) = (left + half, top + half, top + bowl - half);
    let radius = (lower - upper) / 2.0;
    let turn = left + width - half - radius;
    let open = (left + stroke + dot + half).min(turn);

    let at = |x: f32, y: f32| (x / scale, y / scale);
    let line = stroke / scale;
    c.round_gradient(Rect::new(x, y, size, size), size * 62.0 / 256.0, Rgb(0x3B82F6), Rgb(0x1D4ED8));
    c.lines(&[at(stem, top + height - half), at(stem, upper), at(turn, upper)], line, Rgb::WHITE);
    c.arc(at(turn, upper + radius), radius / scale, 270.0, 180.0, line, Rgb::WHITE);
    c.lines(&[at(turn, lower), at(open, lower)], line, Rgb::WHITE);
    let (x, y) = at(left + width / 2.0, top + bowl / 2.0);
    c.circle(x, y, dot / scale, Rgb::WHITE);
}

impl Palette {
    /// The keys on a run button: blue to start, red to stop.
    pub fn cap_on_run(&self, stop: bool) -> Cap {
        if stop { Cap::ON_RED } else { self.cap_on_blue }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_combination_that_fits_shows_every_key() {
        assert_eq!(keys_before_gap(&[30.0, 30.0, 30.0], 10.0, 98.0), None);
    }

    #[test]
    fn a_combination_that_is_too_long_loses_keys_before_the_last_one() {
        // 30 + 4 + 10 + 4 + 50 = 98
        assert_eq!(keys_before_gap(&[30.0, 30.0, 30.0, 50.0], 10.0, 98.0), Some(1));
        assert_eq!(keys_before_gap(&[30.0, 30.0, 30.0, 50.0], 10.0, 97.0), Some(0));
        assert_eq!(keys_before_gap(&[30.0, 30.0, 30.0, 50.0], 10.0, 132.0), Some(2));
    }

    #[test]
    fn a_single_key_is_never_replaced() {
        assert_eq!(keys_before_gap(&[80.0], 10.0, 40.0), None);
    }
}
