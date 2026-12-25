use super::{BlockKind, HoldTarget, KeyAction, Step};
use crate::clicking::{PositionMode, RepeatMode};
use crate::input::{ClickType, Direction, KeyChord, MouseButton, ScreenPoint, ScrollDirection, keys};
use crate::text::{CountError, parse_count};

/// The steps as the "Add step" menu lists them, in its order. What is done to a key or a mouse button is the step's
/// action, so a timed hold belongs to the keyboard or the mouse.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StepKind {
    Wait,
    Click,
    Scroll,
    Move,
    Key,
    Text,
    Repeat,
    HoldWhile,
}

impl StepKind {
    pub const ALL: [StepKind; 8] = [
        StepKind::Wait,
        StepKind::Click,
        StepKind::Scroll,
        StepKind::Move,
        StepKind::Key,
        StepKind::Text,
        StepKind::Repeat,
        StepKind::HoldWhile,
    ];

    pub fn of(step: &Step) -> StepKind {
        match step {
            Step::Wait { .. } => StepKind::Wait,
            Step::Click { .. } | Step::Button { .. } => StepKind::Click,
            Step::Scroll { .. } => StepKind::Scroll,
            Step::Move { .. } => StepKind::Move,
            Step::Key { .. } => StepKind::Key,
            Step::HoldFor { target: HoldTarget::Keys(_), .. } => StepKind::Key,
            Step::HoldFor { target: HoldTarget::Mouse { .. }, .. } => StepKind::Click,
            Step::Text(_) => StepKind::Text,
            Step::Block(block) => match block.kind {
                BlockKind::Repeat(_) => StepKind::Repeat,
                BlockKind::HoldWhile(_) => StepKind::HoldWhile,
            },
        }
    }

    /// The step the menu adds. `cursor` is where a new "Move cursor" goes.
    pub fn new_step(self, cursor: ScreenPoint) -> Step {
        match self {
            StepKind::Wait => Step::Wait { us: 1_000_000 },
            StepKind::Click => Step::Click { button: MouseButton::Left, click_type: ClickType::Single, at: None },
            StepKind::Scroll => Step::Scroll { direction: ScrollDirection::Down, ticks: 3, at: None },
            StepKind::Move => Step::move_to(cursor),
            StepKind::Key => Step::Key { keys: keys::A.into(), action: KeyAction::Press },
            StepKind::Text => Step::Text("text".into()),
            StepKind::Repeat => Step::repeat(Some(2), Vec::new()),
            StepKind::HoldWhile => Step::block(BlockKind::HoldWhile(HoldTarget::Keys(keys::SHIFT.into())), Vec::new()),
        }
    }
}

/// The "Action" of a mouse step.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ClickChoice {
    Once,
    Twice,
    Hold,
    Down,
    Up,
}

/// The "Action" of a keyboard step.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum KeyChoice {
    Press,
    Hold,
    Down,
    Up,
}

