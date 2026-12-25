//! Every text Precisio shows, apart from those that `precisio-core` puts together.

use precisio_core::hotkeys::HotkeyAction;
use precisio_core::input::ScrollDirection;
use precisio_core::macros::{
    ClickChoice, DurationUnit, HoldChoice, Issue, IssueKind, KeyChoice, RepeatChoice, StepError, StepKind,
};
use precisio_core::settings::Theme;
use precisio_core::text::{count, group};

use crate::tray::Status;

pub const APP: &str = "Precisio";
pub const AUTO_CLICKER: &str = "Auto Clicker";
pub const MACRO: &str = "Macro";
pub const SETTINGS: &str = "Settings";
pub const PIN_ON: &str = "Always on top: on";
pub const PIN_OFF: &str = "Always on top: off";
pub const MINIMIZE: &str = "Minimize";
pub const MINIMIZE_INTO_TRAY: &str = "Minimize to tray";
pub const CLOSE: &str = "Close";

pub const CLICK_EVERY: &str = "Click every";
pub const INTERVAL: &str = "Interval";
pub const HOURS: &str = "Hours";
pub const MINUTES: &str = "Minutes";
pub const SECONDS: &str = "Seconds";
pub const MILLISECONDS: &str = "Milliseconds";
pub const UNIT_HOURS: &str = "h";
pub const UNIT_MINUTES: &str = "min";
pub const UNIT_SECONDS: &str = "s";
pub const UNIT_MILLISECONDS: &str = "ms";
pub const VARY_BY: &str = "Vary by";
pub const INTERVAL_VARIATION: &str = "Random variation";
pub const POSITION_VARIATION: &str = "Position variation";
pub const PLUS_MINUS_MS: &str = "± ms";
pub const PLUS_MINUS_PX: &str = "± px";
pub const FAST_INTERVAL: &str = "Under 10 ms can slow other apps down";
/// In place of a rate that cannot be worked out.
pub const NO_RATE: &str = "–";
pub const CLICKS_PER_SECOND: &str = "clicks per second";

pub const MOUSE_BUTTON: &str = "Mouse button";
pub const LEFT: &str = "Left";
pub const MIDDLE: &str = "Middle";
pub const RIGHT: &str = "Right";
pub const CLICK_TYPE: &str = "Click type";
pub const SINGLE_CLICK: &str = "Single click";
pub const DOUBLE_CLICK: &str = "Double click";
pub const REPEAT: &str = "Repeat";
pub const UNTIL_STOPPED: &str = "Until stopped";
pub const COUNT: &str = "Count";
pub const REPEAT_COUNT: &str = "Repeat count";
pub const POSITION: &str = "Position";
pub const AT_THE_CURSOR: &str = "At the cursor";
pub const FIXED_POINT: &str = "Fixed point";
pub const X: &str = "X";
pub const Y: &str = "Y";
pub const PICK: &str = "Pick";
pub const PICK_ON_SCREEN: &str = "Pick on screen";
pub const PICK_HINT: &str = "Click to pick · Esc to cancel";

pub const START: &str = "Start";
pub const STOP: &str = "Stop";
pub const CLICKS_SO_FAR: &str = "Clicks so far";

pub const UNTITLED: &str = "Untitled";
pub const UNSAVED: &str = "unsaved";
pub const NEW: &str = "New";
pub const OPEN: &str = "Open";
pub const SAVE: &str = "Save";
pub const RECORD: &str = "Record";
pub const RECORD_HERE: &str = "Record here";
pub const STOP_RECORDING: &str = "Stop recording";
pub const ADD_STEP: &str = "Add step";
pub const PLAY: &str = "Play";
pub const STEPS: &str = "Steps";
pub const NO_STEPS: &str = "No steps yet";
pub const NO_STEPS_HELP: [&str; 2] = ["Press Record and do the actions once,", "or build them with Add step."];
pub const RECORDING_HELP: &str = "Do the actions now, in any window.";
pub const CHOOSE_STEP: [&str; 2] = ["Choose a step", "to see its settings here."];
pub const RECORDING_PANE_HELP: &str = "Your steps then appear in the list.";

pub const PLAYBACK: &str = "Playback";
pub const SPEED: &str = "Speed";
pub const AS_RECORDED: &str = "1x, as recorded";
pub const REPEAT_MINUTES: &str = "Repeat for, in minutes";

