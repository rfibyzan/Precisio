use std::cell::RefCell;
use std::ptr::null_mut;

use windows_sys::Win32::Graphics::Gdi::*;

use super::win::wide;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Face {
    Regular,
    Strong,
    /// The narrow figures of the large numbers.
    Number,
}

/// A text style: a face and its height in design pixels.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Type(u8, Face);

impl Type {
    /// The interval and the click count.
    pub const NUMBER: Type = Type(52, Face::Number);
    pub const RATE: Type = Type(22, Face::Strong);
    /// The name of the macro.
    pub const NAME: Type = Type(18, Face::Strong);
    /// On the largest button.
    pub const ACTION: Type = Type(17, Face::Strong);
    /// Above a group of settings.
    pub const HEADING: Type = Type(16, Face::Strong);
    pub const TAB: Type = Type(15, Face::Regular);
    pub const TITLE: Type = Type(15, Face::Strong);
    pub const BODY: Type = Type(14, Face::Regular);
    pub const STRONG: Type = Type(14, Face::Strong);
    pub const SMALL: Type = Type(13, Face::Regular);
    pub const SMALL_STRONG: Type = Type(13, Face::Strong);
    pub const TINY: Type = Type(12, Face::Regular);
    pub const TINY_STRONG: Type = Type(12, Face::Strong);
}

/// The fonts in use on one monitor, made when first needed. All of them come with Windows.
pub struct Fonts {
    scale: f32,
    made: RefCell<Vec<(Type, HFONT)>>,
}

impl Fonts {
    pub fn new(scale: f32) -> Fonts {
        Fonts { scale, made: RefCell::default() }
    }

    pub fn get(&self, style: Type) -> HFONT {
        let mut made = self.made.borrow_mut();
        if let Some((_, font)) = made.iter().find(|(known, _)| *known == style) {
            return *font;
        }

        let Type(size, face) = style;
        // Windows 10 has no Segoe UI Variable, and an edition without the optional fonts may lack Bahnschrift.
        let (faces, weight) = match face {
            Face::Regular => (["Segoe UI Variable Text", "Segoe UI"], FW_NORMAL),
            Face::Strong => (["Segoe UI Variable Text", "Segoe UI"], FW_SEMIBOLD),
            Face::Number => (["Bahnschrift", "Segoe UI"], FW_SEMIBOLD),
        };
        let height = -(size as f32 * self.scale).round() as i32;
        let font = create(faces[0], height, weight).unwrap_or_else(|| {
            create(faces[1], height, weight).unwrap_or_else(|| {
                // SAFETY: a stock object, which needs no release; deleting it does nothing.
                unsafe { GetStockObject(DEFAULT_GUI_FONT) }
            })
        });
        made.push((style, font));
        font
    }
}

impl Drop for Fonts {
    fn drop(&mut self) {
        for (_, font) in self.made.get_mut() {
            // SAFETY: made here, and no device context keeps it selected.
            unsafe { DeleteObject(*font) };
        }
    }
}

/// `None` when Windows does not have the face: it would quietly give another one.
fn create(face: &str, height: i32, weight: u32) -> Option<HFONT> {
    let mut font = LOGFONTW {
        lfHeight: height,
        lfWeight: weight as i32,
        lfCharSet: DEFAULT_CHARSET,
        lfQuality: CLEARTYPE_QUALITY,
        ..Default::default()
    };
    let name = wide(face);
    font.lfFaceName[..name.len()].copy_from_slice(&name);
    // SAFETY: every pointer is to a local of ours, and what is made here is released here, unless it is returned.
    unsafe {
        let made = CreateFontIndirectW(&font);
        let dc = CreateCompatibleDC(null_mut());
        let before = SelectObject(dc, made);
        let mut actual = [0; LF_FACESIZE as usize];
        let length = GetTextFaceW(dc, actual.len() as i32, actual.as_mut_ptr());
        SelectObject(dc, before);
        DeleteDC(dc);
        if String::from_utf16_lossy(&actual[..(length as usize).saturating_sub(1)]).eq_ignore_ascii_case(face) {
            return Some(made);
        }

        DeleteObject(made);
        None
    }
}
