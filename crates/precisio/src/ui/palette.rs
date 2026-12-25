/// A solid colour, 0xRRGGBB.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Rgb(pub u32);

impl Rgb {
    pub const WHITE: Rgb = Rgb(0xFFFFFF);

    /// As GDI+ takes it, opaque.
    pub fn argb(self) -> u32 {
        0xFF00_0000 | self.0
    }

    /// As GDI takes it: 0x00BBGGRR.
    pub fn colorref(self) -> u32 {
        (self.0 & 0xFF) << 16 | (self.0 & 0xFF00) | self.0 >> 16
    }

    /// This colour on its way to `other`: all of this at 0, all of the other at 1.
    pub fn toward(self, other: Rgb, share: f32) -> Rgb {
        let share = share.clamp(0.0, 1.0);
        let channel = |shift: u32| {
            let (from, to) = ((self.0 >> shift & 0xFF) as f32, (other.0 >> shift & 0xFF) as f32);
            ((from + (to - from) * share).round() as u32) << shift
        };
        Rgb(channel(16) | channel(8) | channel(0))
    }
}

/// The colours of one theme, named by what they are for. The values come from docs/design/Precisio-UI.figcraft, where
/// every pair was measured: 4.5:1 for text, 3:1 for edges and icons.
#[derive(Clone, Copy, Debug)]
pub struct Palette {
    pub dark: bool,
    /// Behind the work on the left.
    pub page: Rgb,
    /// Behind the title bar, the settings on the right, and the bottom.
    pub pane: Rgb,
    /// Inside a field.
    pub field: Rgb,
    pub ink: Rgb,
    pub muted: Rgb,
    /// Large or decorative only: too light for small text.
    pub faint: Rgb,
    /// Between surfaces, and around buttons that their label already shows.
    pub line: Rgb,
    /// Around what can be filled in or switched.
    pub control: Rgb,
    /// Behind a row of choices.
    pub track: Rgb,
    /// The chosen one of a row of choices.
    pub raised: Rgb,
    /// The part of the slider and the progress bar that is still to come.
    pub rest: Rgb,
    pub blue: Rgb,
    pub on_blue: Rgb,
    /// Behind the chosen step or picture.
    pub soft: Rgb,
    /// Text and icons about something wrong or deleted.
    pub red: Rgb,
    pub green: Rgb,
    /// Behind the step that is playing.
    pub green_soft: Rgb,
    pub warning: Rgb,
    /// Behind white text: Stop, and Close under the pointer.
    pub stop: Rgb,
    pub scroll_bar: Rgb,
    pub cap: Cap,
    /// A key on the blue button.
    pub cap_on_blue: Cap,
}

/// The colours of a drawn keyboard key.
#[derive(Clone, Copy, Debug)]
pub struct Cap {
    pub face: Rgb,
    pub edge: Rgb,
    pub line: Rgb,
    pub ink: Rgb,
}

impl Cap {
    /// A key on the red Stop button, the same in both themes.
    pub const ON_RED: Cap = Cap { face: Rgb(0xCB3A3A), edge: Rgb(0x8F1515), line: Rgb(0xE57373), ink: Rgb::WHITE };
}

impl Palette {
    pub const LIGHT: Palette = Palette {
        dark: false,
        page: Rgb(0xF1F4F9),
        pane: Rgb(0xFFFFFF),
        field: Rgb(0xFFFFFF),
        ink: Rgb(0x0E1525),
        muted: Rgb(0x556076),
        faint: Rgb(0x7E899D),
        line: Rgb(0xDBE1EB),
        control: Rgb(0x717C91),
        track: Rgb(0xE7EBF2),
        raised: Rgb(0xFFFFFF),
        rest: Rgb(0xCBD3E0),
        blue: Rgb(0x1F57E7),
        on_blue: Rgb(0xFFFFFF),
        soft: Rgb(0xE7EEFE),
        red: Rgb(0xB91C1C),
        green: Rgb(0x15803D),
        green_soft: Rgb(0xEAF7EE),
        warning: Rgb(0x9A4A06),
        stop: Rgb(0xC62828),
        scroll_bar: Rgb(0xA9B4C5),
        cap: Cap { face: Rgb(0xFFFFFF), edge: Rgb(0xC3CBD8), line: Rgb(0xCBD3DF), ink: Rgb(0x0E1525) },
        cap_on_blue: Cap { face: Rgb(0x3666E6), edge: Rgb(0x163FAE), line: Rgb(0x6D93F5), ink: Rgb::WHITE },
    };