pub const DUPLICATE: &str = "Duplicate";
pub const DUPLICATE_TIP: &str = "Duplicate (Ctrl+D)";
pub const DELETE: &str = "Delete";
pub const DELETE_TIP: &str = "Delete (Del)";
pub const CLOSE_STEP: &str = "Close step settings";
pub const CLOSE_STEP_TIP: &str = "Close step settings (Esc)";
pub const KEY: &str = "Key";
pub const CHOOSE_KEY: &str = "Choose from a list of keys";
pub const WAITING_FOR_KEY: &str = "Waiting for a key…";
pub const KEY_HELP: [&str; 2] = ["Click the field, then press the key.", "Pick Precisio’s own hotkeys from the list."];
pub const BUTTON: &str = "Button";
pub const ACTION: &str = "Action";
pub const DURATION: &str = "Duration";
pub const DURATION_UNIT: &str = "Unit";
pub const DURATION_HELP: &str = "0 to 24 hours";
pub const HOLD_HELP: &str = "Released afterwards";
pub const DIRECTION: &str = "Direction";
pub const TICKS: &str = "Number of ticks";
pub const TEXT: &str = "Text";
pub const TEXT_HELP: &str = "New lines are sent as Enter";
/// Where it ends a sentence that begins with "Repeat".
pub const UNTIL_STOPPED_AFTER: &str = "until stopped";
pub const HOW_MANY_TIMES: &str = "How many times";
pub const WHAT_TO_HOLD: &str = "What to hold";
pub const GROUP_HELP: &str = "Group them in a block";
pub const END_OF_BLOCK: &str = "end of block";
pub const END_OF_BLOCK_HELP: [&str; 2] = ["Its settings are in the step that", "opens the block."];

pub const GROUP_IN_REPEAT: &str = "Group in Repeat";
pub const GROUP_IN_HOLD: &str = "Group in Hold while";
pub const UNGROUP: &str = "Ungroup";
pub const FOLD: &str = "Fold";
pub const UNFOLD: &str = "Unfold";

pub const MACRO_FILES: &str = "Precisio macro (*.precisio)";
pub const OPEN_FAILED: &str = "Macro can’t be opened";
pub const OPEN_FAILED_NEWER: &str = "This file was made by a newer Precisio. Update Precisio to open it.";
pub const OPEN_FAILED_TOO_LARGE: &str = "This file is over 64 MB, too large for a macro.";
pub const SAVE_FAILED: &str = "Macro can’t be saved";
pub const SAVE_CHANGES: &str = "Save changes?";
pub const DONT_SAVE: &str = "Don’t save";
pub const CANCEL: &str = "Cancel";

pub const PLAY_FAILED: &str = "Macro can’t be played";
pub const RECORDING_FAILED: &str = "Recording can’t start";
pub const NO_KEYBOARD: &str = "Windows didn’t let Precisio follow the keyboard. Close Precisio and open it again.";
pub const TOO_DEEP: &str = "Blocks can be nested at most 8 levels deep.";
pub const RECORDING_EMPTY: &str = "No input was recorded, so the macro didn’t change.";

pub const READY: &str = "Ready";
pub const RUNNING: &str = "Running";
pub const PLAYING: &str = "Playing";
pub const RECORDING: &str = "Recording";
pub const EMERGENCY_STOP: &str = "Emergency stop";

pub const INTERVAL_TOO_SHORT: &str = "The interval must be at least 1 ms.";
pub const INTERVAL_TOO_LONG: &str = "The interval can be at most 24 hours.";
pub const VARIATION_TOO_LARGE: &str = "Random variation must be less than half the interval.";
pub const REPEAT_COUNT_TOO_SMALL: &str = "The repeat count must be at least 1.";

pub const HOTKEYS: &str = "Hotkeys";
pub const PRESS_A_KEY: &str = "Press a key…";
pub const NO_HOTKEY: &str = "None";
pub const CLEAR_HOTKEY: &str = "Clear hotkey";
pub const CLEAR_HOTKEY_TIP: &str = "Clear hotkey (Del)";
pub const BLOCKS_TYPING: &str = "Can’t be used for typing";
pub const SHARED_HOTKEY: &str = "Also used by another app";
pub const HOTKEY_HELP: &str = "Click a field, then press the new key or combination. Click outside to cancel. Other \
    apps don’t receive these hotkeys while Precisio is open.";
pub const HOTKEYS_FAILED: &str = "Hotkey can’t be changed";
pub const THEME: &str = "Theme";
pub const WINDOW: &str = "Window";
pub const ALWAYS_ON_TOP: &str = "Always on top";
pub const MINIMIZE_TO_TRAY: &str = "Minimize to system tray";
pub const RESTORE_DEFAULTS: &str = "Restore defaults";
pub const SETTINGS_NOT_SAVED: &str = "Settings not saved";