/// What a "Hold while" block holds.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum HoldChoice {
    Keys,
    Mouse,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum DurationUnit {
    Milliseconds,
    Seconds,
    Minutes,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StepField {
    Duration,
    Ticks,
    X,
    Y,
    Text,
    RepeatCount,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StepError {
    NotANumber,
    /// A comma in a number: it could be a decimal or a thousands separator, so it is not guessed.
    Comma,
    DurationTooLong,
    DurationTooShort,
    NotAWholeNumber,
    TicksOutOfRange,
    RepeatCountOutOfRange,
    TextEmpty,
    TextTooLong,
}

/// A field of the form that is wrong, and how.
pub type StepMistake = (StepField, StepError);

/// The settings of one step as the panel shows them: numbers and text as typed, everything else as a choice.
/// A form that is only looked at reads back as the same step.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct StepForm {
    pub kind: StepKind,
    pub duration: String,
    pub unit: DurationUnit,
    pub button: MouseButton,
    pub click: ClickChoice,
    pub direction: ScrollDirection,
    pub ticks: String,
    pub position: PositionMode,
    pub x: String,
    pub y: String,
    pub keys: KeyChord,
    pub key: KeyChoice,
    pub holds: HoldChoice,
    pub text: String,
    pub repeat: RepeatMode,
    pub repeat_count: String,
}

impl StepForm {
    pub fn new(step: &Step) -> StepForm {
        let mut form = StepForm {
            kind: StepKind::of(step),
            duration: "1".to_string(),
            unit: DurationUnit::Seconds,
            button: MouseButton::Left,
            click: ClickChoice::Once,
            direction: ScrollDirection::Down,
            ticks: "3".to_string(),
            position: PositionMode::Cursor,
            x: String::new(),
            y: String::new(),
            keys: keys::SHIFT.into(),
            key: KeyChoice::Press,
            holds: HoldChoice::Keys,
            text: String::new(),
            repeat: RepeatMode::Count,
            repeat_count: "5".to_string(),
        };
        match step {
            Step::Wait { us } => form.show_duration(*us),
            Step::Click { button, click_type, at } => {
                form.show_mouse(*button, *at);
                form.click = match click_type {
                    ClickType::Single => ClickChoice::Once,
                    ClickType::Double => ClickChoice::Twice,
                };
            }
            Step::Button { button, direction, at } => {
                form.show_mouse(*button, *at);
                form.click = match direction {
                    Direction::Down => ClickChoice::Down,
                    Direction::Up => ClickChoice::Up,
                };
            }
            Step::Scroll { direction, ticks, at } => {
                form.direction = *direction;
                form.ticks = ticks.to_string();
                form.show_position(*at);
            }
            Step::Move { to, .. } => form.show_position(Some(*to)),
            Step::Key { keys, action } => {
                form.keys = *keys;
                form.key = match action {
                    KeyAction::Press => KeyChoice::Press,
                    KeyAction::Down => KeyChoice::Down,
                    KeyAction::Up => KeyChoice::Up,
                };
            }
            Step::HoldFor { target, us } => {
                form.show_target(target);
                form.show_duration(*us);
                form.key = KeyChoice::Hold;
                form.click = ClickChoice::Hold;
            }
            Step::Text(text) => form.text = text.to_string(),
            Step::Block(block) => match &block.kind {
                BlockKind::Repeat(Some(count)) => form.repeat_count = count.to_string(),
                BlockKind::Repeat(None) => form.repeat = RepeatMode::UntilStopped,
                BlockKind::HoldWhile(target) => form.show_target(target),
            },
        }

        form
    }

    /// Whether the step takes the time in `duration`: a wait, or a key or button that is held for a while.
    pub fn has_duration(&self) -> bool {
        match self.kind {
            StepKind::Wait => true,
            StepKind::Key => self.key == KeyChoice::Hold,
            StepKind::Click => self.click == ClickChoice::Hold,
            _ => false,
        }
    }

    /// The actions to choose from. Down and up are what a recording is made of, and are only offered while the
    /// step is one of them: by hand, a timed hold or a "Hold while" block does the same and always releases.
    pub fn key_choices(&self) -> &'static [KeyChoice] {
        use KeyChoice::*;
        if matches!(self.key, Down | Up) { &[Press, Hold, Down, Up] } else { &[Press, Hold] }
    }

    /// The same for the mouse.
    pub fn click_choices(&self) -> &'static [ClickChoice] {
        use ClickChoice::*;
        if matches!(self.click, Down | Up) { &[Once, Twice, Hold, Down, Up] } else { &[Once, Twice, Hold] }
    }

    /// Switches to a fixed position. Empty coordinates start at the cursor, so that the step stays valid.
    pub fn fix_position(&mut self, cursor: ScreenPoint) {
        self.position = PositionMode::Fixed;
        for (field, value) in [(&mut self.x, cursor.x), (&mut self.y, cursor.y)] {
            if field.is_empty() {
                *field = value.to_string();
            }
        }
    }

    /// Switches what a "Hold while" block holds, starting like a new step: Shift, or the left button at the cursor.
    pub fn hold(&mut self, choice: HoldChoice) {
        if choice != self.holds {
            self.show_target(&match choice {
                HoldChoice::Keys => HoldTarget::Keys(keys::SHIFT.into()),
                HoldChoice::Mouse => HoldTarget::Mouse { button: MouseButton::Left, at: None },
            });
        }
    }

    /// The step the form describes, or every field that is wrong. Fields that do not matter for it are not looked
    /// at. A block comes without its steps: [`super::MacroEditor::set`] keeps the ones it has.
    pub fn read(&self) -> Result<Step, Vec<StepMistake>> {
        let mut reader = Reader { errors: Vec::new() };
        let step = self.step(&mut reader);
        match step {
            Some(step) if reader.errors.is_empty() => Ok(step),
            _ => Err(reader.errors),
        }
    }

    fn step(&self, reader: &mut Reader) -> Option<Step> {
        match self.kind {
            StepKind::Wait => Some(Step::Wait { us: reader.duration(self, 0)? }),
            StepKind::Click => {
                // Both are read before giving up, so that every mistake is shown.
                let at = reader.position(self);
                let us = if self.has_duration() { reader.duration(self, Step::MIN_HOLD_US)? } else { 0 };
                let (button, at) = (self.button, at?);
                Some(match self.click {
                    ClickChoice::Once => Step::Click { button, click_type: ClickType::Single, at },
                    ClickChoice::Twice => Step::Click { button, click_type: ClickType::Double, at },
                    ClickChoice::Hold => Step::HoldFor { target: HoldTarget::Mouse { button, at }, us },
                    ClickChoice::Down => Step::Button { button, direction: Direction::Down, at },
                    ClickChoice::Up => Step::Button { button, direction: Direction::Up, at },
                })
            }
            StepKind::Scroll => {
                let ticks = reader.count(&self.ticks, StepField::Ticks, Step::MAX_TICKS, StepError::TicksOutOfRange);
                let at = reader.position(self)?;
                Some(Step::Scroll { direction: self.direction, ticks: ticks?, at })
            }
            StepKind::Move => Some(Step::move_to(reader.point(self)?)),
            StepKind::Key => {
                let keys = self.keys;
                Some(match self.key {
                    KeyChoice::Press => Step::Key { keys, action: KeyAction::Press },
                    KeyChoice::Hold => {
                        let us = reader.duration(self, Step::MIN_HOLD_US)?;
                        Step::HoldFor { target: HoldTarget::Keys(keys), us }
                    }
                    KeyChoice::Down => Step::Key { keys, action: KeyAction::Down },
                    KeyChoice::Up => Step::Key { keys, action: KeyAction::Up },
                })
            }
            StepKind::Text => {
                let length = self.text.encode_utf16().count();
                if length == 0 {
                    return reader.error(StepField::Text, StepError::TextEmpty);
                }

                if length > Step::MAX_TEXT {
                    return reader.error(StepField::Text, StepError::TextTooLong);
                }

                Some(Step::Text(self.text.as_str().into()))
            }
            StepKind::Repeat => {
                let count = match self.repeat {
                    RepeatMode::UntilStopped => None,
                    RepeatMode::Count => Some(reader.count(
                        &self.repeat_count,
                        StepField::RepeatCount,
                        Step::MAX_REPEAT,
                        StepError::RepeatCountOutOfRange,
                    )?),
                };
                Some(Step::repeat(count, Vec::new()))
            }
            StepKind::HoldWhile => {
                let target = match self.holds {
                    HoldChoice::Keys => HoldTarget::Keys(self.keys),
                    HoldChoice::Mouse => HoldTarget::Mouse { button: self.button, at: reader.position(self)? },
                };
                Some(Step::block(BlockKind::HoldWhile(target), Vec::new()))
            }
        }
    }

    fn show_duration(&mut self, us: i64) {
        (self.duration, self.unit) = duration_field(us);
    }

    fn show_mouse(&mut self, button: MouseButton, at: Option<ScreenPoint>) {
        self.button = button;
        self.show_position(at);
    }

    fn show_position(&mut self, at: Option<ScreenPoint>) {
        self.position = if at.is_some() { PositionMode::Fixed } else { PositionMode::Cursor };
        self.x = at.map_or(String::new(), |at| at.x.to_string());
        self.y = at.map_or(String::new(), |at| at.y.to_string());
    }

    fn show_target(&mut self, target: &HoldTarget) {
        match target {
            HoldTarget::Keys(keys) => {
                self.holds = HoldChoice::Keys;
                self.keys = *keys;
            }
            HoldTarget::Mouse { button, at } => {
                self.holds = HoldChoice::Mouse;
                self.show_mouse(*button, *at);
            }
        }
    }
}

