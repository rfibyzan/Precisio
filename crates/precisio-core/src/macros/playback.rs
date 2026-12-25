use crate::text::{CountError, parse_count};
use crate::time::Time;

/// How often to play a whole macro in one session.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Repeat {
    Times(u32),
    UntilStopped,
    /// Until this much time has passed; stops mid-macro if it runs out there.
    For(Time),
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct PlaybackOptions {
    /// 0.25 to 100; 2 plays twice as fast. Scales every duration in the macro.
    pub speed: f64,
    pub repeat: Repeat,
}

/// The "Repeat" choice as the user set it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RepeatChoice {
    Count,
    UntilStopped,
    ForDuration,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PlaybackField {
    RepeatCount,
    DurationMinutes,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PlaybackError {
    NotAWholeNumber(PlaybackField),
    OutOfRange(PlaybackField),
}

/// The Macro tab's speed and repetition, as the user set them.
#[derive(Clone, Debug, PartialEq)]
pub struct PlaybackForm {
    pub speed: f64,
    pub repeat: RepeatChoice,
    pub repeat_count: String,
    pub duration_minutes: String,
}

impl Default for PlaybackForm {
    fn default() -> PlaybackForm {
        PlaybackForm {
            speed: 1.0,
            repeat: RepeatChoice::Count,
            repeat_count: "1".to_string(),
            duration_minutes: "5".to_string(),
        }
    }
}

impl PlaybackForm {
    pub const SPEED_PRESETS: [f64; 6] = [0.25, 0.5, 1.0, 2.0, 10.0, 100.0];
    pub const MAX_REPEAT_COUNT: u32 = 1_000_000;
    /// Seven days.
    pub const MAX_DURATION_MINUTES: u32 = 10_080;

    /// Only the field of the chosen repetition is read.
    pub fn parse(&self) -> Result<PlaybackOptions, PlaybackError> {
        let repeat = match self.repeat {
            RepeatChoice::Count => {
                Repeat::Times(read(&self.repeat_count, Self::MAX_REPEAT_COUNT, PlaybackField::RepeatCount)?)
            }
            RepeatChoice::ForDuration => {
                let minutes = read(&self.duration_minutes, Self::MAX_DURATION_MINUTES, PlaybackField::DurationMinutes)?;
                Repeat::For(Time::from_secs(minutes as i64 * 60))
            }
            RepeatChoice::UntilStopped => Repeat::UntilStopped,
        };
        Ok(PlaybackOptions { speed: self.speed, repeat })
    }
}

fn read(text: &str, max: u32, field: PlaybackField) -> Result<u32, PlaybackError> {
    parse_count(text, 1..=max).map_err(|error| match error {
        CountError::NotAWholeNumber => PlaybackError::NotAWholeNumber(field),
        CountError::OutOfRange => PlaybackError::OutOfRange(field),
    })
}

#[cfg(test)]
mod tests {
    use super::PlaybackError::*;
    use super::PlaybackField::*;
    use super::*;

    fn count(text: &str) -> Result<Repeat, PlaybackError> {
        let form = PlaybackForm { repeat_count: text.into(), ..Default::default() };
        form.parse().map(|options| options.repeat)
    }

    fn minutes(text: &str) -> Result<Repeat, PlaybackError> {
        let form = PlaybackForm {
            repeat: RepeatChoice::ForDuration,
            duration_minutes: text.into(),
            repeat_count: "abc".into(),
            ..Default::default()
        };
        form.parse().map(|options| options.repeat)
    }

    #[test]
    fn defaults_play_once_at_1x() {
        let options = PlaybackForm::default().parse();
        assert_eq!(options, Ok(PlaybackOptions { speed: 1.0, repeat: Repeat::Times(1) }));
    }

    #[test]
    fn count_repeats_that_many_times() {
        assert_eq!(count(" 7 "), Ok(Repeat::Times(7)));
        assert_eq!(count("1000000"), Ok(Repeat::Times(PlaybackForm::MAX_REPEAT_COUNT)));
    }

    #[test]
    fn until_stopped_ignores_the_count_field() {
        let form = PlaybackForm {
            repeat: RepeatChoice::UntilStopped,
            repeat_count: "abc".into(),
            speed: 0.25,
            ..Default::default()
        };
        assert_eq!(form.parse(), Ok(PlaybackOptions { speed: 0.25, repeat: Repeat::UntilStopped }));
    }

    #[test]
    fn duration_plays_for_minutes() {
        assert_eq!(minutes("90"), Ok(Repeat::For(Time::from_secs(90 * 60))));
        assert_eq!(minutes("10080"), Ok(Repeat::For(Time::from_secs(7 * 24 * 3600))));
    }

    #[test]
    fn count_must_be_a_whole_number_from_1_to_1_000_000() {
        for text in ["", "1.5", "-3"] {
            assert_eq!(count(text), Err(NotAWholeNumber(RepeatCount)), "{text}");
        }

        for text in ["0", "1000001", "99999999999"] {
            assert_eq!(count(text), Err(OutOfRange(RepeatCount)), "{text}");
        }
    }

    #[test]
    fn duration_must_be_1_to_10_080_minutes() {
        for text in ["0", "10081"] {
            assert_eq!(minutes(text), Err(OutOfRange(DurationMinutes)), "{text}");
        }
    }
}