    pub const DARK: Palette = Palette {
        dark: true,
        page: Rgb(0x0C1017),
        pane: Rgb(0x151B25),
        field: Rgb(0x0C1017),
        ink: Rgb(0xF1F4FA),
        muted: Rgb(0xA0ABBE),
        faint: Rgb(0x74809A),
        line: Rgb(0x272F3D),
        control: Rgb(0x6C788E),
        track: Rgb(0x222A37),
        raised: Rgb(0x3A4558),
        rest: Rgb(0x3A4558),
        blue: Rgb(0x75A4FF),
        on_blue: Rgb(0x0A1020),
        soft: Rgb(0x1B2A48),
        red: Rgb(0xF87171),
        green: Rgb(0x4ADE80),
        green_soft: Rgb(0x10291B),
        warning: Rgb(0xFBBF24),
        stop: Rgb(0xC62828),
        scroll_bar: Rgb(0x6C788E),
        cap: Cap { face: Rgb(0x2A3341), edge: Rgb(0x05070B), line: Rgb(0x3B4658), ink: Rgb(0xF1F4FA) },
        cap_on_blue: Cap { face: Rgb(0xA9C6FF), edge: Rgb(0x3F6FCC), line: Rgb(0xA9C6FF), ink: Rgb(0x0A1020) },
    };

    /// The same colours, faded into the surface behind them: how a control looks that cannot be used now.
    pub fn dimmed(&self, surface: Rgb) -> Palette {
        const KEPT: f32 = 0.42;
        let dim = |color: Rgb| surface.toward(color, KEPT);
        let dim_cap =
            |cap: Cap| Cap { face: dim(cap.face), edge: dim(cap.edge), line: dim(cap.line), ink: dim(cap.ink) };
        Palette {
            field: dim(self.field),
            ink: dim(self.ink),
            muted: dim(self.muted),
            faint: dim(self.faint),
            line: dim(self.line),
            control: dim(self.control),
            track: dim(self.track),
            raised: dim(self.raised),
            blue: dim(self.blue),
            soft: dim(self.soft),
            red: dim(self.red),
            stop: dim(self.stop),
            cap: dim_cap(self.cap),
            cap_on_blue: dim_cap(self.cap_on_blue),
            on_blue: surface,
            ..*self
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_colour_on_its_way_to_another() {
        assert_eq!(Rgb(0x000000).toward(Rgb(0xFFFFFF), 0.5), Rgb(0x808080));
        assert_eq!(Rgb(0x102030).toward(Rgb(0xFFFFFF), 0.0), Rgb(0x102030));
        assert_eq!(Rgb(0x102030).toward(Rgb(0xA0B0C0), 1.0), Rgb(0xA0B0C0));
    }

    #[test]
    fn gdi_takes_blue_first() {
        assert_eq!(Rgb(0x102030).colorref(), 0x302010);
    }

    /// The contrast ratio of WCAG 2.2.
    fn contrast(a: Rgb, b: Rgb) -> f32 {
        let luminance = |color: Rgb| {
            let channel = |shift: u32| {
                let value = (color.0 >> shift & 0xFF) as f32 / 255.0;
                if value <= 0.04045 { value / 12.92 } else { ((value + 0.055) / 1.055).powf(2.4) }
            };
            0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)
        };
        let (a, b) = (luminance(a) + 0.05, luminance(b) + 0.05);
        a.max(b) / a.min(b)
    }

    #[test]
    fn text_and_edges_stand_out_enough_in_both_themes() {
        for p in [Palette::LIGHT, Palette::DARK] {
            for (name, text, behind) in [
                ("ink on page", p.ink, p.page),
                ("ink on pane", p.ink, p.pane),
                ("ink on soft", p.ink, p.soft),
                ("ink on green", p.ink, p.green_soft),
                ("ink on raised", p.ink, p.raised),
                ("muted on page", p.muted, p.page),
                ("muted on pane", p.muted, p.pane),
                ("muted on track", p.muted, p.track),
                ("muted on field", p.muted, p.field),
                ("muted on soft", p.muted, p.soft),
                ("red on pane", p.red, p.pane),
                ("warning on page", p.warning, p.page),
                ("warning on pane", p.warning, p.pane),
                ("blue on soft", p.blue, p.soft),
                ("on blue", p.on_blue, p.blue),
                ("on stop", Rgb::WHITE, p.stop),
                ("key", p.cap.ink, p.cap.face),
                ("key on blue", p.cap_on_blue.ink, p.cap_on_blue.face),
                ("key on red", Cap::ON_RED.ink, Cap::ON_RED.face),
            ] {
                assert!(contrast(text, behind) >= 4.5, "{name}, dark {}: {}", p.dark, contrast(text, behind));
            }

            for (name, edge, behind) in [
                ("field on pane", p.control, p.pane),
                ("field on page", p.control, p.page),
                ("faint number", p.faint, p.page),
                ("blue on page", p.blue, p.page),
                ("blue on pane", p.blue, p.pane),
                ("green on its card", p.green, p.green_soft),
                ("green on page", p.green, p.page),
            ] {
                assert!(contrast(edge, behind) >= 3.0, "{name}, dark {}: {}", p.dark, contrast(edge, behind));
            }
        }
    }
}