struct Reader {
    errors: Vec<StepMistake>,
}

impl Reader {
    fn error<T>(&mut self, field: StepField, error: StepError) -> Option<T> {
        self.errors.push((field, error));
        None
    }

    fn duration(&mut self, form: &StepForm, least: i64) -> Option<i64> {
        match parse_duration(&form.duration, form.unit) {
            Ok(us) if us < least => self.error(StepField::Duration, StepError::DurationTooShort),
            Ok(us) if us > Step::MAX_US => self.error(StepField::Duration, StepError::DurationTooLong),
            Ok(us) => Some(us),
            Err(error) => self.error(StepField::Duration, error),
        }
    }

    fn count(&mut self, text: &str, field: StepField, most: u32, out_of_range: StepError) -> Option<u32> {
        match parse_count(text, 1..=most) {
            Ok(count) => Some(count),
            Err(CountError::NotAWholeNumber) => self.error(field, StepError::NotAWholeNumber),
            Err(CountError::OutOfRange) => self.error(field, out_of_range),
        }
    }

    /// Where the step acts: `Some(None)` for wherever the cursor is.
    fn position(&mut self, form: &StepForm) -> Option<Option<ScreenPoint>> {
        match form.position {
            PositionMode::Cursor => Some(None),
            PositionMode::Fixed => self.point(form).map(Some),
        }
    }