pub const SHOW_PRECISIO: &str = "Show Precisio";
pub const EXIT: &str = "Exit";

pub const NEEDS_WINDOWS_10: &str = "Precisio needs Windows 10 version 1809 or later.";
pub const STOPPED: &str = "Precisio stopped";
pub const INPUT_BLOCKED: &str = "Input blocked by Windows";
pub const INPUT_BLOCKED_WHY: &str = "The target window runs as administrator, so Windows blocks clicks and keys from \
    Precisio. Run Precisio as administrator to use it with that window.";

pub fn of_total(total: &str) -> String {
    format!("of {total}")
}

pub fn every(interval: &str) -> String {
    format!("every {interval}")
}

pub fn last_run(clicks: &str, time: &str) -> String {
    format!("Last run: {clicks} in {time}")
}

pub fn enter_a_whole_number(field: &str) -> String {
    format!("{field}: enter a whole number, such as 5.")
}

/// The name of a choice as screen readers hear it: what it is a choice of comes first.
pub fn choice(of: &str, name: &str) -> String {
    format!("{of}: {name}")
}

pub fn hotkey_shared(hotkey: &str) -> String {
    format!("{hotkey} is also used by another app. That app won’t receive it while Precisio is running.")
}

/// What a hotkey does, beside its field in Settings.
pub fn hotkey(action: HotkeyAction) -> &'static str {
    match action {
        HotkeyAction::StartStop => "Start/stop auto clicker",
        HotkeyAction::Record => "Record macro",
        HotkeyAction::Play => "Play macro",
        HotkeyAction::Emergency => EMERGENCY_STOP,
    }
}

/// Short enough to stand below the name of another hotkey.
pub fn same_hotkey(other: HotkeyAction) -> String {
    let name = if other == HotkeyAction::StartStop { "Start/stop" } else { hotkey(other) };
    format!("Same as {name}")
}

pub fn theme(theme: Theme) -> &'static str {
    match theme {
        Theme::Windows => "Windows",
        Theme::Light => "Light",
        Theme::Dark => "Dark",
    }
}

pub fn settings_not_saved(path: &str, why: &str) -> String {
    format!("The settings apply until Precisio closes, but can’t be saved to {path}.\n\n{why}")
}

pub fn tray_tip(status: Status) -> &'static str {
    match status {
        Status::Idle => APP,
        Status::Clicking => "Precisio: auto clicker running",
        Status::Playing => "Precisio: macro playing",
        Status::Recording => "Precisio: recording a macro",
    }
}

/// A name in the "Add step" menu, and the title of the step's settings.
pub fn step_kind(kind: StepKind) -> &'static str {
    match kind {
        StepKind::Wait => "Wait",
        StepKind::Click => "Mouse click",
        StepKind::Scroll => "Scroll",
        StepKind::Move => "Move cursor",
        StepKind::Key => "Keyboard key",
        StepKind::Text => "Type text",
        StepKind::Repeat => "Repeat",
        StepKind::HoldWhile => "Hold while",
    }
}

pub fn key_choice(choice: KeyChoice) -> &'static str {
    match choice {
        KeyChoice::Press => "Press",
        KeyChoice::Hold => "Hold",
        KeyChoice::Down => "Start holding",
        KeyChoice::Up => "Release",
    }
}

pub fn click_choice(choice: ClickChoice) -> &'static str {
    match choice {
        ClickChoice::Once => "Click once",
        ClickChoice::Twice => "Double click",
        ClickChoice::Hold => "Hold",
        ClickChoice::Down => "Start holding",
        ClickChoice::Up => "Release",
    }
}

pub fn hold_choice(choice: HoldChoice) -> &'static str {
    match choice {
        HoldChoice::Keys => "Keyboard",
        HoldChoice::Mouse => "Mouse",
    }
}

pub fn direction(direction: ScrollDirection) -> &'static str {
    match direction {
        ScrollDirection::Up => "Up",
        ScrollDirection::Down => "Down",
        ScrollDirection::Left => "Left",
        ScrollDirection::Right => "Right",
    }
}

pub fn unit(unit: DurationUnit) -> &'static str {
    match unit {
        DurationUnit::Milliseconds => "milliseconds",
        DurationUnit::Seconds => "seconds",
        DurationUnit::Minutes => "minutes",
    }
}

pub fn short_unit(unit: DurationUnit) -> &'static str {
    match unit {
        DurationUnit::Milliseconds => UNIT_MILLISECONDS,
        DurationUnit::Seconds => UNIT_SECONDS,
        DurationUnit::Minutes => UNIT_MINUTES,
    }
}

