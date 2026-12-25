use std::cell::Cell;
use std::ptr::{null, null_mut};

use windows_sys::Win32::Foundation::{RECT, SIZE};
use windows_sys::Win32::Graphics::Gdi::*;
use windows_sys::Win32::Graphics::GdiPlus::*;

use super::fonts::{Fonts, Type};
use super::geometry::Rect;
use super::palette::Rgb;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Align {
    Left,
    Center,
    Right,
}

/// Draws in design pixels of the window: GDI for flat areas and ClearType text, GDI+ for smooth shapes. A control
/// draws at its place in the window too, so everything lands on the same whole pixels.
pub struct Canvas<'a> {
    dc: HDC,
    graphics: Cell<*mut GpGraphics>,
    scale: f32,
    /// What is at the top left of the device context, in physical pixels.
    origin: (i32, i32),
    fonts: &'a Fonts,
}

impl<'a> Canvas<'a> {
    /// Draws `area`, in physical pixels, out of sight, then shows it on `target` with its corner at `at`.
    pub fn buffered(
        target: HDC,
        area: &RECT,
        at: (i32, i32),
        scale: f32,
        fonts: &'a Fonts,
        draw: impl FnOnce(&Canvas),
    ) {
        let (width, height) = (area.right - area.left, area.bottom - area.top);
        if width <= 0 || height <= 0 {
            return;
        }

        // SAFETY: what is made here is released here, after the canvas that uses it is gone.
        unsafe {
            let dc = CreateCompatibleDC(target);
            let bitmap = CreateCompatibleBitmap(target, width, height);
            let before = SelectObject(dc, bitmap);
            {
                let canvas = Canvas::new(dc, (area.left, area.top), scale, fonts);
                draw(&canvas);
            }

            BitBlt(target, at.0, at.1, width, height, dc, 0, 0, SRCCOPY);
            SelectObject(dc, before);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    fn new(dc: HDC, origin: (i32, i32), scale: f32, fonts: &'a Fonts) -> Canvas<'a> {
        // SAFETY: `dc` is a device context that outlives the canvas.
        unsafe { SetBkMode(dc, TRANSPARENT as i32) };
        Canvas { dc, graphics: Cell::new(null_mut()), scale, origin, fonts }
    }

    /// Draws only smooth shapes, in pixels, with `graphics`, which it takes over.
    pub(super) fn on(graphics: *mut GpGraphics, fonts: &'a Fonts) -> Canvas<'a> {
        smooth(graphics);
        Canvas { dc: null_mut(), graphics: Cell::new(graphics), scale: 1.0, origin: (0, 0), fonts }
    }

    /// Measures text without drawing anything.
    pub fn measuring<T>(scale: f32, fonts: &'a Fonts, measure: impl FnOnce(&Canvas) -> T) -> T {
        // SAFETY: the device context is released after the canvas that uses it is gone.
        unsafe {
            let dc = CreateCompatibleDC(null_mut());
            let result = measure(&Canvas::new(dc, (0, 0), scale, fonts));
            DeleteDC(dc);
            result
        }
    }

    /// Pixels to a design pixel.
    pub(super) fn scale(&self) -> f32 {
        self.scale
    }

    /// The thinnest line that shows, as wide as `width` design pixels where the monitor has more.
    fn stroke(&self, width: f32) -> f32 {
        (width * self.scale).max(1.0)
    }

    fn physical(&self, rect: &Rect) -> RECT {
        let mut rect = rect.physical(self.scale);
        rect.left -= self.origin.0;
        rect.right -= self.origin.0;
        rect.top -= self.origin.1;
        rect.bottom -= self.origin.1;
        rect
    }

    fn point(&self, x: f32, y: f32) -> PointF {
        PointF { X: x * self.scale - self.origin.0 as f32, Y: y * self.scale - self.origin.1 as f32 }
    }

    // ----- Flat areas and text: GDI

    pub fn fill(&self, rect: Rect, color: Rgb) {
        self.end_shapes();
        // SAFETY: the brush is a stock object.
        unsafe {
            SetDCBrushColor(self.dc, color.colorref());
            FillRect(self.dc, &self.physical(&rect), GetStockObject(DC_BRUSH));
        }
    }

    /// A line one design pixel thick along the top of `y`, sharp at every scale.
    pub fn horizontal_line(&self, x: f32, y: f32, width: f32, color: Rgb) {
        let thickness = self.stroke(1.0).round() / self.scale;
        self.fill(Rect::new(x, y, width, thickness), color);
    }

    pub fn vertical_line(&self, x: f32, y: f32, height: f32, color: Rgb) {
        let thickness = self.stroke(1.0).round() / self.scale;
        self.fill(Rect::new(x, y, thickness, height), color);
    }

    /// One line of text in the middle of the height of `rect`, cut with "…" where it does not fit.
    pub fn text(&self, text: &str, rect: Rect, style: Type, color: Rgb, align: Align) {
        let align = match align {
            Align::Left => DT_LEFT,
            Align::Center => DT_CENTER,
            Align::Right => DT_RIGHT,
        };
        self.draw_text(text, rect, style, color, align | DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS);
    }

    /// Text from `x` on, its middle at `y`. Gives back where it ends.
    pub fn text_at(&self, text: &str, x: f32, y: f32, style: Type, color: Rgb) -> f32 {
        let width = self.width(text, style);
        // One pixel to spare: a width rounded down must not cut the last letter.
        self.text(text, Rect::new(x, y - 40.0, width + 2.0, 80.0), style, color, Align::Left);
        x + width
    }

    /// Text over as many lines as it needs, from the top of `rect`.
    pub fn paragraph(&self, text: &str, rect: Rect, style: Type, color: Rgb) {
        self.draw_text(text, rect, style, color, DT_WORDBREAK);
    }

    fn draw_text(&self, text: &str, rect: Rect, style: Type, color: Rgb, format: u32) {
        // Windows reads the first letter even when it is told that there is none.
        if text.is_empty() {
            return;
        }

        self.end_shapes();
        let text: Vec<u16> = text.encode_utf16().collect();
        // SAFETY: the length goes with the text, and the font stays selected only during the call.
        unsafe {
            let before = SelectObject(self.dc, self.fonts.get(style));
            SetTextColor(self.dc, color.colorref());
            let mut rect = self.physical(&rect);
            DrawTextW(self.dc, text.as_ptr(), text.len() as i32, &mut rect, format | DT_NOPREFIX);
            SelectObject(self.dc, before);
        }
    }

    pub fn width(&self, text: &str, style: Type) -> f32 {
        if text.is_empty() {
            return 0.0;
        }

        let text: Vec<u16> = text.encode_utf16().collect();
        let mut size = SIZE::default();
        // SAFETY: the length goes with the text, and `size` is ours.
        unsafe {
            let before = SelectObject(self.dc, self.fonts.get(style));
            GetTextExtentPoint32W(self.dc, text.as_ptr(), text.len() as i32, &mut size);
            SelectObject(self.dc, before);
        }
        size.cx as f32 / self.scale
    }

    /// The height of a line of text, which an EDIT needs to show it whole.
    pub fn line_height(&self, style: Type) -> f32 {
        let mut metrics = TEXTMETRICW::default();
        // SAFETY: `metrics` is ours.
        unsafe {
            let before = SelectObject(self.dc, self.fonts.get(style));
            GetTextMetricsW(self.dc, &mut metrics);
            SelectObject(self.dc, before);
        }
        metrics.tmHeight as f32 / self.scale
    }

    // ----- Smooth shapes: GDI+

    pub fn round(&self, rect: Rect, radius: f32, color: Rgb) {
        self.fill_path(self.rounded_path(&rect, radius, 0.0), color);
    }

    /// A filled box with a line inside its edge.
    pub fn round_box(&self, rect: Rect, radius: f32, fill: Rgb, width: f32, line: Rgb) {
        self.round(rect, radius, fill);
        self.outline(rect, radius, width, line);
    }

    /// A line inside the edge of a box.
    pub fn outline(&self, rect: Rect, radius: f32, width: f32, color: Rgb) {
        let width = self.stroke(width).round();
        let path = self.rounded_path(&rect, radius, width / 2.0);
        self.draw_path(path, width, color);
    }

    /// Only the part of a rounded box that lies within `part`.
    pub fn round_within(&self, rect: Rect, radius: f32, part: Rect, color: Rgb) {
        let clip = self.physical(&part);
        // SAFETY: `graphics` is live for as long as the canvas.
        unsafe {
            let (width, height) = (clip.right - clip.left, clip.bottom - clip.top);
            GdipSetClipRectI(self.graphics(), clip.left, clip.top, width, height, CombineModeReplace);
            self.round(rect, radius, color);
            GdipResetClip(self.graphics());
        }
    }

    /// A rounded box that goes from `top` to `bottom`.
    pub fn round_gradient(&self, rect: Rect, radius: f32, top: Rgb, bottom: Rgb) {
        let path = self.rounded_path(&rect, radius, 0.0);
        let (from, to) = (self.point(rect.x, rect.y), self.point(rect.x, rect.bottom()));
        // SAFETY: GDI+ objects made here are released here.
        unsafe {
            let mut brush = null_mut();
            // Flipped tiling: past either end the colour goes on from that end instead of jumping to the other.
            GdipCreateLineBrush(&from, &to, top.argb(), bottom.argb(), WrapModeTileFlipXY, &mut brush);
            GdipFillPath(self.graphics(), brush.cast(), path);
            GdipDeleteBrush(brush.cast());
            GdipDeletePath(path);
        }
    }

    pub fn circle(&self, x: f32, y: f32, radius: f32, color: Rgb) {
        let (center, r) = (self.point(x, y), radius * self.scale);
        // SAFETY: the brush made here is released here.
        unsafe {
            let mut brush = null_mut();
            GdipCreateSolidFill(color.argb(), &mut brush);
            GdipFillEllipse(self.graphics(), brush.cast(), center.X - r, center.Y - r, 2.0 * r, 2.0 * r);
            GdipDeleteBrush(brush.cast());
        }
    }

    /// A circle's line, inside `radius`.
    pub fn ring(&self, x: f32, y: f32, radius: f32, width: f32, color: Rgb) {
        let width = self.stroke(width);
        let (center, r) = (self.point(x, y), radius * self.scale - width / 2.0);
        self.with_pen(width, color, |graphics, pen| {
            // SAFETY: `with_pen` hands out live objects.
            unsafe { GdipDrawEllipse(graphics, pen, center.X - r, center.Y - r, 2.0 * r, 2.0 * r) };
        });
    }

    /// Lines from point to point with round ends and corners.
    pub fn lines(&self, points: &[(f32, f32)], width: f32, color: Rgb) {
        let points: Vec<PointF> = points.iter().map(|&(x, y)| self.point(x, y)).collect();
        self.with_pen(self.stroke(width), color, |graphics, pen| {
            // SAFETY: the count goes with the points.
            unsafe { GdipDrawLines(graphics, pen, points.as_ptr(), points.len() as i32) };
        });
    }

    /// A closed shape between points, its corners rounded by `soft`, which goes beyond the points.
    pub fn polygon(&self, points: &[(f32, f32)], soft: f32, color: Rgb) {
        let points: Vec<PointF> = points.iter().map(|&(x, y)| self.point(x, y)).collect();
        // SAFETY: the count goes with the points, and the brush made here is released here.
        unsafe {
            let mut brush = null_mut();
            GdipCreateSolidFill(color.argb(), &mut brush);
            GdipFillPolygon(self.graphics(), brush.cast(), points.as_ptr(), points.len() as i32, FillModeAlternate);
            GdipDeleteBrush(brush.cast());
        }
        if soft > 0.0 {
            self.with_pen(soft * 2.0 * self.scale, color, |graphics, pen| {
                // SAFETY: as above.
                unsafe { GdipDrawPolygon(graphics, pen, points.as_ptr(), points.len() as i32) };
            });
        }
    }

    /// A part of a circle's line. Angles are in degrees, clockwise from 3 o'clock.
    pub fn arc(&self, (x, y): (f32, f32), radius: f32, start: f32, sweep: f32, width: f32, color: Rgb) {
        let (center, r) = (self.point(x, y), radius * self.scale);
        self.with_pen(self.stroke(width), color, |graphics, pen| {
            // SAFETY: `with_pen` hands out live objects.
            unsafe { GdipDrawArc(graphics, pen, center.X - r, center.Y - r, 2.0 * r, 2.0 * r, start, sweep) };
        });
    }

    fn fill_path(&self, path: *mut GpPath, color: Rgb) {
        // SAFETY: takes over `path`; the brush made here is released here.
        unsafe {
            let mut brush = null_mut();
            GdipCreateSolidFill(color.argb(), &mut brush);
            GdipFillPath(self.graphics(), brush.cast(), path);
            GdipDeleteBrush(brush.cast());
            GdipDeletePath(path);
        }
    }

    /// `width` is in physical pixels.
    fn draw_path(&self, path: *mut GpPath, width: f32, color: Rgb) {
        self.with_pen(width, color, |graphics, pen| {
            // SAFETY: takes over `path`.
            unsafe {
                GdipDrawPath(graphics, pen, path);
                GdipDeletePath(path);
            }
        });
    }

    fn with_pen(&self, width: f32, color: Rgb, draw: impl FnOnce(*mut GpGraphics, *mut GpPen)) {
        // SAFETY: the pen made here is released here, after its only use.
        unsafe {
            let mut pen = null_mut();
            GdipCreatePen1(color.argb(), width, UnitPixel, &mut pen);
            GdipSetPenLineCap197819(pen, LineCapRound, LineCapRound, DashCapRound);
            GdipSetPenLineJoin(pen, LineJoinRound);
            draw(self.graphics(), pen);
            GdipDeletePen(pen);
        }
    }

    /// The outline of a rounded box, `inset` physical pixels inside its edge.
    fn rounded_path(&self, rect: &Rect, radius: f32, inset: f32) -> *mut GpPath {
        let rect = self.physical(rect);
        let (left, top) = (rect.left as f32 + inset, rect.top as f32 + inset);
        let (right, bottom) = (rect.right as f32 - inset, rect.bottom as f32 - inset);
        let d = (2.0 * (radius * self.scale - inset)).min(right - left).min(bottom - top).max(0.0);
        // SAFETY: the path is released by whoever draws it.
        unsafe {
            let mut path = null_mut();
            GdipCreatePath(FillModeAlternate, &mut path);
            GdipAddPathArc(path, left, top, d, d, 180.0, 90.0);
            GdipAddPathArc(path, right - d, top, d, d, 270.0, 90.0);
            GdipAddPathArc(path, right - d, bottom - d, d, d, 0.0, 90.0);
            GdipAddPathArc(path, left, bottom - d, d, d, 90.0, 90.0);
            GdipClosePathFigure(path);
            path
        }
    }

    fn graphics(&self) -> *mut GpGraphics {
        if self.graphics.get().is_null() {
            let mut graphics = null_mut();
            // SAFETY: `graphics` is released in `end_shapes`, before the device context goes.
            unsafe { GdipCreateFromHDC(self.dc, &mut graphics) };
            smooth(graphics);
            self.graphics.set(graphics);
        }

        self.graphics.get()
    }

    /// Finishes what GDI+ draws, so GDI can draw over it.
    fn end_shapes(&self) {
        let graphics = self.graphics.replace(null_mut());
        if !graphics.is_null() {
            // SAFETY: ours, and nothing refers to it any more.
            unsafe { GdipDeleteGraphics(graphics) };
        }
    }
}

/// Shapes get soft edges, and a coordinate is the corner of a pixel, not its middle.
fn smooth(graphics: *mut GpGraphics) {
    // SAFETY: callers pass a graphics that was just made.
    unsafe {
        GdipSetSmoothingMode(graphics, SmoothingModeAntiAlias);
        GdipSetPixelOffsetMode(graphics, PixelOffsetModeHalf);
    }
}

impl Drop for Canvas<'_> {
    fn drop(&mut self) {
        self.end_shapes();
    }
}

/// GDI+, running for as long as this is there.
pub struct GdiPlus(usize);

impl GdiPlus {
    pub fn start() -> GdiPlus {
        let mut token = 0;
        let input = GdiplusStartupInput { GdiplusVersion: 1, ..Default::default() };
        // SAFETY: both pointers are to locals of ours.
        let status = unsafe { GdiplusStartup(&mut token, &input, null::<GdiplusStartupOutput>().cast_mut()) };
        assert_eq!(status, Ok, "GDI+ could not start");
        GdiPlus(token)
    }
}

impl Drop for GdiPlus {
    fn drop(&mut self) {
        // SAFETY: the token of the start above, and every GDI+ object is gone by now.
        unsafe { GdiplusShutdown(self.0) };
    }
}