    fn point(&mut self, form: &StepForm) -> Option<ScreenPoint> {
        let x = self.coordinate(&form.x, StepField::X);
        let y = self.coordinate(&form.y, StepField::Y);
        Some(ScreenPoint::new(x?, y?))
    }

    fn coordinate(&mut self, text: &str, field: StepField) -> Option<i32> {
        text.trim().parse().ok().or_else(|| self.error(field, StepError::NotAWholeNumber))
    }
}

impl DurationUnit {
    fn us(self) -> i64 {
        match self {
            DurationUnit::Milliseconds => 1_000,
            DurationUnit::Seconds => 1_000_000,
            DurationUnit::Minutes => 60_000_000,
        }
    }
}

/// A duration as a number and the largest unit that keeps it whole, or else in milliseconds with up to three
/// decimals, so that showing a recorded wait never changes it.
fn duration_field(us: i64) -> (String, DurationUnit) {
    for unit in [DurationUnit::Minutes, DurationUnit::Seconds] {
        if us != 0 && us % unit.us() == 0 {
            return ((us / unit.us()).to_string(), unit);
        }
    }

    let text = match us % 1_000 {
        0 => (us / 1_000).to_string(),
        rest => format!("{}.{rest:03}", us / 1_000).trim_end_matches('0').to_string(),
    };
    (text, DurationUnit::Milliseconds)
}

