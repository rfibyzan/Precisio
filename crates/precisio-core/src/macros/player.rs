use std::sync::Mutex;

use super::analyzer::Held;
use super::{BlockKind, HoldTarget, KeyAction, PlaybackOptions, Repeat, Step, StepPath};
use crate::input::{Direction, InputAction, InputRejected, InputSimulator, KeyChord, MouseButton, batch};
use crate::time::{Clock, Time, Wait};

/// Lateness up to this is made up; past it the schedule moves.
const CATCH_UP_THRESHOLD: Time = Time::from_millis(50);

/// Which pass of the macro is playing (from 1) and which step in it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct PlaybackPosition {
    pub pass: u32,
    pub path: StepPath,
}

/// Where playback is, for the window to read while another thread plays.
#[derive(Debug, Default)]
pub struct PlaybackStatus(Mutex<Option<PlaybackPosition>>);

impl PlaybackStatus {
    /// The step about to run or running; `None` when nothing plays.
    pub fn get(&self) -> Option<PlaybackPosition> {
        *self.0.lock().unwrap_or_else(|e| e.into_inner())
    }

    fn set(&self, position: Option<PlaybackPosition>) {
        *self.0.lock().unwrap_or_else(|e| e.into_inner()) = position;
    }
}

/// Plays a macro on an absolute schedule, until it is done or the clock says stop. Returns how many whole passes
/// finished.
///
/// The player keeps a virtual time `T` in microseconds that only waits and holds advance, also across repeats. Every
/// action fires at `anchor + T / speed`, never relative to the previous action, so neither rounding nor time spent
/// sending input accumulates. When the machine stalls for more than 50 ms, late actions still all fire, in order,
/// and the anchor moves by the delay, so the spacing after a stall is kept instead of being made up in a burst.
///
/// Every key and button the macro left down is released at the end of each pass and however playback ends.
pub fn play(
    steps: &[Step],
    options: PlaybackOptions,
    input: &impl InputSimulator,
    clock: &impl Clock,
    status: &PlaybackStatus,
) -> Result<u32, InputRejected> {
    if steps.is_empty() {
        return Ok(0);
    }

    let start = clock.now();
    let mut run = Run { options, input, clock, status, start, anchor: start, virtual_us: 0, pass: 0, held: Vec::new() };
    let mut finished = 0;
    let end = loop {
        if options.repeat == Repeat::Times(finished) {
            break Ok(());
        }

        run.pass = finished + 1;
        // A key without its release would change what the next pass does, so every pass starts with none down.
        let pass = run
            .list(steps, StepPath::ROOT)
            .and_then(|()| run.wait_for_virtual_time())
            .and_then(|()| run.release_all().map_err(End::Rejected));
        if let Err(end) = pass {
            break Err(end);
        }

        finished = finished.saturating_add(1);
    };

    status.set(None);
    let released = run.release_all();
    match end {
        // The error that stopped playback is the one worth reporting, even if releasing fails too.
        Err(End::Rejected(error)) => Err(error),
        Ok(()) | Err(End::Stopped) => released.map(|()| finished),
    }
}

/// Why playback ends before the macro does.
enum End {
    /// The user stopped it, or its time is up.
    Stopped,
    Rejected(InputRejected),
}

impl From<InputRejected> for End {
    fn from(error: InputRejected) -> End {
        End::Rejected(error)
    }
}

struct Run<'a, I, C> {
    options: PlaybackOptions,
    input: &'a I,
    clock: &'a C,
    status: &'a PlaybackStatus,
    start: Time,
    anchor: Time,
    virtual_us: i64,
    pass: u32,
    /// Keys and mouse buttons currently down because of this run, in the order they went down.
    held: Vec<Held>,
}

