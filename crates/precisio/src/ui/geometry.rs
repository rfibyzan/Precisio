use windows_sys::Win32::Foundation::RECT;

/// A box in design pixels: what the drawings in docs/design measure, at 96 DPI.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Rect {
    pub x: f32,
    pub y: f32,
    pub w: f32,
    pub h: f32,
}

impl Rect {
    pub const fn new(x: f32, y: f32, w: f32, h: f32) -> Rect {
        Rect { x, y, w, h }
    }

    pub fn right(&self) -> f32 {
        self.x + self.w
    }

    pub fn bottom(&self) -> f32 {
        self.y + self.h
    }

    pub fn center(&self) -> (f32, f32) {
        (self.x + self.w / 2.0, self.y + self.h / 2.0)
    }

    /// The box `by` pixels smaller on each side; a negative number makes it larger.
    pub fn inset(&self, by: f32) -> Rect {
        Rect::new(self.x + by, self.y + by, self.w - 2.0 * by, self.h - 2.0 * by)
    }

    pub fn contains(&self, x: f32, y: f32) -> bool {
        x >= self.x && x < self.right() && y >= self.y && y < self.bottom()
    }

    /// The same box in pixels of a monitor. Edges are rounded on their own, so boxes that touch still do.
    pub fn physical(&self, scale: f32) -> RECT {
        let px = |value: f32| (value * scale).round() as i32;
        RECT { left: px(self.x), top: px(self.y), right: px(self.right()), bottom: px(self.bottom()) }
    }
}
