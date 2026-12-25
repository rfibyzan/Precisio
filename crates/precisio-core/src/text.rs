//! Numbers and durations as people read them, in English whatever Windows is set to.

use std::ops::RangeInclusive;

/// "1,284"
pub fn group(value: i64) -> String {
    let digits = value.unsigned_abs().to_string();
    let mut text = String::with_capacity(digits.len() + digits.len() / 3 + 1);
    if value < 0 {
        text.push('-');
    }

    for (i, digit) in digits.chars().enumerate() {
        if i > 0 && (digits.len() - i).is_multiple_of(3) {
            text.push(',');
        }

        text.push(digit);
    }

    text
}

/// "1 click", "1,284 clicks"
pub fn count(value: i64, one: &str, several: &str) -> String {
    format!("{} {}", group(value), if value == 1 { one } else { several })
}

/// "200 ms", "1.5 s", "2 min 5 s", "1 h 30 min". Each unit rounds half up at its own precision (0.1 ms, 0.1 s, 1 s,
/// 1 min); a value that rounds up to the next unit uses it.
pub fn duration(micros: i64) -> String {
    debug_assert!(micros >= 0);
    // Only division, remainder and +1: nothing here can overflow, even at i64::MAX.
    let round = |unit: i64| micros / unit + i64::from(micros % unit >= (unit + 1) / 2);
    let tenths = |tenths: i64, unit: &str| match tenths % 10 {
        0 => format!("{} {unit}", group(tenths / 10)),
        rest => format!("{}.{rest} {unit}", group(tenths / 10)),
    };
    let pair = |major: i64, major_unit: &str, minor: i64, minor_unit: &str| match minor {
        0 => format!("{} {major_unit}", group(major)),
        _ => format!("{} {major_unit} {minor} {minor_unit}", group(major)),
    };

    let tenths_of_ms = round(100);
    if tenths_of_ms < 10_000 {
        return tenths(tenths_of_ms, "ms");
    }

    let tenths_of_seconds = round(100_000);
    if tenths_of_seconds < 600 {
        return tenths(tenths_of_seconds, "s");
    }

    let seconds = round(1_000_000);
    if seconds < 3600 {
        return pair(seconds / 60, "min", seconds % 60, "s");
    }

    let minutes = round(60_000_000);
    pair(minutes / 60, "h", minutes % 60, "min")
}

/// "00:48", or "1:00:00" from one hour, rounded up to whole seconds.
pub fn clock(micros: i64) -> String {
    let seconds = micros / 1_000_000 + i64::from(micros % 1_000_000 > 0);
    let (hours, minutes, rest) = (seconds / 3600, seconds / 60 % 60, seconds % 60);
    if hours > 0 { format!("{hours}:{minutes:02}:{rest:02}") } else { format!("{minutes:02}:{rest:02}") }
}

/// Why a typed count was not accepted.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum CountError {
    NotAWholeNumber,
    OutOfRange,
}

/// Reads a whole number made of digits only.
pub(crate) fn parse_count(text: &str, range: RangeInclusive<u32>) -> Result<u32, CountError> {
    let text = text.trim();
    if text.is_empty() || !text.bytes().all(|byte| byte.is_ascii_digit()) {
        return Err(CountError::NotAWholeNumber);
    }

    // Only digits, so what does not parse is too large.
    text.parse().ok().filter(|value| range.contains(value)).ok_or(CountError::OutOfRange)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn thousands_are_grouped() {
        for (value, text) in [(0, "0"), (999, "999"), (1284, "1,284"), (1_000_000, "1,000,000"), (-1920, "-1,920")] {
            assert_eq!(group(value), text);
        }
    }

    #[test]
    fn one_is_singular() {
        assert_eq!(count(1, "click", "clicks"), "1 click");
        assert_eq!(count(0, "click", "clicks"), "0 clicks");
        assert_eq!(count(1284, "click", "clicks"), "1,284 clicks");
    }

    #[test]
    fn duration_text() {
        for (micros, text) in [
            (0, "0 ms"),
            (500, "0.5 ms"),
            (1_000, "1 ms"),
            (200_000, "200 ms"),
            (999_400, "999.4 ms"),
            (999_960, "1 s"),
            (1_000_000, "1 s"),
            (1_250_000, "1.3 s"),
            (1_500_000, "1.5 s"),
            (59_960_000, "1 min"),
            (125_400_000, "2 min 5 s"),
            (3_599_600_000, "1 h"),
            (5_400_000_000, "1 h 30 min"),
            (86_400_000_000, "24 h"),
            (3_600_000_000_000_000, "1,000,000 h"),
            (i64::MAX, "2,562,047,788 h 1 min"),
        ] {
            assert_eq!(duration(micros), text, "{micros}");
        }
    }

    #[test]
    fn clock_text() {
        for (micros, text) in [
            (0, "00:00"),
            (1, "00:01"),
            (48_000_000, "00:48"),
            (59_999_999, "01:00"),
            (3_600_000_000, "1:00:00"),
            (90_061_000_000, "25:01:01"),
        ] {
            assert_eq!(clock(micros), text, "{micros}");
        }

        clock(i64::MAX); // The overflow marker of a total duration.
    }

    #[test]
    fn counts_are_digits_within_a_range() {
        assert_eq!(parse_count(" 007 ", 1..=10), Ok(7));
        for text in ["", "-1", "+1", "1.5", "1,000", "x"] {
            assert_eq!(parse_count(text, 1..=10), Err(CountError::NotAWholeNumber), "{text}");
        }

        for text in ["0", "11", "99999999999999999999"] {
            assert_eq!(parse_count(text, 1..=10), Err(CountError::OutOfRange), "{text}");
        }
    }
}
