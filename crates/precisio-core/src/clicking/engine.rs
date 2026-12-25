use std::sync::atomic::{AtomicU32, Ordering};

use super::AutoClickerSettings;
use crate::input::{InputRejected, InputSimulator, ScreenPoint, batch};
use crate::time::{Clock, Time, Wait};

pub trait RandomSource {
    /// A value in [0, 1).
    fn next(&mut self) -> f64;
}

/// Clicks according to `settings` until the repeat count is reached or the clock says stop.
///
/// `clicks` goes up by one for each click Windows accepted, so another thread can show the progress; a double click
/// counts once.
///
/// Click `i` is scheduled at `anchor + i * interval`, never relative to the previous click, so time spent waking up
/// and sending input does not accumulate. If the schedule falls more than one interval behind (the machine stalled),
/// the anchor moves to now instead of firing the missed clicks in a burst.
///
/// # Panics
///
/// If the settings do not pass [`AutoClickerSettings::validate`].
pub fn run(
    settings: &AutoClickerSettings,
    input: &impl InputSimulator,
    clock: &impl Clock,
    random: &mut impl RandomSource,
    clicks: &AtomicU32,
) -> Result<(), InputRejected> {
    settings.validate().expect("the form only makes valid settings");

    let mut anchor = clock.now();
    let mut index = 0;
    let mut done = 0;

    while settings.repeat_count.is_none_or(|limit| done < limit) {
        let target = anchor + settings.interval * index + interval_offset(settings, random);
        if clock.wait_until(target) == Wait::Stopped {
            break;
        }

        input.send(&batch::click(settings.button, settings.click_type, next_position(settings, random)))?;
        clicks.fetch_add(1, Ordering::Relaxed);
        // Only a run with a count needs this one; without, it may wrap.
        done = done.wrapping_add(1);
        index += 1;

        let now = clock.now();
        if now - (anchor + settings.interval * index) > settings.interval {
            anchor = now;
            index = 0;
        }
    }

    Ok(())
}

fn interval_offset(settings: &AutoClickerSettings, random: &mut impl RandomSource) -> Time {
    if settings.interval_jitter == Time::ZERO {
        return Time::ZERO;
    }

    let nanos = spread(random) * settings.interval_jitter.as_nanos() as f64;
    Time::from_nanos(nanos.round_ties_even() as i64)
}

fn next_position(settings: &AutoClickerSettings, random: &mut impl RandomSource) -> Option<ScreenPoint> {
    let position = settings.fixed_position?;
    if settings.position_jitter == 0 {
        return Some(position);
    }

    let mut offset = || (spread(random) * settings.position_jitter as f64).round_ties_even() as i32;
    let (dx, dy) = (offset(), offset());
    Some(ScreenPoint::new(position.x.saturating_add(dx), position.y.saturating_add(dy)))
}

/// A random value in [-1, 1).
fn spread(random: &mut impl RandomSource) -> f64 {
    random.next() * 2.0 - 1.0
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::fakes::{FakeClock, RecordingInput, SequenceRandom, ms};
    use crate::input::{ClickType, MouseButton};

    const START: Time = Time::from_millis(100);

    fn every(interval: i64, count: u32) -> AutoClickerSettings {
        AutoClickerSettings { repeat_count: Some(count), ..AutoClickerSettings::every(ms(interval)) }
    }

    fn run_with(settings: &AutoClickerSettings, clock: &FakeClock, input: &RecordingInput, random: &[f64]) -> u32 {
        let clicks = AtomicU32::new(0);
        run(settings, input, clock, &mut SequenceRandom::new(random), &clicks).unwrap();
        clicks.into_inner()
    }

    #[test]
    fn first_click_is_immediate_and_the_rest_follow_the_interval() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        run_with(&every(10, 5), &clock, &input, &[]);
        assert_eq!(input.times(), [100, 110, 120, 130, 140].map(ms));
    }

    #[test]
    fn time_spent_clicking_does_not_accumulate_into_drift() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock).after_send(|_| clock.advance(ms(3)));
        run_with(&every(10, 4), &clock, &input, &[]);
        assert_eq!(input.times(), [100, 110, 120, 130].map(ms));
    }

    #[test]
    fn stops_after_the_repeat_count_and_reports_it() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        assert_eq!(run_with(&every(1, 3), &clock, &input, &[]), 3);
        assert_eq!(input.times().len(), 3);
    }

    #[test]
    fn without_a_repeat_count_runs_until_stopped() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock).after_send(|count| {
            if count == 50 {
                clock.stop();
            }
        });
        assert_eq!(run_with(&AutoClickerSettings::every(ms(1)), &clock, &input, &[]), 50);
    }

    #[test]
    fn after_a_stall_resumes_from_now_instead_of_bursting_missed_clicks() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock).after_send(|count| {
            if count == 3 {
                clock.advance(ms(1000));
            }
        });
        run_with(&every(10, 5), &clock, &input, &[]);
        assert_eq!(input.times(), [100, 110, 120, 1120, 1130].map(ms));
    }

    #[test]
    fn a_double_click_is_one_batch_and_counts_once() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        let settings =
            AutoClickerSettings { button: MouseButton::Right, click_type: ClickType::Double, ..every(10, 1) };
        assert_eq!(run_with(&settings, &clock, &input, &[]), 1);
        assert_eq!(input.log(), [(START, batch::click(MouseButton::Right, ClickType::Double, None))]);
    }

    #[test]
    fn clicks_at_the_fixed_position_when_one_is_set() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        let at = Some(ScreenPoint::new(500, 300));
        run_with(&AutoClickerSettings { fixed_position: at, ..every(10, 2) }, &clock, &input, &[]);
        let click = batch::click(MouseButton::Left, ClickType::Single, at);
        assert_eq!(input.batches(), [click.clone(), click]);
    }

    #[test]
    fn interval_jitter_offsets_each_click_without_accumulating() {
        // offset = (r * 2 - 1) * jitter: 0.5 -> 0 ms, 0.75 -> +2 ms, 0.25 -> -2 ms
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        let settings = AutoClickerSettings { interval_jitter: ms(4), ..every(100, 3) };
        run_with(&settings, &clock, &input, &[0.5, 0.75, 0.25]);
        assert_eq!(input.times(), [100, 202, 298].map(ms));
    }

    #[test]
    fn position_jitter_stays_within_the_radius() {
        // x draws 0.0 -> -5 px, y draws 0.999 -> +5 px
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock);
        let settings = AutoClickerSettings {
            fixed_position: Some(ScreenPoint::new(500, 300)),
            position_jitter: 5,
            ..every(10, 1)
        };
        run_with(&settings, &clock, &input, &[0.0, 0.999]);
        let at = Some(ScreenPoint::new(495, 305));
        assert_eq!(input.batches(), [batch::click(MouseButton::Left, ClickType::Single, at)]);
    }

    #[test]
    fn a_click_that_windows_rejects_stops_the_run_and_is_not_counted() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock).reject(2);
        let clicks = AtomicU32::new(0);
        let result = run(&every(10, 5), &input, &clock, &mut SequenceRandom::new(&[]), &clicks);
        assert_eq!((result, clicks.into_inner()), (Err(InputRejected), 1));
    }

    #[test]
    #[should_panic(expected = "Interval")]
    fn invalid_settings_are_rejected_before_any_click() {
        let clock = FakeClock::new(START);
        let input = RecordingInput::new(&clock).after_send(|_| unreachable!("clicked"));
        run_with(&AutoClickerSettings::every(Time::ZERO), &clock, &input, &[]);
    }
}
