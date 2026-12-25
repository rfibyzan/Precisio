use crate::input::ClickType;
use crate::text;
use crate::time::Time;

/// The slider under the interval: round values from 1 ms to 1 minute, a tenfold step taking a fifth of its length.
/// An interval outside it leaves the handle at the nearer end.
#[derive(Clone, Copy, Debug)]
pub struct IntervalScale;

/// Where each fifth starts, and the end of the last one, in milliseconds.
const MARKS: [i64; 6] = [1, 10, 100, 1_000, 10_000, 60_000];

/// The distance between two stops within each fifth: half of the value it starts with, in whole milliseconds.
const STEPS: [i64; 5] = [1, 5, 50, 500, 5_000];

impl IntervalScale {
    pub const LABELS: [&str; 6] = ["1 ms", "10 ms", "100 ms", "1 s", "10 s", "1 min"];

    /// The number of the last stop; the first is 0.
    pub const LAST_STOP: usize = {
        let (mut stops, mut fifth) = (0, 0);
        while fifth < STEPS.len() {
            stops += Self::stops_in(fifth);
            fifth += 1;
        }

        stops
    };

    const fn stops_in(fifth: usize) -> usize {
        ((MARKS[fifth + 1] - MARKS[fifth]) / STEPS[fifth]) as usize
    }

    pub fn at_stop(stop: usize) -> Time {
        let mut left = stop.min(Self::LAST_STOP);
        for (fifth, step) in STEPS.into_iter().enumerate() {
            let stops = Self::stops_in(fifth);
            if left < stops {
                return Time::from_millis(MARKS[fifth] + left as i64 * step);
            }

            left -= stops;
        }

        Time::from_millis(MARKS[STEPS.len()])
    }

    /// The stop whose place on the slider is nearest to `interval`.
    pub fn stop_near(interval: Time) -> usize {
        Self::stop_at(Self::place(interval))
    }

    /// The stop nearest to a place on the slider, from 0 to 1.
    pub fn stop_at(place: f64) -> usize {
        let distance = |stop: usize| (Self::place(Self::at_stop(stop)) - place).abs();
        (0..=Self::LAST_STOP).min_by(|&a, &b| distance(a).total_cmp(&distance(b))).unwrap_or(0)
    }

    /// Where on the slider an interval is, from 0 to 1.
    pub fn place(interval: Time) -> f64 {
        let last = STEPS.len();
        let milliseconds = (interval.as_nanos() as f64 / 1e6).clamp(MARKS[0] as f64, MARKS[last] as f64);
        let fifth = (1..last).rfind(|&i| milliseconds >= MARKS[i] as f64).unwrap_or(0);
        let (from, to) = (MARKS[fifth] as f64, MARKS[fifth + 1] as f64);
        (fifth as f64 + (milliseconds / from).ln() / (to / from).ln()) / last as f64
    }
}

/// How often an interval clicks: "10" and "clicks per second". The unit is the shortest one with at least one click
/// in it.
pub fn rate(interval: Time, click_type: ClickType) -> (String, String) {
    const UNITS: [(i64, &str); 4] = [(1, "second"), (60, "minute"), (3_600, "hour"), (86_400, "day")];
    let (seconds, unit) =
        UNITS.into_iter().find(|&(seconds, _)| Time::from_secs(seconds) >= interval).unwrap_or(UNITS[UNITS.len() - 1]);
    let tenths = (seconds as f64 * 1e10 / interval.as_nanos().max(1) as f64).round() as i64;
    let number = match (tenths / 10, tenths % 10) {
        (whole @ 0..10, tenth @ 1..) => format!("{whole}.{tenth}"),
        (whole, tenth) => text::group(whole + i64::from(tenth >= 5)),
    };
    let clicks = match (click_type, number == "1") {
        (ClickType::Single, true) => "click",
        (ClickType::Single, false) => "clicks",
        (ClickType::Double, true) => "double click",
        (ClickType::Double, false) => "double clicks",
    };
    (number, format!("{clicks} per {unit}"))
}

#[cfg(test)]
mod tests {
    use super::*;

    const fn ms(value: i64) -> Time {
        Time::from_millis(value)
    }

    #[test]
    fn a_labelled_value_stands_at_its_fifth_of_the_slider() {
        for (i, mark) in MARKS.into_iter().enumerate() {
            assert!((IntervalScale::place(ms(mark)) - i as f64 / 5.0).abs() < 1e-9, "{mark} ms");
        }
    }

    #[test]
    fn an_interval_outside_the_slider_stands_at_its_end() {
        assert_eq!(IntervalScale::place(Time::from_secs(24 * 60 * 60)), 1.0);
        assert_eq!(IntervalScale::place(Time::ZERO), 0.0);
        assert_eq!(IntervalScale::stop_near(Time::from_secs(24 * 60 * 60)), IntervalScale::LAST_STOP);
    }

    #[test]
    fn stops_go_up_from_1_ms_to_1_minute_in_round_values() {
        let values: Vec<i64> = (0..=IntervalScale::LAST_STOP).map(|i| IntervalScale::at_stop(i).as_millis()).collect();
        assert!(values.is_sorted_by(|a, b| a < b), "{values:?}");
        assert_eq!(values[..12], [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 15, 20]);
        assert_eq!(values[values.len() - 4..], [45_000, 50_000, 55_000, 60_000]);
        for mark in MARKS {
            assert!(values.contains(&mark), "{mark} ms");
        }
    }

    #[test]
    fn a_stop_is_found_again_by_its_value_and_by_its_place() {
        for stop in 0..=IntervalScale::LAST_STOP {
            let interval = IntervalScale::at_stop(stop);
            assert_eq!(IntervalScale::stop_near(interval), stop);
            assert_eq!(IntervalScale::stop_at(IntervalScale::place(interval)), stop);
        }
    }

    #[test]
    fn a_place_beyond_the_slider_gives_its_last_stop() {
        assert_eq!(IntervalScale::stop_at(-0.5), 0);
        assert_eq!(IntervalScale::stop_at(1.5), IntervalScale::LAST_STOP);
    }

    #[test]
    fn rate_text() {
        for (interval, number, unit) in [
            (1, "1,000", "clicks per second"),
            (3, "333", "clicks per second"),
            (100, "10", "clicks per second"),
            (300, "3.3", "clicks per second"),
            (400, "2.5", "clicks per second"),
            (1_000, "1", "click per second"),
            (1_001, "60", "clicks per minute"),
            (90_000, "40", "clicks per hour"),
            (43_000, "1.4", "clicks per minute"),
            (3_600_000, "1", "click per hour"),
            (86_400_000, "1", "click per day"),
            (86_399_999, "1", "click per day"),
        ] {
            assert_eq!(rate(ms(interval), ClickType::Single), (number.into(), unit.into()), "{interval} ms");
        }
    }

    #[test]
    fn a_double_click_counts_once_in_the_rate() {
        assert_eq!(rate(ms(100), ClickType::Double), ("10".into(), "double clicks per second".into()));
        assert_eq!(rate(ms(1_000), ClickType::Double), ("1".into(), "double click per second".into()));
    }
}
