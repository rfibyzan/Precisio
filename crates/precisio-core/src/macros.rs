//! Macros: a list of steps, recorded or put together by hand, and everything that is done with it.

mod analyzer;
mod card;
mod document;
mod edit;
mod editor;
pub mod file;
mod playback;
mod player;
mod rows;
mod shortcuts;
mod step;
mod step_form;

pub use analyzer::{Issue, IssueKind, analyze, count_steps, display_number, total_duration};
pub use card::{CardText, held_input, repeat_time, sentence, step_count, summary};
pub use document::MacroDocument;
pub use editor::{MacroEditor, SelectedRows, Toward};
pub use playback::{PlaybackError, PlaybackField, PlaybackForm, PlaybackOptions, Repeat, RepeatChoice};
pub use player::{PlaybackPosition, PlaybackStatus, play};
pub use rows::{MoveRun, StepRow};
pub use shortcuts::{EditorCommand, Modifiers, ShortcutFocus};
pub use step::{Block, BlockKind, HoldTarget, KeyAction, MAX_DEPTH, Step, StepPath, View};
pub use step_form::{
    ClickChoice, DurationUnit, HoldChoice, KeyChoice, StepError, StepField, StepForm, StepKind, StepMistake,
};

#[cfg(test)]
pub(crate) mod builders;
