use crate::time::Time;

/// A number on its way to another. It only tells what it is at a given time, so the window decides when to paint,
/// and one that has arrived costs nothing.
#[derive(Clone, Copy, Debug)]
pub struct Tween {
    from: f64,
    to: f64,
    start: Time,
    duration: Time,
}

impl Tween {
    /// A number that stays where it is.
    pub fn at(value: f64) -> Tween {
        Tween { from: value, to: value, start: Time::ZERO, duration: Time::ZERO }
    }

    pub fn target(&self) -> f64 {
        self.to
    }

    /// Heads for the target from wherever it is now, so turning back midway never jumps.
    pub fn head_for(&mut self, target: f64, now: Time, duration: Time) {
        *self = Tween { from: self.value(now), to: target, start: now, duration };
    }

    pub fn is_moving(&self, now: Time) -> bool {
        now - self.start < self.duration
    }

    pub fn value(&self, now: Time) -> f64 {
        if !self.is_moving(now) {
            return self.to;
        }

        let part = (now - self.start).as_nanos() as f64 / self.duration.as_nanos() as f64;
        self.from + (self.to - self.from) * smooth_out(part)
    }
}

/// The curve `cubic-bezier(0.22, 1, 0.36, 1)`: fast at first, then settling. `time` is the part of the duration
/// that has passed.
fn smooth_out(time: f64) -> f64 {
    if time <= 0.0 || time >= 1.0 {
        return time.clamp(0.0, 1.0);
    }

    // The curve gives time and value for a parameter. Time only grows with it, so halving finds the parameter.
    let bezier = |first: f64, second: f64, s: f64| {
        let rest = 1.0 - s;
        3.0 * rest * rest * s * first + 3.0 * rest * s * s * second + s * s * s
    };
    let (mut low, mut high) = (0.0, 1.0);
    for _ in 0..20 {
        let middle = (low + high) / 2.0;
        *(if bezier(0.22, 0.36, middle) < time { &mut low } else { &mut high }) = middle;
    }

    bezier(1.0, 1.0, (low + high) / 2.0)
}

#[cfg(test)]
mod tests {
    use super::*;

    const fn ms(ms: i64) -> Time {
        Time::from_millis(ms)
    }

    #[test]
    fn a_number_at_rest_never_moves() {
        let tween = Tween::at(3.0);
        assert!(!tween.is_moving(Time::ZERO));
        assert_eq!((tween.value(Time::ZERO), tween.value(ms(1000))), (3.0, 3.0));
    }

    #[test]
    fn it_starts_where_it_was_and_ends_exactly_on_the_target() {
        let mut tween = Tween::at(1.0);
        tween.head_for(4.0, ms(1), ms(250));
        assert_eq!((tween.value(ms(1)), tween.value(ms(251)), tween.value(ms(9000))), (1.0, 4.0, 4.0));
        assert_eq!((tween.is_moving(ms(250)), tween.is_moving(ms(251))), (true, false));
    }

    #[test]
    fn turning_back_midway_continues_from_the_value_shown() {
        let mut tween = Tween::at(0.0);
        tween.head_for(1.0, ms(0), ms(150));
        let shown = tween.value(ms(40));
        assert!((0.1..0.9).contains(&shown));

        tween.head_for(0.0, ms(40), ms(150));
        assert_eq!(tween.value(ms(40)), shown);
        assert!(tween.value(ms(80)) < shown);
        assert_eq!(tween.value(ms(190)), 0.0);
    }

    #[test]
    fn a_duration_of_zero_is_there_at_once() {
        let mut tween = Tween::at(0.0);
        tween.head_for(1.0, ms(5), Time::ZERO);
        assert_eq!((tween.is_moving(ms(5)), tween.value(ms(5))), (false, 1.0));
    }

    /// Expected values: the same curve sampled at two million points, outside this code.
    #[test]
    fn it_follows_the_curve() {
        for (time, expected) in [
            (-1.0, 0.0),
            (0.0, 0.0),
            (0.1, 0.401097),
            (0.25, 0.764865),
            (0.5, 0.961383),
            (0.75, 0.996894),
            (1.0, 1.0),
            (2.0, 1.0),
        ] {
            assert!((smooth_out(time) - expected).abs() < 0.00001, "{time}");
        }
    }
}