impl<I: InputSimulator, C: Clock> Run<'_, I, C> {
    fn list(&mut self, steps: &[Step], parent: StepPath) -> Result<(), End> {
        steps.iter().enumerate().try_for_each(|(i, step)| self.step(step, parent.child(i)))
    }

    fn step(&mut self, step: &Step, path: StepPath) -> Result<(), End> {
        match step {
            Step::Wait { us } => {
                self.advance(*us);
                // Waits here rather than at the next action, so that the wait is the step shown as playing.
                self.status.set(Some(PlaybackPosition { pass: self.pass, path }));
                self.wait_for_virtual_time()?;
            }
            Step::HoldFor { target, us } => {
                self.reach_virtual_time(path)?;
                self.press(target)?;
                self.advance(*us);
                self.reach_virtual_time(path)?;
                self.release(target)?;
            }
            Step::Block(block) => match &block.kind {
                BlockKind::Repeat(count) => {
                    let mut pass = 0;
                    while *count != Some(pass) {
                        self.list(&block.steps, path)?;
                        // Also makes a repeat of nothing but waits wait, and notice a stop.
                        self.wait_for_virtual_time()?;
                        pass = pass.wrapping_add(1);
                    }
                }
                BlockKind::HoldWhile(target) => {
                    self.reach_virtual_time(path)?;
                    self.press(target)?;
                    self.list(&block.steps, path)?;
                    self.reach_virtual_time(path)?;
                    self.release(target)?;
                }
            },
            Step::Click { button, click_type, at } => self.fire(path, &batch::click(*button, *click_type, *at))?,
            Step::Scroll { direction, ticks, at } => self.fire(path, &batch::scroll(*direction, *ticks, *at))?,
            Step::Move { to, .. } => self.fire(path, &batch::move_to(*to))?,
            Step::Text(text) => self.fire(path, &batch::text(text))?,
            Step::Key { keys, action: KeyAction::Press } => self.fire(path, &batch::press_keys(keys))?,
            Step::Key { keys, action } => {
                self.reach_virtual_time(path)?;
                if *action == KeyAction::Down { self.keys_down(keys)? } else { self.keys_up(keys)? }
            }
            Step::Button { button, direction, at } => {
                self.reach_virtual_time(path)?;
                self.mouse_button(*button, *direction, *at)?;
            }
        }

        Ok(())
    }

    fn fire(&mut self, path: StepPath, batch: &[InputAction]) -> Result<(), End> {
        self.reach_virtual_time(path)?;
        Ok(self.input.send(batch)?)
    }

    fn press(&mut self, target: &HoldTarget) -> Result<(), InputRejected> {
        match target {
            HoldTarget::Keys(keys) => self.keys_down(keys),
            HoldTarget::Mouse { button, at } => self.mouse_button(*button, Direction::Down, *at),
        }
    }

    /// Lets go of a hold target where the cursor is now: the steps inside may have moved it.
    fn release(&mut self, target: &HoldTarget) -> Result<(), InputRejected> {
        match target {
            HoldTarget::Keys(keys) => self.keys_up(keys),
            HoldTarget::Mouse { button, .. } => self.mouse_button(*button, Direction::Up, None),
        }
    }

    // Inputs count as held before the call that presses them: if Windows fails part-way, releasing a key that never
    // went down is harmless, while leaving one down is not. They stop counting only once released.

    fn keys_down(&mut self, keys: &KeyChord) -> Result<(), InputRejected> {
        keys.keys().iter().for_each(|&key| self.hold(Held::Key(key)));
        self.input.send(&batch::keys_down(keys))
    }

    fn keys_up(&mut self, keys: &KeyChord) -> Result<(), InputRejected> {
        self.input.send(&batch::keys_up(keys))?;
        self.held.retain(|held| !matches!(held, Held::Key(key) if keys.keys().contains(key)));
        Ok(())
    }

    fn mouse_button(
        &mut self,
        button: MouseButton,
        direction: Direction,
        at: Option<crate::input::ScreenPoint>,
    ) -> Result<(), InputRejected> {
        if direction == Direction::Down {
            self.hold(Held::Button(button));
        }

        self.input.send(&batch::mouse_button(button, direction, at))?;
        if direction == Direction::Up {
            self.held.retain(|held| *held != Held::Button(button));
        }

        Ok(())
    }

    fn hold(&mut self, input: Held) {
        if !self.held.contains(&input) {
            self.held.push(input);
        }
    }

    /// Releases everything still held, newest first and each on its own, so one that Windows rejects does not keep
    /// the others down. Returns the first error.
    fn release_all(&mut self) -> Result<(), InputRejected> {
        let mut result = Ok(());
        while let Some(held) = self.held.pop() {
            let up = match held {
                Held::Key(key) => InputAction::Key(key, Direction::Up),
                Held::Button(button) => InputAction::Button(button, Direction::Up),
            };
            result = result.and(self.input.send(&[up]));
        }

        result
    }

    fn advance(&mut self, us: i64) {
        self.virtual_us = self.virtual_us.saturating_add(us);
    }

    /// Clock time for the current virtual time; clamped far in the future instead of overflowing.
    fn target(&self) -> Time {
        let offset = (self.virtual_us as f64 * 1000.0 / self.options.speed).round_ties_even();
        // `as` clamps to the range of i64; half of it leaves room to add the anchor.
        self.anchor + Time::from_nanos((offset as i64).min(i64::MAX / 2))
    }

    /// Waits until the current virtual time without firing anything, e.g. at the end of a pass.
    fn wait_for_virtual_time(&mut self) -> Result<(), End> {
        let target = self.target();
        self.check_deadline(target)?;
        self.wait_until(target)
    }

    fn reach_virtual_time(&mut self, path: StepPath) -> Result<(), End> {
        let target = self.target();
        self.check_deadline(target)?;
        self.status.set(Some(PlaybackPosition { pass: self.pass, path }));
        self.wait_until(target)?;

        let late = self.clock.now() - target;
        if late > CATCH_UP_THRESHOLD {
            self.anchor += late;
        }

        Ok(())
    }

    /// With "play for", nothing fires at or after the deadline. When the next target lies beyond it, playback waits
    /// for the deadline itself and then stops, so a hold in progress lasts until the deadline. Real time counts too:
    /// a loop that takes no virtual time still stops when the deadline passes.
    fn check_deadline(&self, target: Time) -> Result<(), End> {
        let Repeat::For(limit) = self.options.repeat else {
            return Ok(());
        };

        let deadline = self.start + limit;
        if target < deadline && self.clock.now() < deadline {
            return Ok(());
        }

        self.wait_until(deadline)?;
        Err(End::Stopped)
    }

    fn wait_until(&self, target: Time) -> Result<(), End> {
        match self.clock.wait_until(target) {
            Wait::Reached => Ok(()),
            Wait::Stopped => Err(End::Stopped),
        }
    }
}

