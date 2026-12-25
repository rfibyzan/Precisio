use crate::input::{ClickType, MouseButton, ScreenPoint};
use crate::time::Time;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct AutoClickerSettings {
    pub interval: Time,
    pub button: MouseButton,
    pub click_type: ClickType,
    /// How many times to click, or `None` to click until stopped.
    pub repeat_count: Option<u32>,
    /// Where to click, or `None` to click wherever the cursor is.
    pub fixed_position: Option<ScreenPoint>,
    /// Each click lands up to this much earlier or later than its scheduled time.
    pub interval_jitter: Time,
    /// Each click lands up to this many pixels away from `fixed_position` on each axis.
    pub position_jitter: i32,
}

/// The setting that is out of range.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum InvalidSetting {
    Interval,
    RepeatCount,
    IntervalJitter,
    PositionJitter,
}

impl AutoClickerSettings {
    pub const MINIMUM_INTERVAL: Time = Time::from_millis(1);
    pub const RECOMMENDED_MINIMUM_INTERVAL: Time = Time::from_millis(10);

    /// Single left clicks wherever the cursor is, until stopped.
    pub fn every(interval: Time) -> AutoClickerSettings {
        AutoClickerSettings {
            interval,
            button: MouseButton::Left,
            click_type: ClickType::Single,
            repeat_count: None,
            fixed_position: None,
            interval_jitter: Time::ZERO,
            position_jitter: 0,
        }
    }

    pub fn is_below_recommended_interval(&self) -> bool {
        self.interval < Self::RECOMMENDED_MINIMUM_INTERVAL
    }

    pub fn validate(&self) -> Result<(), InvalidSetting> {
        if self.interval < Self::MINIMUM_INTERVAL {
            return Err(InvalidSetting::Interval);
        }

        if self.repeat_count == Some(0) {
            return Err(InvalidSetting::RepeatCount);
        }

        // Two neighbouring clicks can each move by the jitter toward each other.
        if self.interval_jitter < Time::ZERO || self.interval_jitter * 2 >= self.interval {
            return Err(InvalidSetting::IntervalJitter);
        }

        // Jitter without a fixed position would move the user's cursor.
        if self.position_jitter < 0 || (self.position_jitter > 0 && self.fixed_position.is_none()) {
            return Err(InvalidSetting::PositionJitter);
        }

        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn valid() -> AutoClickerSettings {
        AutoClickerSettings::every(Time::from_millis(10))
    }

    #[test]
    fn default_settings_with_an_interval_are_valid() {
        assert_eq!(valid().validate(), Ok(()));
    }

    #[test]
    fn interval_below_one_millisecond_is_rejected() {
        let settings = AutoClickerSettings::every(Time::from_micros(500));
        assert_eq!(settings.validate(), Err(InvalidSetting::Interval));
    }

    #[test]
    fn repeat_count_of_zero_is_rejected() {
        let settings = AutoClickerSettings { repeat_count: Some(0), ..valid() };
        assert_eq!(settings.validate(), Err(InvalidSetting::RepeatCount));
    }

    #[test]
    fn interval_jitter_that_is_negative_or_could_reorder_clicks_is_rejected() {
        for jitter in [-1, 5] {
            let settings = AutoClickerSettings { interval_jitter: Time::from_millis(jitter), ..valid() };
            assert_eq!(settings.validate(), Err(InvalidSetting::IntervalJitter), "{jitter} ms");
        }
    }

    #[test]
    fn negative_position_jitter_is_rejected() {
        let settings =
            AutoClickerSettings { fixed_position: Some(ScreenPoint::new(1, 1)), position_jitter: -1, ..valid() };
        assert_eq!(settings.validate(), Err(InvalidSetting::PositionJitter));
    }

    #[test]
    fn position_jitter_without_a_fixed_position_is_rejected() {
        let settings = AutoClickerSettings { position_jitter: 3, ..valid() };
        assert_eq!(settings.validate(), Err(InvalidSetting::PositionJitter));
    }

    #[test]
    fn intervals_under_ten_milliseconds_are_flagged_for_a_warning() {
        assert!(AutoClickerSettings::every(Time::from_micros(9_900)).is_below_recommended_interval());
        assert!(!valid().is_below_recommended_interval());
    }
}
