//! Runs that click or play while the window stays free: each has a thread of its own, because waiting blocks it.

use std::cell::RefCell;
use std::io;
use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::mpsc::{Receiver, Sender, channel};
use std::sync::{Arc, Mutex, PoisonError};
use std::thread::{self, JoinHandle};

use precisio_core::clicking::{self, AutoClickerSettings, Random};
use precisio_core::input::{InputAction, InputRejected, InputSimulator};
use precisio_core::macros::{self, PlaybackOptions, PlaybackPosition, PlaybackStatus, Step};
use precisio_core::recording::{MacroRecorder, RecordedEvent, RecordingCut};
use precisio_core::time::Time;
use precisio_win32::{MouseHook, RunClock, Stopper, SystemInput, now, raise_priority};
use windows_sys::Win32::Foundation::HWND;

use crate::ui::win;

/// Stops the run that is going on, for when the window cannot.
static CURRENT: Mutex<Option<Stopper>> = Mutex::new(None);

pub fn stop_current() {
    if let Some(stopper) = CURRENT.lock().unwrap_or_else(PoisonError::into_inner).take() {
        stopper.stop();
    }
}

/// The real mouse and keyboard. A debug build started with `PRECISIO_DRY_RUN` sends nothing, to look at a run without
/// anything being clicked.
struct Output {
    is_dry: bool,
}

impl Output {
    fn new() -> Output {
        Output { is_dry: cfg!(debug_assertions) && std::env::var_os("PRECISIO_DRY_RUN").is_some() }
    }
}

impl InputSimulator for Output {
    fn send(&self, batch: &[InputAction]) -> Result<(), InputRejected> {
        if self.is_dry { Ok(()) } else { SystemInput.send(batch) }
    }
}

/// The auto clicker at work.
pub struct ClickerRun {
    pub settings: AutoClickerSettings,
    clicks: Arc<AtomicU32>,
    start: Time,
    stopper: Stopper,
    thread: JoinHandle<Result<(), InputRejected>>,
}

impl ClickerRun {
    /// Starts clicking. `window` gets `message` when the run ends, for whatever reason.
    pub fn start(settings: AutoClickerSettings, window: HWND, message: u32) -> io::Result<ClickerRun> {
        let clock = RunClock::new()?;
        let stopper = clock.stopper();
        let clicks = Arc::new(AtomicU32::new(0));
        let counter = clicks.clone();
        let window = window as usize;
        let start = now();
        let thread = thread::Builder::new().name("auto clicker".into()).spawn(move || {
            raise_priority();
            let mut random = Random::from_seed(start.as_nanos() as u64);
            let result = clicking::run(&settings, &Output::new(), &clock, &mut random, &counter);
            win::post(window as HWND, message, 0, 0);
            result
        })?;
        *CURRENT.lock().unwrap_or_else(PoisonError::into_inner) = Some(stopper.clone());
        Ok(ClickerRun { settings, clicks, start, stopper, thread })
    }

    pub fn clicks(&self) -> u32 {
        self.clicks.load(Ordering::Relaxed)
    }

    pub fn elapsed(&self) -> Time {
        now() - self.start
    }

    pub fn stop(&self) {
        self.stopper.stop();
    }

    /// Stops, and waits until the last click is out.
    pub fn finish(self) -> Result<(), InputRejected> {
        self.stop();
        self.thread.join().unwrap_or(Ok(()))
    }
}

/// A macro that is playing.
pub struct MacroRun {
    /// The macro as it was when playing began; editing goes on with a copy.
    pub steps: Arc<Vec<Step>>,
    pub options: PlaybackOptions,
    status: Arc<PlaybackStatus>,
    start: Time,
    stopper: Stopper,
    thread: JoinHandle<Result<u32, InputRejected>>,
}

impl MacroRun {
    /// Starts playing. `window` gets `message` when it ends, for whatever reason.
    pub fn start(steps: Arc<Vec<Step>>, options: PlaybackOptions, window: HWND, message: u32) -> io::Result<MacroRun> {
        let clock = RunClock::new()?;
        let stopper = clock.stopper();
        let status = Arc::new(PlaybackStatus::default());
        let (played, shared) = (steps.clone(), status.clone());
        let window = window as usize;
        let start = now();
        let thread = thread::Builder::new().name("macro player".into()).spawn(move || {
            raise_priority();
            let result = macros::play(&played, options, &Output::new(), &clock, &shared);
            win::post(window as HWND, message, 0, 0);
            result
        })?;
        *CURRENT.lock().unwrap_or_else(PoisonError::into_inner) = Some(stopper.clone());
        Ok(MacroRun { steps, options, status, start, stopper, thread })
    }

    /// Where it is; `None` before the first step and after the last.
    pub fn position(&self) -> Option<PlaybackPosition> {
        self.status.get()
    }

    pub fn elapsed(&self) -> Time {
        now() - self.start
    }

    pub fn stop(&self) {
        self.stopper.stop();
    }

    /// Stops, and waits until everything the macro held is released. Gives back how many whole passes it played.
    pub fn finish(self) -> Result<u32, InputRejected> {
        self.stop();
        self.thread.join().unwrap_or(Ok(0))
    }
}

/// Where the keyboard hook leaves the keys that no hotkey took, while a macro is recorded.
#[derive(Clone, Default)]
pub struct KeyTap(Arc<Mutex<Option<Sender<RecordedEvent>>>>);

impl KeyTap {
    /// Called in the hook, which all input waits for: it only passes the event on.
    pub fn pass(&self, event: impl FnOnce() -> RecordedEvent) {
        if let Some(sender) = &*self.0.lock().unwrap_or_else(PoisonError::into_inner) {
            let _ = sender.send(event());
        }
    }

    fn connect(&self, sender: Option<Sender<RecordedEvent>>) {
        *self.0.lock().unwrap_or_else(PoisonError::into_inner) = sender;
    }
}

/// A recording that is going on. The hooks only queue what they see, with the time they saw it; the window turns it
/// into steps a few times a second.
pub struct Recording {
    recorder: RefCell<MacroRecorder>,
    events: Receiver<RecordedEvent>,
    keys: KeyTap,
    /// Installed only while recording: every move of the mouse goes through it.
    mouse: MouseHook,
    start: Time,
}

impl Recording {
    pub fn start(keys: &KeyTap) -> io::Result<Recording> {
        let (sender, events) = channel();
        let start = now();
        let moves = sender.clone();
        let mouse = MouseHook::new(move |event| {
            let _ = moves.send(event);
        })?;
        keys.connect(Some(sender));
        Ok(Recording { recorder: RefCell::new(MacroRecorder::new(start)), events, keys: keys.clone(), mouse, start })
    }

    pub fn elapsed(&self) -> Time {
        now() - self.start
    }

    /// Takes in what happened since the last time.
    pub fn collect(&self) {
        let mut recorder = self.recorder.borrow_mut();
        self.events.try_iter().for_each(|event| recorder.add(&event));
    }

    pub fn step_count(&self) -> usize {
        self.recorder.borrow().step_count()
    }

    pub fn is_full(&self) -> bool {
        self.recorder.borrow().is_full()
    }

    /// Ends the recording now. What the hooks see from here on is no part of it.
    pub fn finish(self, cut: RecordingCut) -> Vec<Step> {
        let end = now();
        self.keys.connect(None);
        let Recording { recorder, events, mouse, .. } = self;
        drop(mouse);
        let mut recorder = recorder.into_inner();
        events.try_iter().filter(|event| event.time <= end).for_each(|event| recorder.add(&event));
        recorder.finish(cut)
    }
}