/// Reads a number such as `1.5` in a unit, rounded half up to whole microseconds.
fn parse_duration(text: &str, unit: DurationUnit) -> Result<i64, StepError> {
    let text = text.trim();
    if text.contains(',') {
        return Err(StepError::Comma);
    }

    let (whole, fraction) = text.split_once('.').unwrap_or((text, ""));
    let digits = |part: &str| part.bytes().all(|byte| byte.is_ascii_digit());
    if !digits(whole) || !digits(fraction) || (whole.is_empty() && fraction.is_empty()) {
        return Err(StepError::NotANumber);
    }

    // Only digits, so what does not parse is too large.
    let whole: i64 = if whole.is_empty() { 0 } else { whole.parse().map_err(|_| StepError::DurationTooLong)? };
    // More than nine decimals are far below a microsecond in every unit.
    let decimals = &fraction[..fraction.len().min(9)];
    let scale = 10i64.pow(decimals.len() as u32);
    let part = decimals.parse::<i64>().unwrap_or(0) * unit.us();
    let rounded = part / scale + i64::from(part % scale * 2 >= scale);
    whole.checked_mul(unit.us()).and_then(|us| us.checked_add(rounded)).ok_or(StepError::DurationTooLong)
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::DurationUnit::*;
    use super::*;
    use crate::input::keys::*;

    fn every_shape() -> Vec<Step> {
        use MouseButton::*;
        let mut steps = vec![
            Step::Wait { us: 16_700 },
            wait(0),
            click(Right, ClickType::Double, Some(at(412, 318))),
            click(Left, ClickType::Single, None),
            mouse_down(X1, Some(at(-5, 10))),
            mouse_up(Left, None),
            scroll(ScrollDirection::Left, 7, Some(at(640, 400))),
            move_to(1, 2),
            key_step(&[CTRL, S], KeyAction::Press),
            down(SHIFT),
            up(SHIFT),
            hold_for(W, 2000),
            hold_mouse_for(Middle, Some(at(3, 4)), 1),
            text("Budi\nSantoso"),
            repeat(5, vec![]),
            forever(vec![]),
            hold_while(SHIFT, vec![]),
            hold_mouse_while(Right, Some(at(1, 2)), vec![]),
        ];
        steps.extend(StepKind::ALL.map(|kind| kind.new_step(at(640, 360))));
        steps
    }

    fn changed(step: &Step, change: impl FnOnce(&mut StepForm)) -> StepForm {
        let mut form = StepForm::new(step);
        change(&mut form);
        form
    }

    #[test]
    fn a_form_that_is_only_looked_at_reads_back_as_the_same_step() {
        for step in every_shape() {
            assert_eq!(StepForm::new(&step).read(), Ok(step));
        }
    }

    #[test]
    fn new_steps_are_valid_and_of_their_kind() {
        for kind in StepKind::ALL {
            let step = kind.new_step(at(640, 360));
            assert!(step.is_valid(), "{step:?}");
            assert_eq!(StepKind::of(&step), kind);
        }

        assert_eq!(StepKind::Move.new_step(at(640, 360)), move_to(640, 360));
        assert_eq!(StepKind::Repeat.new_step(at(0, 0)), repeat(2, vec![]));
    }

    #[test]
    fn a_timed_hold_and_a_lone_press_belong_to_what_they_hold() {
        assert_eq!(StepKind::of(&hold_for(W, 5)), StepKind::Key);
        assert_eq!(StepKind::of(&hold_mouse_for(MouseButton::Left, None, 5)), StepKind::Click);
        assert_eq!(StepKind::of(&mouse_down(MouseButton::Left, None)), StepKind::Click);
    }

    #[test]
    fn a_position_at_the_cursor_leaves_the_coordinates_empty() {
        let form = StepForm::new(&click(MouseButton::Left, ClickType::Single, None));
        assert_eq!((form.position, form.x, form.y), (PositionMode::Cursor, String::new(), String::new()));
    }

    #[test]
    fn another_mouse_action_keeps_the_button_and_position() {
        let (button, place) = (MouseButton::Right, Some(at(7, 8)));
        let current = click(button, ClickType::Single, place);
        for (choice, expected) in [
            (ClickChoice::Twice, click(button, ClickType::Double, place)),
            (ClickChoice::Hold, hold_mouse_for(button, place, 1000)),
            (ClickChoice::Down, mouse_down(button, place)),
            (ClickChoice::Up, mouse_up(button, place)),
        ] {
            assert_eq!(changed(&current, |form| form.click = choice).read(), Ok(expected));
        }

        let held = hold_mouse_for(button, place, 500);
        assert_eq!(changed(&held, |form| form.click = ClickChoice::Once).read(), Ok(current));
    }

    #[test]
    fn another_keyboard_action_keeps_the_keys() {
        let current = key_step(&[CTRL, S], KeyAction::Press);
        let hold = Step::HoldFor { target: HoldTarget::Keys(chord(&[CTRL, S])), us: 1_000_000 };
        for (choice, expected) in [
            (KeyChoice::Press, current.clone()),
            (KeyChoice::Hold, hold),
            (KeyChoice::Down, key_step(&[CTRL, S], KeyAction::Down)),
            (KeyChoice::Up, key_step(&[CTRL, S], KeyAction::Up)),
        ] {
            assert_eq!(changed(&current, |form| form.key = choice).read(), Ok(expected));
        }
    }

    #[test]
    fn down_and_up_are_only_offered_for_steps_that_are_one_of_them() {
        for step in [press(F), hold_for(W, 5), click(MouseButton::Left, ClickType::Double, None)] {
            let form = StepForm::new(&step);
            assert_eq!((form.key_choices().len(), form.click_choices().len()), (2, 3), "{step:?}");
        }

        assert_eq!(StepForm::new(&up(W)).key_choices().len(), 4);
        assert_eq!(StepForm::new(&mouse_down(MouseButton::Left, None)).click_choices().len(), 5);
    }

    #[test]
    fn only_waits_and_timed_holds_have_a_duration() {
        for step in every_shape() {
            let timed = matches!(step, Step::Wait { .. } | Step::HoldFor { .. });
            assert_eq!(StepForm::new(&step).has_duration(), timed, "{step:?}");
        }
    }

    #[test]
    fn fields_that_do_not_matter_are_not_checked() {
        let form = changed(&hold_for(W, 5), |form| {
            form.key = KeyChoice::Press;
            form.duration = "abc".into();
            form.x = "?".into();
        });
        assert_eq!(form.read(), Ok(press(W)));
    }

    #[test]
    fn mistakes_name_their_field() {
        use StepError::*;
        use StepField::{Duration, RepeatCount, Text, Ticks, X, Y};
        type Change = fn(&mut StepForm);
        let scrolling = || scroll(ScrollDirection::Down, 3, None);
        let clicking = || click(MouseButton::Left, ClickType::Single, Some(at(1, 1)));
        let cases: Vec<(Step, Change, Vec<StepMistake>)> = vec![
            (wait(1000), |f| f.duration = "1,5".into(), vec![(Duration, Comma)]),
            (wait(1000), |f| f.duration = "abc".into(), vec![(Duration, NotANumber)]),
            (wait(60_000), |f| f.duration = "1441".into(), vec![(Duration, DurationTooLong)]),
            (wait(1000), |f| f.duration = "99999999999999999999".into(), vec![(Duration, DurationTooLong)]),
            (hold_for(W, 5), |f| f.duration = "0.5".into(), vec![(Duration, DurationTooShort)]),
            (
                hold_mouse_for(MouseButton::Left, Some(at(1, 1)), 5),
                |f| (f.x, f.duration) = (String::new(), "0".into()),
                vec![(X, NotAWholeNumber), (Duration, DurationTooShort)],
            ),
            (scrolling(), |f| f.ticks = "0".into(), vec![(Ticks, TicksOutOfRange)]),
            (scrolling(), |f| f.ticks = "101".into(), vec![(Ticks, TicksOutOfRange)]),
            (scrolling(), |f| f.ticks = "x".into(), vec![(Ticks, NotAWholeNumber)]),
            (
                clicking(),
                |f| (f.x, f.y) = ("1.5".into(), String::new()),
                vec![(X, NotAWholeNumber), (Y, NotAWholeNumber)],
            ),
            (clicking(), |f| f.x = "99999999999".into(), vec![(X, NotAWholeNumber)]),
            (repeat(5, vec![]), |f| f.repeat_count = "0".into(), vec![(RepeatCount, RepeatCountOutOfRange)]),
            (repeat(5, vec![]), |f| f.repeat_count = "1000001".into(), vec![(RepeatCount, RepeatCountOutOfRange)]),
            (text("a"), |f| f.text = String::new(), vec![(Text, TextEmpty)]),
            (text("a"), |f| f.text = "x".repeat(10_001), vec![(Text, TextTooLong)]),
        ];
        for (step, change, expected) in cases {
            let form = changed(&step, change);
            assert_eq!(form.read(), Err(expected), "{form:?}");
        }
    }

    #[test]
    fn a_fixed_position_starts_at_the_cursor_but_keeps_what_was_typed() {
        let step = click(MouseButton::Left, ClickType::Single, None);
        let form = changed(&step, |form| form.fix_position(at(100, -20)));
        assert_eq!(form.read(), Ok(click(MouseButton::Left, ClickType::Single, Some(at(100, -20)))));

        let form = changed(&step, |form| {
            form.x = "5".into();
            form.fix_position(at(100, -20));
        });
        assert_eq!((form.x.as_str(), form.y.as_str()), ("5", "-20"));
    }

    #[test]
    fn holding_something_else_starts_like_a_new_step() {
        let mouse = changed(&hold_while(W, vec![]), |form| form.hold(HoldChoice::Mouse));
        assert_eq!(mouse.read(), Ok(hold_mouse_while(MouseButton::Left, None, vec![])));

        let right = hold_mouse_while(MouseButton::Right, Some(at(1, 2)), vec![]);
        assert_eq!(changed(&right, |form| form.hold(HoldChoice::Keys)).read(), Ok(hold_while(SHIFT, vec![])));
        assert_eq!(changed(&right, |form| form.hold(HoldChoice::Mouse)).read(), Ok(right));
    }

    #[test]
    fn durations_use_the_largest_whole_unit() {
        for (us, number, unit) in [
            (0, "0", Milliseconds),
            (1_000, "1", Milliseconds),
            (1_500_000, "1500", Milliseconds),
            (2_000_000, "2", Seconds),
            (90_000_000, "90", Seconds),
            (120_000_000, "2", Minutes),
            (16_700, "16.7", Milliseconds),
            (16_732, "16.732", Milliseconds),
            (100_010, "100.01", Milliseconds),
            (1, "0.001", Milliseconds),
            (Step::MAX_US, "1440", Minutes),
        ] {
            assert_eq!(duration_field(us), (number.to_string(), unit));
            assert_eq!(parse_duration(number, unit), Ok(us));
        }
    }

    #[test]
    fn durations_are_read_in_their_unit() {
        for (text, unit, us) in [
            ("1.5", Seconds, 1_500_000),
            (" 3 ", Minutes, 180_000_000),
            ("0.0005", Milliseconds, 1),
            ("0.0004", Milliseconds, 0),
            (".5", Seconds, 500_000),
            ("5.", Seconds, 5_000_000),
            ("0.333333333333333333333333", Minutes, 20_000_000),
        ] {
            assert_eq!(parse_duration(text, unit), Ok(us), "{text}");
        }

        for text in ["", ".", "-", "-5", "+5", "abc", "1.2.3", "1e3", "１"] {
            assert_eq!(parse_duration(text, Seconds), Err(StepError::NotANumber), "{text}");
        }

        assert_eq!(parse_duration("1,500", Seconds), Err(StepError::Comma));
        assert_eq!(parse_duration("9223372036854775807", Minutes), Err(StepError::DurationTooLong));
    }
}
