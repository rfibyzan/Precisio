//! `.precisio` files: versioned JSON holding a macro's steps.
//!
//! Steps are turned into the model one by one while the JSON is read, and back while it is written, so a long
//! recording never exists a second time in memory.

use std::borrow::Cow;
use std::fmt;

use serde::de::{Deserialize, Deserializer, SeqAccess, Visitor};
use serde::{Serialize, Serializer};

use super::{BlockKind, HoldTarget, KeyAction, MAX_DEPTH, Step};
use crate::input::{ClickType, Direction, Key, KeyChord, MouseButton, ScreenPoint, ScrollDirection};

pub const VERSION: i32 = 1;

/// The largest file Precisio opens; anything larger is refused before it is read.
pub const MAX_BYTES: u64 = 64 * 1024 * 1024;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum FormatErrorKind {
    /// Not JSON, or a value of the wrong JSON type.
    InvalidJson,
    /// No `version`, or one this build does not know (such as a file from a newer Precisio).
    UnsupportedVersion,
    UnknownStepType,
    MissingField,
    /// A value outside its allowed range, an unknown name, or a combination that is not allowed.
    InvalidValue,
}

/// A macro file could not be read. Nothing of it is loaded.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct FormatError {
    pub kind: FormatErrorKind,
    /// Where in the file, such as `steps[1].steps[0].keys`; empty for the file as a whole.
    pub path: String,
}

impl FormatError {
    fn new(kind: FormatErrorKind, path: impl Into<String>) -> FormatError {
        FormatError { kind, path: path.into() }
    }

    /// The same error, seen from the list or object around it.
    fn inside(self, outer: &str) -> FormatError {
        let dot = if self.path.is_empty() || self.path.starts_with('[') { "" } else { "." };
        FormatError { path: format!("{outer}{dot}{}", self.path), ..self }
    }
}

impl fmt::Display for FormatError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(f, "{:?} at \"{}\"", self.kind, self.path)
    }
}

impl std::error::Error for FormatError {}

pub fn write(steps: &[Step]) -> String {
    #[derive(Serialize)]
    struct File<'a> {
        version: i32,
        steps: StepsOut<'a>,
    }

    serde_json::to_string_pretty(&File { version: VERSION, steps: StepsOut(steps) })
        .expect("steps have only string keys and no failing parts")
}

pub fn read(json: &[u8]) -> Result<Vec<Step>, FormatError> {
    #[derive(serde::Deserialize)]
    struct File<'a> {
        version: Option<i32>,
        #[serde(borrow)]
        steps: Option<StepsIn<'a>>,
    }

    let json = json.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(json);
    let file: File = serde_json::from_slice(json).map_err(|_| FormatError::new(FormatErrorKind::InvalidJson, ""))?;
    if file.version != Some(VERSION) {
        return Err(FormatError::new(FormatErrorKind::UnsupportedVersion, ""));
    }

    let steps = required(file.steps, "steps")?.0.map_err(|error| error.inside("steps"))?;
    check_depth(&steps, 0).map_err(|error| error.inside("steps"))?;
    Ok(steps)
}

fn check_depth(steps: &[Step], depth: usize) -> Result<(), FormatError> {
    for (i, step) in steps.iter().enumerate() {
        let Some(block) = step.as_block() else { continue };
        if depth == MAX_DEPTH {
            return Err(FormatError::new(FormatErrorKind::InvalidValue, format!("[{i}]")));
        }

        check_depth(&block.steps, depth + 1).map_err(|error| error.inside(&format!("[{i}].steps")))?;
    }

    Ok(())
}

#[derive(serde::Deserialize, Serialize)]
struct Point {
    #[serde(default)]
    x: i32,
    #[serde(default)]
    y: i32,
}

impl From<ScreenPoint> for Point {
    fn from(point: ScreenPoint) -> Point {
        Point { x: point.x, y: point.y }
    }
}

impl From<Point> for ScreenPoint {
    fn from(point: Point) -> ScreenPoint {
        ScreenPoint::new(point.x, point.y)
    }
}