#[cfg(test)]
mod tests {
    use std::cell::RefCell;

    use super::super::builders::*;
    use super::*;
    use crate::fakes::{FakeClock, RecordingInput, ms};
    use crate::input::keys::*;
    use crate::input::{ClickType, Key, ScrollDirection};

    const START: Time = Time::from_millis(100);

    fn clock() -> FakeClock {
        FakeClock::new(START)
    }

    /// A time `millis` after the start.
    fn t(millis: i64) -> Time {
        START + ms(millis)
    }

    fn times(millis: &[i64]) -> Vec<Time> {
        millis.iter().map(|&millis| t(millis)).collect()
    }

    fn play_with(
        steps: &[Step],
        speed: f64,
        repeat: Repeat,
        input: &RecordingInput,
        clock: &FakeClock,
    ) -> Result<u32, InputRejected> {
        play(steps, PlaybackOptions { speed, repeat }, input, clock, &PlaybackStatus::default())
    }

    /// Plays at 1x and returns what was sent, with times counted from the start.
    fn log_of(steps: &[Step], repeat: Repeat) -> Vec<(i64, Vec<InputAction>)> {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        play_with(steps, 1.0, repeat, &input, &clock).unwrap();
        input.log().into_iter().map(|(time, batch)| ((time - START).as_millis(), batch)).collect()
    }

    fn once(steps: &[Step]) -> Vec<(i64, Vec<InputAction>)> {
        log_of(steps, Repeat::Times(1))
    }

    fn batches(log: Vec<(i64, Vec<InputAction>)>) -> Vec<Vec<InputAction>> {
        log.into_iter().map(|(_, batch)| batch).collect()
    }

