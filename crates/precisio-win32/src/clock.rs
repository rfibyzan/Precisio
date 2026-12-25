use std::io;
use std::os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle};
use std::ptr::null;
use std::sync::{Arc, OnceLock};
use std::time::Instant;

use precisio_core::time::{Clock, Time, Wait};
use windows_sys::Win32::Foundation::{HANDLE, WAIT_OBJECT_0};
use windows_sys::Win32::System::Threading::{
    CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, CreateEventW, CreateWaitableTimerExW, GetCurrentThread, INFINITE, SetEvent,
    SetThreadPriority, SetWaitableTimer, THREAD_PRIORITY_ABOVE_NORMAL, TIMER_ALL_ACCESS, WaitForMultipleObjects,
    WaitForSingleObject,
};

/// The time on the one clock everything in Precisio uses, from `QueryPerformanceCounter`.
pub fn now() -> Time {
    static ORIGIN: OnceLock<Instant> = OnceLock::new();
    Time::from_nanos(ORIGIN.get_or_init(Instant::now).elapsed().as_nanos() as i64)
}

/// Lets the current thread wake up on time even when other programs keep the CPU busy.
pub fn raise_priority() {
    // SAFETY: changes only the calling thread.
    unsafe { SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_ABOVE_NORMAL) };
}

/// The clock of one run. While it waits, its thread sleeps on a high-resolution timer: it uses no CPU and wakes
/// within about half a millisecond of the target.
#[derive(Debug)]
pub struct RunClock {
    timer: OwnedHandle,
    stop: Arc<OwnedHandle>,
}

/// Stops the run whose clock it came from, from any thread.
#[derive(Clone, Debug)]
pub struct Stopper(Arc<OwnedHandle>);

impl RunClock {
    /// High-resolution timers exist since Windows 10 version 1803. Before it, waits are as exact as the system
    /// timer, about 16 ms.
    pub fn new() -> io::Result<RunClock> {
        // SAFETY: the calls take no pointers to memory of ours, and each handle has this one owner.
        unsafe {
            let precise =
                CreateWaitableTimerExW(null(), null(), CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
            let timer = own(precise).or_else(|_| own(CreateWaitableTimerExW(null(), null(), 0, TIMER_ALL_ACCESS)))?;
            let stop = own(CreateEventW(null(), 1, 0, null()))?;
            Ok(RunClock { timer, stop: Arc::new(stop) })
        }
    }

    pub fn stopper(&self) -> Stopper {
        Stopper(self.stop.clone())
    }
}

impl Stopper {
    pub fn stop(&self) {
        // SAFETY: the event is open for as long as this holds it.
        unsafe { SetEvent(self.0.as_raw_handle()) };
    }
}

/// # Safety
/// The handle is null, or open with no other owner.
unsafe fn own(handle: HANDLE) -> io::Result<OwnedHandle> {
    if handle.is_null() {
        return Err(io::Error::last_os_error());
    }

    // SAFETY: as the caller promises.
    Ok(unsafe { OwnedHandle::from_raw_handle(handle) })
}

impl Clock for RunClock {
    fn now(&self) -> Time {
        now()
    }

    fn wait_until(&self, target: Time) -> Wait {
        let handles = [self.stop.as_raw_handle(), self.timer.as_raw_handle()];
        // SAFETY: both handles are open for as long as `self`, and the due time outlives the call that reads it.
        unsafe {
            if WaitForSingleObject(handles[0], 0) == WAIT_OBJECT_0 {
                return Wait::Stopped;
            }

            // Again if the timer is a hair early.
            loop {
                let rest = (target - now()).as_nanos();
                if rest <= 0 {
                    return Wait::Reached;
                }

                // Negative is from now, in units of 100 ns; rounded up, so that one wait is enough.
                let due = -((rest + 99) / 100);
                let set = SetWaitableTimer(handles[1], &due, 0, None, null(), 0);
                assert!(set != 0, "{}", io::Error::last_os_error());
                if WaitForMultipleObjects(2, handles.as_ptr(), 0, INFINITE) == WAIT_OBJECT_0 {
                    return Wait::Stopped;
                }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use std::thread;

    use super::*;

    #[test]
    fn it_never_wakes_early() {
        let clock = RunClock::new().unwrap();
        for _ in 0..20 {
            let target = clock.now() + Time::from_micros(1_300);
            assert_eq!(clock.wait_until(target), Wait::Reached);
            assert!(clock.now() >= target);
        }
    }

    #[test]
    fn a_stop_ends_the_wait_and_every_later_one() {
        let clock = RunClock::new().unwrap();
        let stopper = clock.stopper();
        let hour = clock.now() + Time::from_secs(3600);
        let stopping = thread::spawn(move || stopper.stop());
        assert_eq!(clock.wait_until(hour), Wait::Stopped);
        assert_eq!(clock.wait_until(Time::ZERO), Wait::Stopped);
        stopping.join().unwrap();
    }
}
