use super::AutoClickerSettings;
use crate::input::{ClickType, MouseButton, ScreenPoint};
use crate::time::Time;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RepeatMode {
    UntilStopped,
    Count,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PositionMode {
    Cursor,
    Fixed,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum AutoClickerField {
    Hours,
    Minutes,
    Seconds,
    Milliseconds,
    IntervalJitter,
    RepeatCount,
    X,
    Y,
    PositionJitter,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum FormError {
    NotAWholeNumber,
    IntervalTooShort,
    IntervalTooLong,
    JitterTooLarge,
    RepeatCountTooSmall,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct FieldError {
    pub field: AutoClickerField,
    pub error: FormError,
}

/// The auto clicker settings as the user typed them.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct AutoClickerForm {
    pub hours: String,
    pub minutes: String,
    pub seconds: String,
    pub milliseconds: String,
    pub interval_jitter: String,
    pub button: MouseButton,
    pub click_type: ClickType,
    pub repeat_mode: RepeatMode,
    pub repeat_count: String,
    pub position_mode: PositionMode,
    pub x: String,
    pub y: String,
    pub position_jitter: String,
}

impl Default for AutoClickerForm {
    fn default() -> AutoClickerForm {
        let zero = || "0".to_string();
        AutoClickerForm {
            hours: zero(),
            minutes: zero(),
            seconds: zero(),
            milliseconds: "100".to_string(),
            interval_jitter: zero(),
            button: MouseButton::Left,
            click_type: ClickType::Single,
            repeat_mode: RepeatMode::UntilStopped,
            repeat_count: "10".to_string(),
            position_mode: PositionMode::Cursor,
            x: zero(),
            y: zero(),
            position_jitter: zero(),
        }
    }
}

impl AutoClickerForm {
    pub const MAXIMUM_INTERVAL: Time = Time::from_secs(24 * 60 * 60);

    /// Writes the interval the way people say it, 5000 ms as 5 s and 90 min as 1 h 30 min, so each part stays short.
    /// Parts that cannot be read, or an interval that is out of range, stay as they were typed.
    pub fn tidy_interval(&mut self) {
        if let Some(interval) = self.interval() {
            self.set_interval(interval);
        }
    }

    /// Shows `interval` in the four interval fields.
    pub fn set_interval(&mut self, interval: Time) {
        let total = interval.as_millis();
        self.hours = (total / 3_600_000).to_string();
        self.minutes = (total / 60_000 % 60).to_string();
        self.seconds = (total / 1_000 % 60).to_string();
        self.milliseconds = (total % 1_000).to_string();
    }

    /// The interval the four fields give together, if it is one the auto clicker can use.
    pub fn interval(&self) -> Option<Time> {
        Reader { errors: Vec::new() }.interval(self)
    }

    /// Turns the typed values into settings, or lists every field that is wrong, in form order. Fields the chosen
    /// modes do not use are not checked.
    pub fn parse(&self) -> Result<AutoClickerSettings, Vec<FieldError>> {
        use AutoClickerField::*;
        let mut reader = Reader { errors: Vec::new() };

        let interval = reader.interval(self);
        let jitter = reader.count_or_zero(&self.interval_jitter, IntervalJitter).map(Time::from_millis);

        if let (Some(interval), Some(jitter)) = (interval, jitter)
            && jitter * 2 >= interval
        {
            reader.error(IntervalJitter, FormError::JitterTooLarge);
        }

        let mut repeat_count = None;
        if self.repeat_mode == RepeatMode::Count {
            repeat_count = reader.count(&self.repeat_count, RepeatCount).map(|count| count as u32);
            if repeat_count == Some(0) {
                reader.error(RepeatCount, FormError::RepeatCountTooSmall);
            }
        }

        let mut fixed_position = None;
        let mut position_jitter = 0;
        if self.position_mode == PositionMode::Fixed {
            let x = reader.coordinate(&self.x, X);
            let y = reader.coordinate(&self.y, Y);
            position_jitter = reader.count_or_zero(&self.position_jitter, PositionJitter).unwrap_or(0) as i32;
            fixed_position = x.zip(y).map(|(x, y)| ScreenPoint::new(x, y));
        }

        match (interval, jitter) {
            (Some(interval), Some(interval_jitter)) if reader.errors.is_empty() => Ok(AutoClickerSettings {
                interval,
                button: self.button,
                click_type: self.click_type,
                repeat_count,
                fixed_position,
                interval_jitter,
                position_jitter,
            }),
            _ => Err(reader.errors),
        }
    }
}

struct Reader {
    errors: Vec<FieldError>,
}

impl Reader {
    fn error(&mut self, field: AutoClickerField, error: FormError) {
        self.errors.push(FieldError { field, error });
    }

    fn interval(&mut self, form: &AutoClickerForm) -> Option<Time> {
        use AutoClickerField::*;
        let hours = self.count_or_zero(&form.hours, Hours);
        let minutes = self.count_or_zero(&form.minutes, Minutes);
        let seconds = self.count_or_zero(&form.seconds, Seconds);
        let milliseconds = self.count_or_zero(&form.milliseconds, Milliseconds);

        // Whole milliseconds: four 32-bit parts cannot overflow an i64.
        let total = hours? * 3_600_000 + minutes? * 60_000 + seconds? * 1_000 + milliseconds?;
        if total < AutoClickerSettings::MINIMUM_INTERVAL.as_millis() {
            self.error(Milliseconds, FormError::IntervalTooShort);
            None
        } else if total > AutoClickerForm::MAXIMUM_INTERVAL.as_millis() {
            self.error(Hours, FormError::IntervalTooLong);
            None
        } else {
            Some(Time::from_millis(total))
        }
    }

    /// A non-negative whole number that fits 31 bits: digits only, no sign, separators or decimals.
    fn count(&mut self, text: &str, field: AutoClickerField) -> Option<i64> {
        let text = text.trim();
        let value = if text.bytes().all(|b| b.is_ascii_digit()) { text.parse::<i32>().ok() } else { None };
        if value.is_none() {
            self.error(field, FormError::NotAWholeNumber);
        }

        value.map(i64::from)
    }

    /// Like [`Reader::count`], with a blank field meaning zero.
    fn count_or_zero(&mut self, text: &str, field: AutoClickerField) -> Option<i64> {
        if text.trim().is_empty() { Some(0) } else { self.count(text, field) }
    }

    /// A whole number that may be negative: monitors left of or above the primary have negative coordinates.
    fn coordinate(&mut self, text: &str, field: AutoClickerField) -> Option<i32> {
        let value = text.trim().parse().ok();
        if value.is_none() {
            self.error(field, FormError::NotAWholeNumber);
        }

        value
    }
}

#[cfg(test)]
mod tests {
    use super::AutoClickerField::*;
    use super::FormError::*;
    use super::*;

    fn form(change: impl FnOnce(&mut AutoClickerForm)) -> Result<AutoClickerSettings, Vec<FieldError>> {
        let mut form = AutoClickerForm::default();
        change(&mut form);
        form.parse()
    }

    fn errors(change: impl FnOnce(&mut AutoClickerForm)) -> Vec<(AutoClickerField, FormError)> {
        form(change).unwrap_err().iter().map(|e| (e.field, e.error)).collect()
    }

    fn fixed(form: &mut AutoClickerForm, x: &str, y: &str) {
        form.position_mode = PositionMode::Fixed;
        form.x = x.into();
        form.y = y.into();
    }

    #[test]
    fn default_form_clicks_left_every_100_ms_at_the_cursor_until_stopped() {
        assert_eq!(form(|_| {}), Ok(AutoClickerSettings::every(Time::from_millis(100))));
    }

    #[test]
    fn interval_adds_up_hours_minutes_seconds_and_milliseconds() {
        let settings = form(|f| {
            (f.hours, f.minutes, f.seconds, f.milliseconds) = ("1".into(), "2".into(), "3".into(), "4".into());
        });
        assert_eq!(settings.unwrap().interval, Time::from_millis(3_723_004));
    }

    fn parts(form: &AutoClickerForm) -> [&str; 4] {
        [&form.hours, &form.minutes, &form.seconds, &form.milliseconds]
    }

    #[test]
    fn interval_is_tidied_into_parts_that_are_as_large_as_possible() {
        for (typed, tidy) in [
            (["0", "0", "0", "5000"], ["0", "0", "5", "0"]),
            (["0", "90", "0", "0"], ["1", "30", "0", "0"]),
            (["", "", "007", " 1500 "], ["0", "0", "8", "500"]),
            (["0", "0", "0", "100"], ["0", "0", "0", "100"]),
            (["23", "59", "59", "1000"], ["24", "0", "0", "0"]),
        ] {
            let [hours, minutes, seconds, milliseconds] = typed.map(String::from);
            let mut form = AutoClickerForm { hours, minutes, seconds, milliseconds, ..AutoClickerForm::default() };
            form.tidy_interval();
            assert_eq!(parts(&form), tidy, "{typed:?}");
        }
    }

    #[test]
    fn interval_that_is_wrong_stays_as_typed() {
        for typed in [["0", "0", "1.5", "5000"], ["25", "0", "0", "5000"], ["0", "", "", "0"]] {
            let [hours, minutes, seconds, milliseconds] = typed.map(String::from);
            let mut form = AutoClickerForm { hours, minutes, seconds, milliseconds, ..AutoClickerForm::default() };
            form.tidy_interval();
            assert_eq!(parts(&form), typed);
        }
    }

    #[test]
    fn empty_or_blank_interval_parts_count_as_zero() {
        let settings = form(|f| {
            (f.hours, f.minutes, f.seconds, f.milliseconds) = ("".into(), "  ".into(), " 2 ".into(), "".into());
        });
        assert_eq!(settings.unwrap().interval, Time::from_secs(2));
    }

    #[test]
    fn interval_part_that_is_not_a_whole_number_is_rejected() {
        for text in ["abc", "-5", "+5", "1.5", "99999999999"] {
            assert_eq!(errors(|f| f.seconds = text.into()), [(Seconds, NotAWholeNumber)], "{text}");
        }
    }

    #[test]
    fn interval_of_zero_is_reported_on_the_milliseconds_field() {
        assert_eq!(errors(|f| f.milliseconds = "0".into()), [(Milliseconds, IntervalTooShort)]);
    }

    #[test]
    fn interval_of_one_millisecond_is_allowed() {
        assert_eq!(form(|f| f.milliseconds = "1".into()).unwrap().interval, Time::from_millis(1));
    }

    #[test]
    fn interval_longer_than_a_day_is_reported_on_the_hours_field() {
        let errors = errors(|f| (f.hours, f.milliseconds) = ("24".into(), "1".into()));
        assert_eq!(errors, [(Hours, IntervalTooLong)]);
    }

    #[test]
    fn interval_of_exactly_one_day_is_allowed() {
        let settings = form(|f| (f.hours, f.milliseconds) = ("24".into(), "0".into()));
        assert_eq!(settings.unwrap().interval, Time::from_secs(86_400));
    }

    #[test]
    fn interval_jitter_is_read_in_milliseconds() {
        assert_eq!(form(|f| f.interval_jitter = "20".into()).unwrap().interval_jitter, Time::from_millis(20));
    }

    #[test]
    fn interval_jitter_of_half_the_interval_or_more_is_rejected() {
        assert_eq!(errors(|f| f.interval_jitter = "50".into()), [(IntervalJitter, JitterTooLarge)]);
    }

    #[test]
    fn repeat_count_is_used_when_repeating_a_fixed_number_of_times() {
        let settings = form(|f| (f.repeat_mode, f.repeat_count) = (RepeatMode::Count, "25".into()));
        assert_eq!(settings.unwrap().repeat_count, Some(25));
    }

    #[test]
    fn invalid_repeat_count_is_rejected_when_repeating_a_fixed_number_of_times() {
        for (text, error) in [("0", RepeatCountTooSmall), ("", NotAWholeNumber), ("x", NotAWholeNumber)] {
            let errors = errors(|f| (f.repeat_mode, f.repeat_count) = (RepeatMode::Count, text.into()));
            assert_eq!(errors, [(RepeatCount, error)], "{text}");
        }
    }

    #[test]
    fn repeat_count_text_is_ignored_when_clicking_until_stopped() {
        assert_eq!(form(|f| f.repeat_count = "x".into()).unwrap().repeat_count, None);
    }

    #[test]
    fn fixed_position_accepts_negative_coordinates_for_monitors_left_of_or_above_the_primary() {
        let settings = form(|f| fixed(f, "-1920", "-40"));
        assert_eq!(settings.unwrap().fixed_position, Some(ScreenPoint::new(-1920, -40)));
    }

    #[test]
    fn fixed_position_needs_both_coordinates() {
        assert_eq!(errors(|f| fixed(f, "", "1.5")), [(X, NotAWholeNumber), (Y, NotAWholeNumber)]);
    }

    #[test]
    fn position_jitter_is_used_with_a_fixed_position() {
        let settings = form(|f| {
            fixed(f, "10", "20");
            f.position_jitter = "3".into();
        });
        assert_eq!(settings.unwrap().position_jitter, 3);
    }

    #[test]
    fn coordinates_and_position_jitter_are_ignored_when_clicking_at_the_cursor() {
        let settings = form(|f| (f.x, f.y, f.position_jitter) = ("x".into(), "".into(), "5".into())).unwrap();
        assert_eq!((settings.fixed_position, settings.position_jitter), (None, 0));
    }

    #[test]
    fn button_and_click_type_are_passed_through() {
        let settings = form(|f| (f.button, f.click_type) = (MouseButton::Middle, ClickType::Double)).unwrap();
        assert_eq!((settings.button, settings.click_type), (MouseButton::Middle, ClickType::Double));
    }

    #[test]
    fn every_invalid_field_is_reported_in_form_order() {
        let errors = errors(|f| {
            fixed(f, "c", "1");
            (f.minutes, f.interval_jitter, f.position_jitter) = ("a".into(), "b".into(), "-1".into());
            (f.repeat_mode, f.repeat_count) = (RepeatMode::Count, "0".into());
        });
        let fields: Vec<_> = errors.iter().map(|&(field, _)| field).collect();
        assert_eq!(fields, [Minutes, IntervalJitter, RepeatCount, X, PositionJitter]);
    }

    #[test]
    fn valid_form_always_produces_settings_that_pass_validation() {
        let settings = form(|f| {
            fixed(f, "0", "0");
            (f.milliseconds, f.interval_jitter, f.position_jitter) = ("3".into(), "1".into(), "100".into());
            (f.repeat_mode, f.repeat_count) = (RepeatMode::Count, "1".into());
        });
        assert_eq!(settings.unwrap().validate(), Ok(()));
    }
}
