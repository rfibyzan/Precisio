use std::ptr::null_mut;

use windows_sys::Win32::Graphics::GdiPlus::*;
use windows_sys::Win32::UI::WindowsAndMessaging::HICON;

use super::canvas::Canvas;
use super::fonts::Fonts;

const PIXEL_FORMAT_32BPP_ARGB: i32 = 0x0026_200A;

/// A square drawing with transparency, to make an icon of.
pub struct Picture {
    size: usize,
    /// 0xAARRGGBB, row by row.
    pixels: Vec<u32>,
}

impl Picture {
    pub fn new(size: usize) -> Picture {
        Picture { size, pixels: vec![0; size * size] }
    }

    /// Draws smooth shapes, one design pixel to a pixel. Not text or flat areas: GDI knows no transparency.
    pub fn draw(&mut self, fonts: &Fonts, draw: impl FnOnce(&Canvas)) {
        self.with_bitmap(|bitmap| {
            let mut graphics = null_mut();
            // SAFETY: the canvas takes over the graphics, and is gone before the bitmap.
            unsafe { GdipGetImageGraphicsContext(bitmap.cast(), &mut graphics) };
            draw(&Canvas::on(graphics, fonts));
        });
    }

    /// Makes a circle transparent, with a smooth edge.
    pub fn cut_circle(&mut self, x: f32, y: f32, radius: f32) {
        for (i, pixel) in self.pixels.iter_mut().enumerate() {
            let (dx, dy) = ((i % self.size) as f32 + 0.5 - x, (i / self.size) as f32 + 0.5 - y);
            let kept = (dx.hypot(dy) - radius + 0.5).clamp(0.0, 1.0);
            let alpha = ((*pixel >> 24) as f32 * kept).round() as u32;
            *pixel = alpha << 24 | (*pixel & 0x00FF_FFFF);
        }
    }

    #[cfg(test)]
    pub fn pixel(&self, x: usize, y: usize) -> u32 {
        self.pixels[y * self.size + x]
    }

    /// The icon belongs to the caller. Null when Windows could not make it.
    pub fn make_icon(&mut self) -> HICON {
        self.with_bitmap(|bitmap| {
            let mut icon = null_mut();
            // SAFETY: both are ours.
            unsafe { GdipCreateHICONFromBitmap(bitmap, &mut icon) };
            icon
        })
    }

    fn with_bitmap<T>(&mut self, work: impl FnOnce(*mut GpBitmap) -> T) -> T {
        let (size, stride) = (self.size as i32, self.size as i32 * 4);
        let mut bitmap = null_mut();
        // SAFETY: the pixels are as many as the size says, and outlive the bitmap that works on them.
        unsafe {
            let pixels = self.pixels.as_mut_ptr().cast::<u8>();
            GdipCreateBitmapFromScan0(size, size, stride, PIXEL_FORMAT_32BPP_ARGB, pixels, &mut bitmap);
            let result = work(bitmap);
            GdipDisposeImage(bitmap.cast());
            result
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_cut_circle_is_transparent_and_leaves_the_rest() {
        let mut picture = Picture { size: 16, pixels: vec![0xFF12_3456; 256] };
        picture.cut_circle(12.0, 12.0, 3.0);
        assert_eq!(picture.pixels[12 * 16 + 12] >> 24, 0);
        assert_eq!(picture.pixels[0], 0xFF12_3456);
        let edge = picture.pixels[12 * 16 + 9] >> 24;
        assert!(edge > 0 && edge < 0xFF, "the edge is between the two: {edge}");
    }
}