    fn pressed(key: Key) -> Vec<InputAction> {
        batch::press_keys(&key.into())
    }

    fn key_down(key: Key) -> Vec<InputAction> {
        batch::keys_down(&key.into())
    }

    fn key_up(key: Key) -> Vec<InputAction> {
        batch::keys_up(&key.into())
    }

    fn button_down(button: MouseButton) -> Vec<InputAction> {
        batch::mouse_button(button, Direction::Down, None)
    }

    fn button_up(button: MouseButton) -> Vec<InputAction> {
        batch::mouse_button(button, Direction::Up, None)
    }

    #[test]
    fn actions_fire_at_cumulative_wait_times_scaled_by_speed() {
        for (speed, first, second) in [(1.0, 10, 30), (2.0, 5, 15), (0.25, 40, 120)] {
            let clock = clock();
            let input = RecordingInput::new(&clock);
            play_with(&[wait(10), press(A), wait(20), press(B)], speed, Repeat::Times(1), &input, &clock).unwrap();
            assert_eq!(input.times(), times(&[first, second]), "{speed}x");
        }
    }

    fn times_with_delay_after(number: Option<usize>, delay: i64) -> Vec<Time> {
        let clock = clock();
        let input = RecordingInput::new(&clock).after_send(|count| {
            if number.is_none_or(|number| number == count) {
                clock.advance(ms(delay));
            }
        });
        let steps = [wait(10), press(A), wait(10), press(B), wait(10), press(C)];
        play_with(&steps, 1.0, Repeat::Times(1), &input, &clock).unwrap();
        input.times()
    }

    #[test]
    fn time_spent_sending_input_does_not_drift() {
        assert_eq!(times_with_delay_after(None, 3), times(&[10, 20, 30]));
    }

    #[test]
    fn a_stall_fires_late_actions_without_dropping_them_then_keeps_spacing() {
        assert_eq!(times_with_delay_after(Some(1), 200), times(&[10, 210, 220]));
    }

    #[test]
    fn small_lateness_is_caught_up_without_moving_the_schedule() {
        assert_eq!(times_with_delay_after(Some(1), 15), times(&[10, 25, 30]));
    }

    #[test]
    fn each_step_type_sends_its_batch() {
        let (left, x1) = (MouseButton::Left, MouseButton::X1);
        let sent = once(&[
            click(left, ClickType::Double, Some(at(412, 318))),
            mouse_down(x1, None),
            scroll(ScrollDirection::Down, 3, Some(at(640, 400))),
            mouse_up(x1, None),
            move_to(1, 2),
            key_step(&[CTRL, S], KeyAction::Press),
            key_step(&[CTRL, SHIFT], KeyAction::Down),
            key_step(&[CTRL, SHIFT], KeyAction::Up),
            text("Hi"),
        ]);
        assert_eq!(
            batches(sent),
            [
                batch::click(left, ClickType::Double, Some(at(412, 318))),
                button_down(x1),
                batch::scroll(ScrollDirection::Down, 3, Some(at(640, 400))),
                button_up(x1),
                batch::move_to(at(1, 2)),
                batch::press_keys(&chord(&[CTRL, S])),
                batch::keys_down(&chord(&[CTRL, SHIFT])),
                batch::keys_up(&chord(&[CTRL, SHIFT])),
                batch::text("Hi"),
            ]
        );
    }