/// One step as the file has it: every field of every type, of which each type uses a few.
#[derive(serde::Deserialize)]
#[serde(rename_all = "camelCase")]
struct StepIn<'a> {
    #[serde(borrow, rename = "type")]
    step_type: Option<Cow<'a, str>>,
    duration_us: Option<i64>,
    #[serde(borrow)]
    button: Option<Cow<'a, str>>,
    count: Option<i32>,
    #[serde(borrow)]
    action: Option<Cow<'a, str>>,
    #[serde(borrow)]
    direction: Option<Cow<'a, str>>,
    ticks: Option<i32>,
    at: Option<Point>,
    to: Option<Point>,
    #[serde(borrow)]
    keys: Option<Vec<Option<Cow<'a, str>>>>,
    #[serde(borrow)]
    text: Option<Cow<'a, str>>,
    #[serde(borrow)]
    steps: Option<StepsIn<'a>>,
}

/// The steps of a list, or the first thing wrong with them. The rest of the JSON is still read, so a file that is
/// not JSON at all says so.
struct StepsIn<'a>(Result<Vec<Step>, FormatError>, std::marker::PhantomData<&'a ()>);

impl<'de: 'a, 'a> Deserialize<'de> for StepsIn<'a> {
    fn deserialize<D: Deserializer<'de>>(deserializer: D) -> Result<Self, D::Error> {
        struct List;

        impl<'de> Visitor<'de> for List {
            type Value = Result<Vec<Step>, FormatError>;

            fn expecting(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
                f.write_str("a list of steps")
            }

            fn visit_seq<A: SeqAccess<'de>>(self, mut seq: A) -> Result<Self::Value, A::Error> {
                let mut steps = Ok(Vec::new());
                let mut index = 0;
                while let Some(step) = seq.next_element::<Option<StepIn>>()? {
                    if let Ok(list) = &mut steps {
                        let step = step.ok_or(FormatError::new(FormatErrorKind::InvalidValue, ""));
                        match step.and_then(StepIn::into_step) {
                            Ok(step) => list.push(step),
                            Err(error) => steps = Err(error.inside(&format!("[{index}]"))),
                        }
                    }

                    index += 1;
                }

                Ok(steps)
            }
        }

        Ok(StepsIn(deserializer.deserialize_seq(List)?, std::marker::PhantomData))
    }
}

fn required<T>(value: Option<T>, field: &str) -> Result<T, FormatError> {
    value.ok_or_else(|| FormatError::new(FormatErrorKind::MissingField, field))
}

fn invalid(field: &str) -> FormatError {
    FormatError::new(FormatErrorKind::InvalidValue, field)
}

/// Looks up a name the file uses for a value.
fn named<T: Copy>(name: Option<Cow<str>>, field: &str, names: &[(&str, T)]) -> Result<T, FormatError> {
    let name = required(name, field)?;
    names.iter().find(|(known, _)| *known == name).map(|&(_, value)| value).ok_or_else(|| invalid(field))
}

