//! Keys, mouse buttons, screen positions, and the input Precisio sends.

mod action;
mod chord;
mod chord_builder;
mod key;

pub use action::{INPUT_TAG, InputAction, InputRejected, InputSimulator, WHEEL_DELTA, batch};
pub use chord::KeyChord;
pub use chord_builder::ChordBuilder;
pub use key::{Key, keys};

/// A point in physical screen pixels, in virtual-screen coordinates.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct ScreenPoint {
    pub x: i32,
    pub y: i32,
}

impl ScreenPoint {
    pub const fn new(x: i32, y: i32) -> ScreenPoint {
        ScreenPoint { x, y }
    }
}

/// Bounds of the virtual screen (all monitors) in physical pixels.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct VirtualScreen {
    pub left: i32,
    pub top: i32,
    pub width: i32,
    pub height: i32,
}

/// A point in the 0..=65535 space that absolute `SendInput` mouse input uses.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct NormalizedPoint {
    pub x: i32,
    pub y: i32,
}

impl NormalizedPoint {
    pub const MAX: i32 = 65535;
}

impl VirtualScreen {
    /// Converts a pixel to the normalized space of `MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`. Rounds up so
    /// that Windows' reverse mapping (n * size / 65536, rounded down) lands on the same pixel rather than the one
    /// before it.
    pub fn normalize(&self, point: ScreenPoint) -> NormalizedPoint {
        fn axis(offset: i64, size: i64) -> i32 {
            let normalized = (offset * 65536 + size - 1) / size;
            normalized.clamp(0, NormalizedPoint::MAX as i64) as i32
        }

        NormalizedPoint {
            x: axis(point.x as i64 - self.left as i64, self.width as i64),
            y: axis(point.y as i64 - self.top as i64, self.height as i64),
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum MouseButton {
    Left,
    Right,
    Middle,
    X1,
    X2,
}

/// Which way a key or mouse button goes.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Direction {
    Down,
    Up,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum ClickType {
    Single,
    Double,
}

impl ClickType {
    pub fn count(self) -> u32 {
        match self {
            ClickType::Single => 1,
            ClickType::Double => 2,
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum ScrollDirection {
    Up,
    Down,
    Left,
    Right,
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Windows maps a normalized coordinate back to a pixel as n * size / 65536 (rounded down).
    fn to_pixel(normalized: i32, origin: i32, size: i32) -> i32 {
        origin + (normalized as i64 * size as i64 / 65536) as i32
    }

    fn screen(left: i32, top: i32, width: i32, height: i32) -> VirtualScreen {
        VirtualScreen { left, top, width, height }
    }

    #[test]
    fn top_left_of_virtual_screen_maps_to_zero() {
        assert_eq!(screen(-1920, 0, 3840, 1080).normalize(ScreenPoint::new(-1920, 0)), NormalizedPoint { x: 0, y: 0 });
    }

    #[test]
    fn every_column_round_trips_to_the_same_pixel() {
        for (left, width) in [(0, 1366), (0, 1920), (-1920, 3840), (0, 2560), (-2560, 7680)] {
            for x in left..left + width {
                let normalized = screen(left, 0, width, 1080).normalize(ScreenPoint::new(x, 0));
                assert_eq!(to_pixel(normalized.x, left, width), x);
            }
        }
    }

    #[test]
    fn every_row_round_trips_on_a_screen_above_the_primary_monitor() {
        for y in -1440..1080 {
            let normalized = screen(0, -1440, 2560, 2520).normalize(ScreenPoint::new(0, y));
            assert_eq!(to_pixel(normalized.y, -1440, 2520), y);
        }
    }

    #[test]
    fn points_outside_the_virtual_screen_are_clamped() {
        assert_eq!(
            screen(0, 0, 1920, 1080).normalize(ScreenPoint::new(5000, -50)),
            NormalizedPoint { x: NormalizedPoint::MAX, y: 0 }
        );
    }
}