    #[test]
    fn repeats_continue_virtual_time_across_passes() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        assert_eq!(play_with(&[wait(10), press(A)], 1.0, Repeat::Times(3), &input, &clock), Ok(3));
        assert_eq!(input.times(), times(&[10, 20, 30]));
    }

    #[test]
    fn trailing_waits_count_before_the_next_pass() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        play_with(&[press(A), wait(10)], 1.0, Repeat::Times(3), &input, &clock).unwrap();
        assert_eq!(input.times(), times(&[0, 10, 20]));
        assert_eq!(clock.now(), t(30));
    }

    #[test]
    fn repeat_for_a_duration_ends_exactly_at_the_deadline() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        assert_eq!(play_with(&[wait(10), press(A)], 1.0, Repeat::For(ms(35)), &input, &clock), Ok(3));
        assert_eq!(input.times(), times(&[10, 20, 30]));
        assert_eq!(clock.now(), t(35));
    }

    #[test]
    fn a_macro_of_only_waits_honours_its_time() {
        for steps in [[wait(10)], [forever(vec![wait(10)])]] {
            let clock = clock();
            play_with(&steps, 1.0, Repeat::For(ms(35)), &RecordingInput::new(&clock), &clock).unwrap();
            assert_eq!(clock.now(), t(35));
        }
    }

    #[test]
    fn a_forever_block_that_takes_no_time_still_stops_at_the_deadline() {
        for steps in [vec![], vec![wait(0)]] {
            let clock = clock();
            clock.set_time_per_wait(ms(1));
            play_with(&[forever(steps)], 1.0, Repeat::For(ms(50)), &RecordingInput::new(&clock), &clock).unwrap();
            assert!((t(50)..=t(52)).contains(&clock.now()), "{:?}", clock.now());
        }
    }

    #[test]
    fn huge_durations_play_without_overflowing() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        let steps = [repeat(1_000_000, vec![wait(86_400_000)]), press(A)];
        play_with(&steps, 0.25, Repeat::Times(1), &input, &clock).unwrap();
        assert_eq!(input.batches(), [pressed(A)]);
    }

    #[test]
    fn an_empty_macro_plays_nothing() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        assert_eq!(play_with(&[], 1.0, Repeat::UntilStopped, &input, &clock), Ok(0));
        assert_eq!(input.log(), []);
    }

    #[test]
    fn ten_thousand_one_ms_steps_land_exactly() {
        let steps: Vec<Step> = (0..10_000).flat_map(|_| [wait(1), press(A)]).collect();
        let sent: Vec<i64> = once(&steps).iter().map(|(time, _)| *time).collect();
        assert_eq!(sent, (1..=10_000).collect::<Vec<_>>());
    }

    #[test]
    fn hold_for_presses_waits_then_releases_in_reverse() {
        let keys = chord(&[CTRL, W]);
        let hold = Step::HoldFor { target: HoldTarget::Keys(keys), us: 2_000_000 };
        assert_eq!(
            once(&[hold, press(A)]),
            [(0, batch::keys_down(&keys)), (2000, batch::keys_up(&keys)), (2000, pressed(A))]
        );
    }

    #[test]
    fn hold_for_a_mouse_button_presses_at_its_position() {
        let right = MouseButton::Right;
        assert_eq!(
            once(&[hold_mouse_for(right, Some(at(3, 4)), 1500)]),
            [(0, batch::mouse_button(right, Direction::Down, Some(at(3, 4)))), (1500, button_up(right))]
        );
    }

    #[test]
    fn speed_scales_hold_durations() {
        let clock = clock();
        let input = RecordingInput::new(&clock);
        play_with(&[hold_for(W, 2000)], 2.0, Repeat::Times(1), &input, &clock).unwrap();
        assert_eq!(input.times(), times(&[0, 1000]));
    }

    #[test]
    fn hold_while_wraps_its_body() {
        assert_eq!(
            once(&[hold_while(SHIFT, vec![press(A), wait(100), press(B)])]),
            [(0, key_down(SHIFT)), (0, pressed(A)), (100, pressed(B)), (100, key_up(SHIFT))]
        );
    }

    #[test]
    fn mouse_hold_releases_where_the_cursor_is() {
        let left = MouseButton::Left;
        assert_eq!(
            batches(once(&[hold_mouse_while(left, Some(at(10, 10)), vec![move_to(50, 50)])])),
            [batch::mouse_button(left, Direction::Down, Some(at(10, 10))), batch::move_to(at(50, 50)), button_up(left),]
        );
    }

    #[test]
    fn nested_repeats_keep_absolute_time() {
        let sent = once(&[repeat(2, vec![repeat(3, vec![wait(5), press(A)]), wait(10)])]);
        assert_eq!(sent.iter().map(|(time, _)| *time).collect::<Vec<_>>(), [5, 10, 15, 30, 35, 40]);
    }

    #[test]
    fn inputs_still_held_at_the_end_are_released_newest_first() {
        let middle = MouseButton::Middle;
        assert_eq!(
            batches(once(&[key_step(&[CTRL, SHIFT], KeyAction::Down), mouse_down(middle, None), press(A)])),
            [
                batch::keys_down(&chord(&[CTRL, SHIFT])),
                button_down(middle),
                pressed(A),
                button_up(middle),
                key_up(SHIFT),
                key_up(CTRL),
            ]
        );
    }

    #[test]
    fn inputs_left_down_are_released_at_the_end_of_every_pass() {
        assert_eq!(
            log_of(&[press(F), down(SHIFT), wait(3000)], Repeat::Times(2)),
            [
                (0, pressed(F)),
                (0, key_down(SHIFT)),
                (3000, key_up(SHIFT)),
                (3000, pressed(F)),
                (3000, key_down(SHIFT)),
                (6000, key_up(SHIFT)),
            ]
        );
    }

    #[test]
    fn a_key_left_down_stays_down_for_the_steps_after_it() {
        assert_eq!(
            once(&[down(SHIFT), wait(3000), press(F), wait(2000)]),
            [(0, key_down(SHIFT)), (3000, pressed(F)), (5000, key_up(SHIFT))]
        );
    }

    #[test]
    fn a_key_left_down_in_a_repeat_block_stays_down_until_the_pass_ends() {
        assert_eq!(
            once(&[repeat(2, vec![down(W), wait(1000)]), press(F)]),
            [(0, key_down(W)), (1000, key_down(W)), (2000, pressed(F)), (2000, key_up(W))]
        );
    }

    #[test]
    fn releasing_a_key_that_is_not_down_only_sends_the_release() {
        assert_eq!(batches(once(&[up(W), press(F)])), [key_up(W), pressed(F)]);
    }

    #[test]
    fn pressing_a_held_key_down_again_releases_it_once() {
        assert_eq!(batches(once(&[down(SHIFT), down(SHIFT)])), [key_down(SHIFT), key_down(SHIFT), key_up(SHIFT)]);
    }

    /// Stops after the `number`th batch and returns what was sent.
    fn stopped_after(number: usize, steps: &[Step]) -> Vec<Vec<InputAction>> {
        let clock = clock();
        let input = RecordingInput::new(&clock).after_send(|count| {
            if count == number {
                clock.stop();
            }
        });
        assert_eq!(play_with(steps, 1.0, Repeat::Times(1), &input, &clock), Ok(0));
        input.batches()
    }

    #[test]
    fn stopping_during_a_long_wait_releases_held_inputs() {
        let left = MouseButton::Left;
        assert_eq!(
            stopped_after(2, &[down(SHIFT), mouse_down(left, None), wait(3_600_000), press(A)]),
            [key_down(SHIFT), button_down(left), button_up(left), key_up(SHIFT)]
        );
    }

    #[test]
    fn stopping_inside_a_hold_releases_it() {
        assert_eq!(stopped_after(1, &[hold_for(W, 10_000), press(F)]), [key_down(W), key_up(W)]);
        assert_eq!(
            stopped_after(2, &[hold_while(SHIFT, vec![press(A), wait(1000), press(B)])]),
            [key_down(SHIFT), pressed(A), key_up(SHIFT)]
        );
    }

    #[test]
    fn a_forever_repeat_runs_until_stopped() {
        assert_eq!(stopped_after(1000, &[forever(vec![wait(1), press(A)])]).len(), 1000);
    }

    /// Plays with some batches rejected and returns what was sent; playback must report the rejection.
    fn rejected_at(numbers: &[usize], steps: &[Step], repeat: Repeat) -> Vec<Vec<InputAction>> {
        let clock = clock();
        let input = numbers.iter().fold(RecordingInput::new(&clock), |input, &number| input.reject(number));
        assert_eq!(play_with(steps, 1.0, repeat, &input, &clock), Err(InputRejected));
        input.batches()
    }

    #[test]
    fn a_rejected_input_releases_what_is_held_and_is_reported() {
        assert_eq!(
            rejected_at(&[2], &[hold_while(W, vec![press(A), press(B)])], Repeat::Times(1)),
            [key_down(W), pressed(A), key_up(W)]
        );
    }

    #[test]
    fn inputs_pressed_by_a_rejected_batch_are_still_released() {
        let left = MouseButton::Left;
        assert_eq!(
            rejected_at(&[2], &[down(SHIFT), mouse_down(left, None), press(A)], Repeat::Times(1)),
            [key_down(SHIFT), button_down(left), button_up(left), key_up(SHIFT)]
        );
    }

    #[test]
    fn a_rejected_release_does_not_keep_the_others_down() {
        let left = MouseButton::Left;
        assert_eq!(
            rejected_at(&[3, 4], &[down(SHIFT), mouse_down(left, None), press(A)], Repeat::Times(1)),
            [key_down(SHIFT), button_down(left), pressed(A), button_up(left), key_up(SHIFT)]
        );
    }

    #[test]
    fn a_rejected_release_between_passes_stops_playback() {
        assert_eq!(rejected_at(&[2], &[down(SHIFT)], Repeat::Times(2)), [key_down(SHIFT), key_up(SHIFT)]);
    }

    #[test]
    fn a_hold_running_past_the_deadline_lasts_until_the_deadline() {
        assert_eq!(log_of(&[hold_for(W, 10_000)], Repeat::For(ms(5000))), [(0, key_down(W)), (5000, key_up(W))]);
    }

    #[test]
    fn a_deadline_inside_a_hold_still_releases_it() {
        let steps = [hold_while(SHIFT, vec![repeat(10, vec![wait(10), press(A)])])];
        assert_eq!(
            batches(log_of(&steps, Repeat::For(ms(25)))),
            [key_down(SHIFT), pressed(A), pressed(A), key_up(SHIFT)]
        );
    }

    #[test]
    fn position_reports_the_pass_and_the_running_step_then_clears() {
        let clock = clock();
        let status = PlaybackStatus::default();
        let seen = RefCell::new(Vec::new());
        let input = RecordingInput::new(&clock).after_send(|_| {
            let position = status.get().unwrap();
            seen.borrow_mut().push((position.pass, position.path));
        });
        let options = PlaybackOptions { speed: 1.0, repeat: Repeat::Times(2) };
        play(&[wait(1), press(A), repeat(2, vec![press(B)])], options, &input, &clock, &status).unwrap();

        let pass = |pass| [(pass, path(&[1])), (pass, path(&[2, 0])), (pass, path(&[2, 0]))];
        assert_eq!(*seen.borrow(), [pass(1), pass(2)].concat());
        assert_eq!(status.get(), None);
    }

    #[test]
    fn position_stays_on_a_wait_while_it_lasts() {
        /// Notes which step is running whenever there is something to wait for.
        struct WatchedClock<'a> {
            clock: FakeClock,
            status: &'a PlaybackStatus,
            seen: RefCell<Vec<(Time, StepPath)>>,
        }

        impl Clock for WatchedClock<'_> {
            fn now(&self) -> Time {
                self.clock.now()
            }

            fn wait_until(&self, target: Time) -> Wait {
                if target > self.now() {
                    self.seen.borrow_mut().push((target - START, self.status.get().unwrap().path));
                }

                self.clock.wait_until(target)
            }
        }

        let status = PlaybackStatus::default();
        let clock = WatchedClock { clock: clock(), status: &status, seen: RefCell::default() };
        let quiet = FakeClock::new(START);
        let steps = [wait(5), press(A), repeat(2, vec![wait(3)]), wait(7)];
        play(
            &steps,
            PlaybackOptions { speed: 1.0, repeat: Repeat::Times(1) },
            &RecordingInput::new(&quiet),
            &clock,
            &status,
        )
        .unwrap();

        let expected = [(5, &[0][..]), (8, &[2, 0]), (11, &[2, 0]), (18, &[3])];
        assert_eq!(*clock.seen.borrow(), expected.map(|(time, at)| (ms(time), path(at))));
    }
}