fn name_of<T: PartialEq>(value: T, names: &[(&'static str, T)]) -> &'static str {
    names.iter().find(|(_, known)| *known == value).expect("every value has a name").0
}

const BUTTONS: [(&str, MouseButton); 5] = [
    ("left", MouseButton::Left),
    ("right", MouseButton::Right),
    ("middle", MouseButton::Middle),
    ("x1", MouseButton::X1),
    ("x2", MouseButton::X2),
];
const BUTTON_ACTIONS: [(&str, Direction); 2] = [("down", Direction::Down), ("up", Direction::Up)];
const KEY_ACTIONS: [(&str, KeyAction); 3] =
    [("press", KeyAction::Press), ("down", KeyAction::Down), ("up", KeyAction::Up)];
const DIRECTIONS: [(&str, ScrollDirection); 4] = [
    ("up", ScrollDirection::Up),
    ("down", ScrollDirection::Down),
    ("left", ScrollDirection::Left),
    ("right", ScrollDirection::Right),
];

impl StepIn<'_> {
    fn into_step(self) -> Result<Step, FormatError> {
        let at = self.at.map(ScreenPoint::from);
        // A number that does not even fit its type is as far out of range as one the model refuses.
        let unsigned = |value: i32| u32::try_from(value).map_err(|_| invalid(""));
        let step = match required(self.step_type, "type")?.as_ref() {
            "wait" => Step::Wait { us: required(self.duration_us, "durationUs")? },
            "click" => Step::Click {
                button: named(self.button, "button", &BUTTONS)?,
                click_type: match required(self.count, "count")? {
                    1 => ClickType::Single,
                    2 => ClickType::Double,
                    _ => return Err(invalid("")),
                },
                at,
            },
            "mouseButton" => Step::Button {
                button: named(self.button, "button", &BUTTONS)?,
                direction: named(self.action, "action", &BUTTON_ACTIONS)?,
                at,
            },
            "scroll" => Step::Scroll {
                direction: named(self.direction, "direction", &DIRECTIONS)?,
                ticks: unsigned(required(self.ticks, "ticks")?)?,
                at,
            },
            "move" => Step::move_to(required(self.to, "to")?.into()),
            "key" => Step::Key { keys: chord(self.keys)?, action: named(self.action, "action", &KEY_ACTIONS)? },
            "holdFor" => Step::HoldFor {
                target: target(self.keys, self.button, at)?,
                us: required(self.duration_us, "durationUs")?,
            },
            "typeText" => Step::Text(required(self.text, "text")?.into()),
            "repeat" => {
                let steps = block_steps(self.steps)?;
                Step::repeat(self.count.map(unsigned).transpose()?, steps)
            }
            "holdWhile" => {
                let target = target(self.keys, self.button, at)?;
                Step::block(BlockKind::HoldWhile(target), block_steps(self.steps)?)
            }
            _ => return Err(FormatError::new(FormatErrorKind::UnknownStepType, "")),
        };
        if step.is_valid() { Ok(step) } else { Err(invalid("")) }
    }
}

fn block_steps(steps: Option<StepsIn>) -> Result<Vec<Step>, FormatError> {
    required(steps, "steps")?.0.map_err(|error| error.inside("steps"))
}

fn chord(names: Option<Vec<Option<Cow<str>>>>) -> Result<KeyChord, FormatError> {
    let keys: Option<Vec<Key>> = required(names, "keys")?.iter().map(|name| Key::parse(name.as_deref()?)).collect();
    keys.and_then(|keys| KeyChord::new(&keys)).ok_or_else(|| invalid("keys"))
}

/// A hold needs either keys or a button, not both.
fn target(
    keys: Option<Vec<Option<Cow<str>>>>,
    button: Option<Cow<str>>,
    at: Option<ScreenPoint>,
) -> Result<HoldTarget, FormatError> {
    match (keys, button) {
        (keys @ Some(_), None) => Ok(HoldTarget::Keys(chord(keys)?)),
        (None, button @ Some(_)) => Ok(HoldTarget::Mouse { button: named(button, "button", &BUTTONS)?, at }),
        _ => Err(invalid("")),
    }
}

struct StepsOut<'a>(&'a [Step]);

impl Serialize for StepsOut<'_> {
    fn serialize<S: Serializer>(&self, serializer: S) -> Result<S::Ok, S::Error> {
        serializer.collect_seq(self.0.iter().map(StepOut::new))
    }
}

struct KeysOut(KeyChord);

impl Serialize for KeysOut {
    fn serialize<S: Serializer>(&self, serializer: S) -> Result<S::Ok, S::Error> {
        serializer.collect_seq(self.0.keys().iter().map(|key| key.name()))
    }
}

/// [`StepIn`] the other way round, without the fields a step does not use.
#[derive(Default, Serialize)]
#[serde(rename_all = "camelCase")]
struct StepOut<'a> {
    #[serde(rename = "type")]
    step_type: &'static str,
    #[serde(skip_serializing_if = "Option::is_none")]
    duration_us: Option<i64>,
    #[serde(skip_serializing_if = "Option::is_none")]
    button: Option<&'static str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    count: Option<u32>,
    #[serde(skip_serializing_if = "Option::is_none")]
    action: Option<&'static str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    direction: Option<&'static str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    ticks: Option<u32>,
    #[serde(skip_serializing_if = "Option::is_none")]
    at: Option<Point>,
    #[serde(skip_serializing_if = "Option::is_none")]
    to: Option<Point>,
    #[serde(skip_serializing_if = "Option::is_none")]
    keys: Option<KeysOut>,
    #[serde(skip_serializing_if = "Option::is_none")]
    text: Option<&'a str>,
    #[serde(skip_serializing_if = "Option::is_none")]
    steps: Option<StepsOut<'a>>,
}

