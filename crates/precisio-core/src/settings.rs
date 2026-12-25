//! Everything Precisio remembers between runs, kept in `settings.json`.
//!
//! Reading never fails. A file that is no JSON gives the defaults, and a value that is missing, unknown, or out of
//! range gives the default of that setting only, so a damaged or newer file never stops Precisio from starting.

use std::ops::RangeInclusive;

use serde_json::{Value, json};

use crate::clicking::{AutoClickerForm, PositionMode, RepeatMode};
use crate::hotkeys::{HotkeyAction, Hotkeys};
use crate::input::{ClickType, KeyChord, MouseButton, ScreenPoint};
use crate::macros::{PlaybackForm, RepeatChoice};

pub const VERSION: i32 = 1;

/// Larger files are not read: a real one is under 2 KB.
pub const MAX_BYTES: u64 = 1024 * 1024;

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum Theme {
    /// Follows the app mode chosen in Windows, and changes with it.
    #[default]
    Windows,
    Light,
    Dark,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum Tab {
    #[default]
    AutoClicker,
    Macro,
}

#[derive(Clone, Debug, Default, PartialEq)]
pub struct Settings {
    pub theme: Theme,
    pub always_on_top: bool,
    /// Minimizing hides the window in the notification area instead of the taskbar.
    pub minimize_to_tray: bool,
    /// The tab that was open last.
    pub tab: Tab,
    /// The window's top-left corner, in physical pixels; without one, Windows chooses.
    pub position: Option<ScreenPoint>,
    pub auto_clicker: AutoClickerForm,
    pub playback: PlaybackForm,
    pub hotkeys: Hotkeys,
}

type Names<T> = [(T, &'static str)];

const THEMES: &Names<Theme> = &[(Theme::Windows, "system"), (Theme::Light, "light"), (Theme::Dark, "dark")];
const TABS: &Names<Tab> = &[(Tab::AutoClicker, "autoClicker"), (Tab::Macro, "macro")];
const BUTTONS: &Names<MouseButton> =
    &[(MouseButton::Left, "left"), (MouseButton::Right, "right"), (MouseButton::Middle, "middle")];
const CLICK_TYPES: &Names<ClickType> = &[(ClickType::Single, "single"), (ClickType::Double, "double")];
const REPEATS: &Names<RepeatMode> = &[(RepeatMode::UntilStopped, "untilStopped"), (RepeatMode::Count, "count")];
const POSITIONS: &Names<PositionMode> = &[(PositionMode::Cursor, "cursor"), (PositionMode::Fixed, "fixed")];
const PLAYBACK_REPEATS: &Names<RepeatChoice> = &[
    (RepeatChoice::Count, "count"),
    (RepeatChoice::UntilStopped, "untilStopped"),
    (RepeatChoice::ForDuration, "forDuration"),
];
const HOTKEYS: &Names<HotkeyAction> = &[
    (HotkeyAction::StartStop, "startStop"),
    (HotkeyAction::Record, "record"),
    (HotkeyAction::Play, "play"),
    (HotkeyAction::Emergency, "emergency"),
];

/// What a field of nine characters can hold.
const COUNTS: RangeInclusive<i64> = 0..=999_999_999;
const COORDINATES: RangeInclusive<i64> = -99_999_999..=999_999_999;

impl Settings {
    pub fn to_json(&self) -> String {
        let clicker = &self.auto_clicker;
        let playback = &self.playback;
        let hotkeys: serde_json::Map<String, Value> = HOTKEYS
            .iter()
            .map(|&(action, name)| {
                // An empty text is a hotkey that was cleared; a missing one would be the default.
                let chord = self.hotkeys.get(action).map_or(String::new(), |chord| chord.to_string());
                (name.to_string(), chord.into())
            })
            .collect();
        let json = json!({
            "version": VERSION,
            "theme": name_of(THEMES, self.theme),
            "alwaysOnTop": self.always_on_top,
            "minimizeToTray": self.minimize_to_tray,
            "tab": name_of(TABS, self.tab),
            "mainWindow": self.position.map(|at| json!({ "x": at.x, "y": at.y })),
            "autoClicker": {
                "hours": number(&clicker.hours, COUNTS),
                "minutes": number(&clicker.minutes, COUNTS),
                "seconds": number(&clicker.seconds, COUNTS),
                "milliseconds": number(&clicker.milliseconds, COUNTS),
                "intervalJitterMs": number(&clicker.interval_jitter, COUNTS),
                "button": name_of(BUTTONS, clicker.button),
                "clickType": name_of(CLICK_TYPES, clicker.click_type),
                "repeat": name_of(REPEATS, clicker.repeat_mode),
                "repeatCount": number(&clicker.repeat_count, COUNTS),
                "position": name_of(POSITIONS, clicker.position_mode),
                "x": number(&clicker.x, COORDINATES),
                "y": number(&clicker.y, COORDINATES),
                "positionJitterPx": number(&clicker.position_jitter, COUNTS),
            },
            "macro": {
                "speed": playback.speed,
                "repeat": name_of(PLAYBACK_REPEATS, playback.repeat),
                "repeatCount": number(&playback.repeat_count, COUNTS),
                "durationMinutes": number(&playback.duration_minutes, COUNTS),
            },
            "hotkeys": hotkeys,
        });
        format!("{json:#}")
    }

    /// Whatever version the file has, the settings this Precisio knows are read from it.
    pub fn from_json(json: &[u8]) -> Settings {
        let file: Value = serde_json::from_slice(json).unwrap_or_default();
        let default = Settings::default();
        let (clicker, clicker_default) = (&file["autoClicker"], default.auto_clicker);
        let (playback, playback_default) = (&file["macro"], default.playback);
        Settings {
            theme: value_of(THEMES, &file["theme"], default.theme),
            always_on_top: file["alwaysOnTop"].as_bool().unwrap_or(default.always_on_top),
            minimize_to_tray: file["minimizeToTray"].as_bool().unwrap_or(default.minimize_to_tray),
            tab: value_of(TABS, &file["tab"], default.tab),
            position: read_point(&file["mainWindow"]),
            auto_clicker: AutoClickerForm {
                hours: field(&clicker["hours"], COUNTS, clicker_default.hours),
                minutes: field(&clicker["minutes"], COUNTS, clicker_default.minutes),
                seconds: field(&clicker["seconds"], COUNTS, clicker_default.seconds),
                milliseconds: field(&clicker["milliseconds"], COUNTS, clicker_default.milliseconds),
                interval_jitter: field(&clicker["intervalJitterMs"], COUNTS, clicker_default.interval_jitter),
                button: value_of(BUTTONS, &clicker["button"], clicker_default.button),
                click_type: value_of(CLICK_TYPES, &clicker["clickType"], clicker_default.click_type),
                repeat_mode: value_of(REPEATS, &clicker["repeat"], clicker_default.repeat_mode),
                repeat_count: field(&clicker["repeatCount"], COUNTS, clicker_default.repeat_count),
                position_mode: value_of(POSITIONS, &clicker["position"], clicker_default.position_mode),
                x: field(&clicker["x"], COORDINATES, clicker_default.x),
                y: field(&clicker["y"], COORDINATES, clicker_default.y),
                position_jitter: field(&clicker["positionJitterPx"], COUNTS, clicker_default.position_jitter),
            },
            playback: PlaybackForm {
                speed: playback["speed"]
                    .as_f64()
                    .filter(|speed| PlaybackForm::SPEED_PRESETS.contains(speed))
                    .unwrap_or(playback_default.speed),
                repeat: value_of(PLAYBACK_REPEATS, &playback["repeat"], playback_default.repeat),
                repeat_count: field(&playback["repeatCount"], COUNTS, playback_default.repeat_count),
                duration_minutes: field(&playback["durationMinutes"], COUNTS, playback_default.duration_minutes),
            },
            hotkeys: read_hotkeys(&file["hotkeys"]),
        }
    }
}

/// Hotkeys that would fire on the same press all go back to the defaults: there is no telling which was meant.
fn read_hotkeys(file: &Value) -> Hotkeys {
    let mut hotkeys = Hotkeys::default();
    for &(action, name) in HOTKEYS {
        match file[name].as_str() {
            Some("") => hotkeys.clear(action),
            Some(text) => {
                if let Some(chord) = KeyChord::parse(text) {
                    hotkeys.set(action, Hotkeys::as_hotkey(&chord));
                }
            }
            None => {}
        }
    }

    if hotkeys.have_conflicts() { Hotkeys::default() } else { hotkeys }
}

fn read_point(file: &Value) -> Option<ScreenPoint> {
    let coordinate = |name| file[name].as_i64().and_then(|value| i32::try_from(value).ok());
    Some(ScreenPoint::new(coordinate("x")?, coordinate("y")?))
}

/// The number in a field; `None` when it is none, so that it comes back as the default.
fn number(text: &str, range: RangeInclusive<i64>) -> Option<i64> {
    text.trim().parse().ok().filter(|value| range.contains(value))
}

fn field(file: &Value, range: RangeInclusive<i64>, default: String) -> String {
    file.as_i64().filter(|value| range.contains(value)).map_or(default, |value| value.to_string())
}

fn name_of<T: PartialEq>(names: &Names<T>, value: T) -> &'static str {
    // The auto clicker's button could be one that it does not offer.
    names.iter().find(|(known, _)| *known == value).unwrap_or(&names[0]).1
}

fn value_of<T: Copy>(names: &Names<T>, file: &Value, default: T) -> T {
    let name = file.as_str();
    names.iter().find(|(_, known)| Some(*known) == name).map_or(default, |(value, _)| *value)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::input::Key;
    use crate::input::keys::*;

    fn changed() -> Settings {
        let mut hotkeys = Hotkeys::default();
        hotkeys.set(HotkeyAction::StartStop, KeyChord::new(&[CTRL, F6]).unwrap());
        hotkeys.set(HotkeyAction::Record, A.into());
        hotkeys.clear(HotkeyAction::Play);
        hotkeys.set(HotkeyAction::Emergency, KeyChord::new(&[SHIFT, ESCAPE]).unwrap());
        Settings {
            theme: Theme::Dark,
            always_on_top: true,
            minimize_to_tray: true,
            tab: Tab::Macro,
            position: Some(ScreenPoint::new(-1500, 40)),
            auto_clicker: AutoClickerForm {
                hours: "1".into(),
                minutes: "2".into(),
                seconds: "3".into(),
                milliseconds: "4".into(),
                interval_jitter: "5".into(),
                button: MouseButton::Middle,
                click_type: ClickType::Double,
                repeat_mode: RepeatMode::Count,
                repeat_count: "250".into(),
                position_mode: PositionMode::Fixed,
                x: "-1920".into(),
                y: "1079".into(),
                position_jitter: "3".into(),
            },
            playback: PlaybackForm {
                speed: 0.25,
                repeat: RepeatChoice::ForDuration,
                repeat_count: "7".into(),
                duration_minutes: "90".into(),
            },
            hotkeys,
        }
    }

    fn read(json: &str) -> Settings {
        Settings::from_json(json.as_bytes())
    }

    #[test]
    fn every_setting_round_trips() {
        let json = changed().to_json();
        assert_eq!(read(&json), changed());
        assert_eq!(read(&Settings::default().to_json()), Settings::default());
        assert!(json.len() < 2048);
    }

    #[test]
    fn the_file_is_what_earlier_versions_wrote() {
        let json = r#"{
            "version": 1, "theme": "dark", "alwaysOnTop": true, "minimizeToTray": true, "tab": "macro",
            "mainWindow": { "x": -1500, "y": 40 },
            "autoClicker": {
                "hours": 1, "minutes": 2, "seconds": 3, "milliseconds": 4, "intervalJitterMs": 5,
                "button": "middle", "clickType": "double", "repeat": "count", "repeatCount": 250,
                "position": "fixed", "x": -1920, "y": 1079, "positionJitterPx": 3
            },
            "macro": { "speed": 0.25, "repeat": "forDuration", "repeatCount": 7, "durationMinutes": 90 },
            "hotkeys": { "startStop": "Ctrl+F6", "record": "A", "play": "", "emergency": "Shift+Esc" }
        }"#;
        assert_eq!(read(json), changed());
        let written: Value = serde_json::from_str(&changed().to_json()).unwrap();
        assert_eq!(written, serde_json::from_str::<Value>(json).unwrap());
    }

    #[test]
    fn a_file_that_is_no_settings_gives_the_defaults() {
        for json in ["", "not json", "[1, 2]", "null", "5", "{}", r#"{ "autoClicker": 5, "hotkeys": [] }"#] {
            assert_eq!(read(json), Settings::default(), "{json}");
        }
    }

    #[test]
    fn a_value_it_does_not_know_gives_the_default_of_that_setting_only() {
        let settings = read(
            r#"{
                "version": 9, "language": "id", "theme": "sepia", "alwaysOnTop": true, "minimizeToTray": 1,
                "tab": "editor",
                "autoClicker": {
                    "button": "x1", "clickType": "triple", "repeat": 5, "position": "fixed", "milliseconds": 30,
                    "seconds": "one"
                },
                "macro": { "speed": 3, "repeat": "count", "repeatCount": 4 }
            }"#,
        );
        let mut expected = Settings { always_on_top: true, ..Settings::default() };
        expected.auto_clicker.position_mode = PositionMode::Fixed;
        expected.auto_clicker.milliseconds = "30".into();
        expected.playback.repeat_count = "4".into();
        assert_eq!(settings, expected);
    }

    #[test]
    fn a_number_that_does_not_fit_its_field_gives_the_default() {
        for (json, hours, x) in [
            (r#"{ "hours": -1, "x": -99999999 }"#, "0", "-99999999"),
            (r#"{ "hours": 1000000000, "x": -100000000 }"#, "0", "0"),
            (r#"{ "hours": 999999999, "x": 1000000000 }"#, "999999999", "0"),
            (r#"{ "hours": 1.5, "x": 1e3 }"#, "0", "0"),
        ] {
            let clicker = read(&format!(r#"{{ "autoClicker": {json} }}"#)).auto_clicker;
            assert_eq!((clicker.hours.as_str(), clicker.x.as_str()), (hours, x), "{json}");
        }
    }

    #[test]
    fn a_field_without_a_number_comes_back_as_its_default() {
        let mut settings = Settings::default();
        settings.auto_clicker.milliseconds = String::new();
        settings.auto_clicker.hours = "12a".into();
        settings.auto_clicker.seconds = "0050".into();
        settings.playback.duration_minutes = "-1".into();

        let read = read(&settings.to_json());
        assert_eq!((read.auto_clicker.milliseconds.as_str(), read.auto_clicker.hours.as_str()), ("100", "0"));
        assert_eq!((read.auto_clicker.seconds.as_str(), read.playback.duration_minutes.as_str()), ("50", "5"));
    }

    #[test]
    fn half_a_window_position_is_none() {
        assert_eq!(read(r#"{ "mainWindow": { "x": 5 } }"#).position, None);
        assert_eq!(read(r#"{ "mainWindow": { "x": 5, "y": 3000000000 } }"#).position, None);
    }

    fn hotkeys(json: &str) -> [String; 4] {
        let hotkeys = read(&format!(r#"{{ "hotkeys": {json} }}"#)).hotkeys;
        HotkeyAction::ALL.map(|action| hotkeys.get(action).map_or(String::new(), |chord| chord.to_string()))
    }

    #[test]
    fn a_hotkey_it_cannot_use_keeps_its_default() {
        assert_eq!(hotkeys(r#"{ "startStop": "Ctrl+Banana", "record": "F10" }"#), ["F6", "F10", "F9", "Esc"]);
        assert_eq!(hotkeys(r#"{ "play": "", "emergency": "" }"#), ["F6", "F8", "", "Esc"]);
    }

    #[test]
    fn hotkeys_that_clash_all_go_back_to_the_defaults() {
        assert_eq!(hotkeys(r#"{ "startStop": "F10", "record": "F11", "play": "F10" }"#), ["F6", "F8", "F9", "Esc"]);
    }

    #[test]
    fn a_hotkey_in_the_file_means_what_it_fires_on() {
        assert_eq!(hotkeys(r#"{ "record": "Ctrl+A+B" }"#)[1], "Ctrl+B");
        assert_eq!(Key::parse("F10"), Some(Key(0x79)));
    }
}
