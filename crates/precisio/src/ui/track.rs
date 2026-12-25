use std::cell::Cell;

use precisio_core::time::Time;
use precisio_core::view::Tween;
use precisio_win32::now;

use super::geometry::Rect;
use super::{Surface, ui, win};
use crate::ui::button::Button;
use crate::ui::canvas::Canvas;

const SLIDE: Time = Time::from_millis(250);

/// A row of choices on one strip. The pill behind the chosen one slides when the user picks another.
pub struct Track {
    rect: Rect,
    surface: Surface,
    buttons: Vec<&'static Button>,
    left: Cell<Tween>,
    right: Cell<Tween>,
    middle: (f32, f32),
}

impl Track {
    /// The space between the edge of the strip and the pill.
    pub const PADDING: f32 = 3.0;

    pub(super) fn new(rect: Rect, surface: Surface, buttons: Vec<&'static Button>) -> Track {
        let inside = rect.inset(Track::PADDING);
        let still = |value: f32| Cell::new(Tween::at(f64::from(value)));
        Track { rect, surface, buttons, left: still(inside.x), right: still(inside.x), middle: (inside.y, inside.h) }
    }

    pub(super) fn choose(&self, chosen: Rect, moves: bool) {
        let duration = if moves { SLIDE } else { Time::ZERO };
        for (edge, target) in [(&self.left, chosen.x), (&self.right, chosen.right())] {
            let mut tween = edge.get();
            tween.head_for(f64::from(target), now(), duration);
            edge.set(tween);
        }

        self.repaint();
        if moves {
            ui().animate();
        }
    }

    pub(super) fn is_moving(&self, now: Time) -> bool {
        self.left.get().is_moving(now)
    }

    pub(super) fn repaint(&self) {
        for button in &self.buttons {
            win::invalidate(button.hwnd);
        }
    }

    pub(super) fn pill(&self, now: Time) -> Rect {
        let (left, right) = (self.left.get().value(now) as f32, self.right.get().value(now) as f32);
        Rect::new(left, self.middle.0, right - left, self.middle.1)
    }

    /// The strip itself, which the window draws around the buttons.
    pub(super) fn draw(&self, c: &Canvas) {
        let Some(button) = self.buttons.first().filter(|button| win::is_visible(button.hwnd)) else { return };
        let palette = ui().palette();
        let enabled = win::is_enabled(button.hwnd);
        let colors = if enabled { palette } else { palette.dimmed(self.surface.color(&palette)) };
        c.round(self.rect, 8.0, colors.track);
    }
}