/// What follows a number of repetitions: "times", or "time" after 1.
pub fn times(number: &str) -> &'static str {
    if number.trim() == "1" { "time" } else { "times" }
}

/// What follows the number in the playback settings.
pub fn repeat_choice(choice: RepeatChoice, number: &str) -> &'static str {
    match choice {
        RepeatChoice::Count => times(number),
        RepeatChoice::UntilStopped => UNTIL_STOPPED_AFTER,
        RepeatChoice::ForDuration if number.trim() == "1" => "minute",
        RepeatChoice::ForDuration => "minutes",
    }
}

/// Short enough to stand beside the label of the field.
pub fn step_error(error: StepError) -> &'static str {
    match error {
        StepError::NotANumber => "Enter a number.",
        StepError::Comma => "Use a period, as in 2.5.",
        StepError::DurationTooLong => "At most 24 hours.",
        StepError::DurationTooShort => "At least 1 ms.",
        StepError::NotAWholeNumber => "Enter a whole number.",
        StepError::TicksOutOfRange => "Enter 1 to 100.",
        StepError::RepeatCountOutOfRange => "Enter 1 to 1,000,000.",
        StepError::TextEmpty => "Enter some text.",
        StepError::TextTooLong => "At most 10,000 characters.",
    }
}

pub fn repeat_out_of_range(minutes: bool) -> String {
    let what = if minutes { "10,080 minutes (7 days)" } else { "1,000,000 times" };
    format!("{REPEAT}: enter 1 to {what}.")
}

/// What is worth knowing before a macro plays. `step` is the number of the step it is about.
pub fn issue(issue: &Issue, step: &str, more: usize) -> String {
    let text = match issue.kind {
        IssueKind::EmptyBlock => format!("The block at step {step} is empty."),
        IssueKind::InputStillHeld => {
            format!("The macro never releases what step {step} holds. Precisio does it at the end of each pass.")
        }
        IssueKind::UnreachableAfterForever => {
            format!("Step {step} never runs, because a Repeat before it goes on until stopped.")
        }
        IssueKind::ZeroDurationLoop => {
            "Without a Wait, repeating this until stopped sends input as fast as possible.".to_string()
        }
    };
    if more == 0 { text } else { format!("{text} (+{} more)", group(more as i64)) }
}

pub fn step_number(number: usize) -> String {
    format!("step {}", group(number as i64))
}

pub fn steps_selected(steps: usize) -> String {
    format!("{} selected", count(steps as i64, "step", "steps"))
}

pub fn steps_inside(steps: &str) -> String {
    format!("{steps} inside")
}

pub fn speed(speed: f64) -> String {
    if speed == 1.0 { AS_RECORDED.to_string() } else { format!("{speed}x") }
}

/// "Pass 2 of 5 · 00:00:08"
pub fn pass(pass: u32, of: Option<u32>, time: &str, limit: Option<&str>) -> String {
    let pass = group(pass.into());
    match (of, limit) {
        (Some(of), _) => format!("Pass {pass} of {} · {time}", group(of.into())),
        (None, Some(limit)) => format!("Pass {pass} · {time} of {limit}"),
        (None, None) => format!("Pass {pass} · {time}"),
    }
}

/// "steps · 00:00:08", below the number.
pub fn recorded(steps: usize, time: &str) -> String {
    format!("{} · {time}", if steps == 1 { "step" } else { "steps" })
}

pub fn press_to_stop(hotkey: Option<&str>) -> String {
    format!("Press {} to stop", hotkey.unwrap_or("the red button"))
}

pub fn recording_full(steps: usize) -> String {
    format!("Recording stopped at {} steps, the most one recording can hold.", group(steps as i64))
}

/// `place` is where in the file the mistake is, or empty.
pub fn open_failed_invalid(place: &str) -> String {
    let text = "This file isn’t a valid Precisio macro.";
    if place.is_empty() { text.to_string() } else { format!("{text} The mistake is at {place}.") }
}

pub fn changes_not_saved(name: &str) -> String {
    format!("Changes to {name} haven’t been saved.")
}

/// What Windows says went wrong, without the number that Rust puts behind it.
pub fn reason(error: &std::io::Error) -> String {
    let text = error.to_string();
    match text.rfind(" (os error ") {
        Some(end) => text[..end].to_string(),
        None => text,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_reason_leaves_out_the_number_of_the_error() {
        const ACCESS_DENIED: i32 = 5;
        let text = reason(&std::io::Error::from_raw_os_error(ACCESS_DENIED));
        assert!(!text.is_empty() && !text.contains("(os error"), "{text}");
        assert_eq!(reason(&std::io::Error::other("The thread is gone.")), "The thread is gone.");
    }
}