impl<'a> StepOut<'a> {
    fn new(step: &'a Step) -> StepOut<'a> {
        let none = StepOut::default();
        match step {
            Step::Wait { us } => StepOut { step_type: "wait", duration_us: Some(*us), ..none },
            Step::Click { button, click_type, at } => StepOut {
                step_type: "click",
                button: Some(name_of(*button, &BUTTONS)),
                count: Some(click_type.count()),
                at: at.map(Point::from),
                ..none
            },
            Step::Button { button, direction, at } => StepOut {
                step_type: "mouseButton",
                button: Some(name_of(*button, &BUTTONS)),
                action: Some(name_of(*direction, &BUTTON_ACTIONS)),
                at: at.map(Point::from),
                ..none
            },
            Step::Scroll { direction, ticks, at } => StepOut {
                step_type: "scroll",
                direction: Some(name_of(*direction, &DIRECTIONS)),
                ticks: Some(*ticks),
                at: at.map(Point::from),
                ..none
            },
            Step::Move { to, .. } => StepOut { step_type: "move", to: Some((*to).into()), ..none },
            Step::Key { keys, action } => StepOut {
                step_type: "key",
                keys: Some(KeysOut(*keys)),
                action: Some(name_of(*action, &KEY_ACTIONS)),
                ..none
            },
            Step::HoldFor { target, us } => {
                StepOut { step_type: "holdFor", duration_us: Some(*us), ..none }.with_target(target)
            }
            Step::Text(text) => StepOut { step_type: "typeText", text: Some(text), ..none },
            Step::Block(block) => {
                let steps = Some(StepsOut(&block.steps));
                match &block.kind {
                    BlockKind::Repeat(count) => StepOut { step_type: "repeat", count: *count, steps, ..none },
                    BlockKind::HoldWhile(target) => {
                        StepOut { step_type: "holdWhile", steps, ..none }.with_target(target)
                    }
                }
            }
        }
    }

    fn with_target(self, target: &HoldTarget) -> StepOut<'a> {
        match target {
            HoldTarget::Keys(keys) => StepOut { keys: Some(KeysOut(*keys)), ..self },
            HoldTarget::Mouse { button, at } => {
                StepOut { button: Some(name_of(*button, &BUTTONS)), at: at.map(Point::from), ..self }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::FormatErrorKind::*;
    use super::*;
    use crate::input::keys::*;

    fn round_trip(steps: Vec<Step>) {
        assert_eq!(read(write(&steps).as_bytes()), Ok(steps));
    }

    #[test]
    fn every_step_type_round_trips() {
        round_trip(vec![
            wait(1000),
            click(MouseButton::X2, ClickType::Double, Some(at(-5, 7))),
            mouse_down(MouseButton::Left, None),
            mouse_up(MouseButton::Middle, Some(at(0, 0))),
            scroll(ScrollDirection::Left, 3, None),
            move_to(1, 2),
            key_step(&[CTRL, S], KeyAction::Down),
            press(Key(0x7E)),
            hold_for(W, 2000),
            hold_mouse_for(MouseButton::Right, Some(at(3, 4)), 1500),
            text("Budi ✓ 😀\n\"q\""),
            forever(vec![wait(1), repeat(5, vec![hold_while(SHIFT, vec![press(A)])])]),
            hold_mouse_while(MouseButton::Left, None, vec![]),
        ]);
        round_trip(vec![]);
    }

    #[test]
    fn keys_without_names_survive_a_save() {
        for code in [0, 0xFF, 0x100, 0xFFFF] {
            round_trip(vec![press(Key(code))]);
        }
    }

    #[test]
    fn written_file_has_the_documented_shape() {
        assert_eq!(
            write(&[repeat(5, vec![press(F)]), text("Budi ✓"), click(MouseButton::Left, ClickType::Single, None)]),
            r#"{
  "version": 1,
  "steps": [
    {
      "type": "repeat",
      "count": 5,
      "steps": [
        {
          "type": "key",
          "action": "press",
          "keys": [
            "F"
          ]
        }
      ]
    },
    {
      "type": "typeText",
      "text": "Budi ✓"
    },
    {
      "type": "click",
      "button": "left",
      "count": 1
    }
  ]
}"#
        );
    }

    #[test]
    fn repeat_without_count_is_forever() {
        let json = r#"{"version":1,"steps":[{"type":"repeat","steps":[{"type":"wait","durationUs":1000}]}]}"#;
        assert_eq!(read(json.as_bytes()), Ok(vec![forever(vec![wait(1)])]));
    }

    #[test]
    fn unknown_fields_and_a_byte_order_mark_are_ignored() {
        let json = "\u{feff}{\"version\":1,\"author\":\"x\",\"steps\":[{\"type\":\"wait\",\"durationUs\":5000,\"note\":\"hi\"}]}";
        assert_eq!(read(json.as_bytes()), Ok(vec![wait(5)]));
    }

    #[test]
    fn eight_levels_of_blocks_open_and_nine_do_not() {
        let nested = |levels| (0..levels).fold(wait(1), |inner, _| repeat(2, vec![inner]));
        round_trip(vec![nested(8)]);
        assert_eq!(
            read(write(&[wait(1), nested(9)]).as_bytes()),
            Err(FormatError::new(InvalidValue, format!("steps[1]{}", ".steps[0]".repeat(8))))
        );
    }

    #[test]
    fn bad_files_report_reason_and_path() {
        for (json, kind, path) in [
            ("not json", InvalidJson, ""),
            ("null", InvalidJson, ""),
            (r#"{"steps":[]}"#, UnsupportedVersion, ""),
            (r#"{"version":2,"steps":[{"type":"new"}]}"#, UnsupportedVersion, ""),
            (r#"{"version":1}"#, MissingField, "steps"),
            (r#"{"version":1,"steps":[{"type":"teleport"}]}"#, UnknownStepType, "steps[0]"),
            (r#"{"version":1,"steps":[{"durationUs":5}]}"#, MissingField, "steps[0].type"),
            (r#"{"version":1,"steps":[{"type":"wait"}]}"#, MissingField, "steps[0].durationUs"),
            (r#"{"version":1,"steps":[{"type":"wait","durationUs":-1}]}"#, InvalidValue, "steps[0]"),
            (r#"{"version":1,"steps":[{"type":"repeat","count":0,"steps":[]}]}"#, InvalidValue, "steps[0]"),
            (r#"{"version":1,"steps":[{"type":"repeat","count":-1,"steps":[]}]}"#, InvalidValue, "steps[0]"),
            (r#"{"version":1,"steps":[{"type":"repeat"}]}"#, MissingField, "steps[0].steps"),
            (
                r#"{"version":1,"steps":[{"type":"repeat","steps":[{"type":"key","keys":["Hyper"],"action":"press"}]}]}"#,
                InvalidValue,
                "steps[0].steps[0].keys",
            ),
            (r#"{"version":1,"steps":[{"type":"click","button":"thumb","count":1}]}"#, InvalidValue, "steps[0].button"),
            (r#"{"version":1,"steps":[{"type":"click","button":"left","count":3}]}"#, InvalidValue, "steps[0]"),
            (
                r#"{"version":1,"steps":[{"type":"holdFor","keys":["W"],"button":"left","durationUs":5000}]}"#,
                InvalidValue,
                "steps[0]",
            ),
            (r#"{"version":1,"steps":[{"type":"holdFor","durationUs":5000}]}"#, InvalidValue, "steps[0]"),
            (r#"{"version":1,"steps":[{"type":"wait","durationUs":"soon"}]}"#, InvalidJson, ""),
            (r#"{"version":1,"steps":[{"type":"new"},{"type":"wait","durationUs":"soon"}]}"#, InvalidJson, ""),
            (r#"{"version":1,"steps":[{"type":"wait","durationUs":9223372036854775807}]}"#, InvalidValue, "steps[0]"),
            (r#"{"version":1,"steps":[{"type":"wait","durationUs":1},null]}"#, InvalidValue, "steps[1]"),
            (r#"{"version":1,"steps":[{"type":"repeat","steps":[null]}]}"#, InvalidValue, "steps[0].steps[0]"),
            (r#"{"version":1,"steps":[{"type":"key","keys":[null],"action":"press"}]}"#, InvalidValue, "steps[0].keys"),
        ] {
            assert_eq!(read(json.as_bytes()), Err(FormatError::new(kind, path)), "{json}");
        }
    }
}
