//! Fakes the tests share: a clock that jumps, input that is only written down, and random numbers from a list.

use std::cell::{Cell, RefCell};
use std::collections::VecDeque;

use crate::clicking::RandomSource;
use crate::input::{InputAction, InputRejected, InputSimulator};
use crate::time::{Clock, Time, Wait};

pub fn ms(millis: i64) -> Time {
    Time::from_millis(millis)
}

/// A clock whose waits complete instantly by jumping forward to the target.
pub struct FakeClock {
    now: Cell<Time>,
    stopped: Cell<bool>,
    time_per_wait: Cell<Time>,
}

impl FakeClock {
    pub fn new(start: Time) -> FakeClock {
        FakeClock { now: Cell::new(start), stopped: Cell::new(false), time_per_wait: Cell::new(Time::ZERO) }
    }

    pub fn advance(&self, by: Time) {
        self.now.set(self.now.get() + by);
    }

    pub fn stop(&self) {
        self.stopped.set(true);
    }

    /// Makes every wait take this long, however near its target: real time passes even in a loop that waits for
    /// nothing.
    pub fn set_time_per_wait(&self, time: Time) {
        self.time_per_wait.set(time);
    }
}

impl Clock for FakeClock {
    fn now(&self) -> Time {
        self.now.get()
    }

    fn wait_until(&self, target: Time) -> Wait {
        if self.stopped.get() {
            return Wait::Stopped;
        }

        self.now.set(self.now.get().max(target) + self.time_per_wait.get());
        Wait::Reached
    }
}

/// Writes down every batch with its time.
pub struct RecordingInput<'a> {
    clock: &'a FakeClock,
    log: RefCell<Vec<(Time, Vec<InputAction>)>>,
    after_send: Box<dyn Fn(usize) + 'a>,
    rejected: Vec<usize>,
}

impl<'a> RecordingInput<'a> {
    pub fn new(clock: &'a FakeClock) -> Self {
        RecordingInput { clock, log: RefCell::default(), after_send: Box::new(|_| {}), rejected: Vec::new() }
    }

    /// Runs `action` after each batch with the number of batches so far.
    pub fn after_send(self, action: impl Fn(usize) + 'a) -> Self {
        RecordingInput { after_send: Box::new(action), ..self }
    }

    /// Rejects the `number`th batch, counted from 1. It is still written down.
    pub fn reject(mut self, number: usize) -> Self {
        self.rejected.push(number);
        self
    }

    pub fn log(&self) -> Vec<(Time, Vec<InputAction>)> {
        self.log.borrow().clone()
    }

    pub fn times(&self) -> Vec<Time> {
        self.log.borrow().iter().map(|(time, _)| *time).collect()
    }

    pub fn batches(&self) -> Vec<Vec<InputAction>> {
        self.log.borrow().iter().map(|(_, batch)| batch.clone()).collect()
    }
}

impl InputSimulator for RecordingInput<'_> {
    fn send(&self, batch: &[InputAction]) -> Result<(), InputRejected> {
        self.log.borrow_mut().push((self.clock.now(), batch.to_vec()));
        let count = self.log.borrow().len();
        (self.after_send)(count);
        if self.rejected.contains(&count) { Err(InputRejected) } else { Ok(()) }
    }
}

/// Returns the given values in order and fails on any unexpected extra draw.
pub struct SequenceRandom(VecDeque<f64>);

impl SequenceRandom {
    pub fn new(values: &[f64]) -> SequenceRandom {
        SequenceRandom(values.iter().copied().collect())
    }
}

impl RandomSource for SequenceRandom {
    fn next(&mut self) -> f64 {
        self.0.pop_front().expect("random source drawn more times than the test expected")
    }
}
