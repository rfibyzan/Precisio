//! Time as signed nanoseconds. Signed, because jitter can schedule a click before the time it is counted from.

use std::ops::{Add, AddAssign, Mul, Neg, Sub};

/// A moment on a [`Clock`], or the distance between two.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, PartialOrd, Ord, Hash)]
pub struct Time(i64);

impl Time {
    pub const ZERO: Time = Time(0);

    pub const fn from_nanos(nanos: i64) -> Time {
        Time(nanos)
    }

    pub const fn from_micros(micros: i64) -> Time {
        Time(micros * 1_000)
    }

    pub const fn from_millis(millis: i64) -> Time {
        Time(millis * 1_000_000)
    }

    pub const fn from_secs(secs: i64) -> Time {
        Time(secs * 1_000_000_000)
    }

    pub const fn as_nanos(self) -> i64 {
        self.0
    }

    pub const fn as_micros(self) -> i64 {
        self.0 / 1_000
    }

    pub const fn as_millis(self) -> i64 {
        self.0 / 1_000_000
    }

    pub const fn as_secs(self) -> i64 {
        self.0 / 1_000_000_000
    }
}

impl Add for Time {
    type Output = Time;
    fn add(self, other: Time) -> Time {
        Time(self.0 + other.0)
    }
}

impl AddAssign for Time {
    fn add_assign(&mut self, other: Time) {
        self.0 += other.0;
    }
}

impl Sub for Time {
    type Output = Time;
    fn sub(self, other: Time) -> Time {
        Time(self.0 - other.0)
    }
}

impl Neg for Time {
    type Output = Time;
    fn neg(self) -> Time {
        Time(-self.0)
    }
}

impl Mul<i64> for Time {
    type Output = Time;
    fn mul(self, count: i64) -> Time {
        Time(self.0 * count)
    }
}

/// How a wait ended.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[must_use]
pub enum Wait {
    Reached,
    /// The run was told to stop, before or during the wait.
    Stopped,
}

/// Monotonic time, and waiting on it. A clock belongs to one run and also carries that run's stop signal, so a wait
/// ends at once when the user stops.
pub trait Clock {
    /// Time since an arbitrary fixed origin.
    fn now(&self) -> Time;

    /// Blocks until [`Clock::now`] has reached `target`; returns at once if it already has. A stop always wins.
    fn wait_until(&self, target: Time) -> Wait;
}
