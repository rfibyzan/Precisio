use precisio_core::clicking::{AutoClickerField, PositionMode, RepeatMode};
use precisio_core::hotkeys::HotkeyAction;
use precisio_core::input::{ClickType, MouseButton, ScrollDirection};
use precisio_core::macros::{HoldChoice, KeyChoice, PlaybackField, StepField};
use precisio_core::settings::{Tab, Theme};

/// What a button does.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Action {
    ShowTab(Tab),
    /// Opens Settings, or leaves them as Cancel does.
    Settings,
    InSettings(SettingsAction),
    Pin,
    Minimize,
    Close,

    StartStop,
    ClickWith(MouseButton),
    ClickType(ClickType),
    ClickRepeat(RepeatMode),
    ClickPosition(PositionMode),
    PickClickPosition,

    NewMacro,
    OpenMacro,
    SaveMacro,
    Record,
    AddStep,
    Play,
    /// Opens the menu of speeds.
    Speed,
    /// Opens the menu of how often to play.
    PlayRepeat,
    Step(StepAction),
}

/// What a button in Settings does.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SettingsAction {
    ClearHotkey(HotkeyAction),
    Theme(Theme),
    AlwaysOnTop,
    MinimizeToTray,
    RestoreDefaults,
    Cancel,
    Save,
}

/// What a button in the settings of a step does.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StepAction {
    Duplicate,
    Delete,
    Close,
    /// These four choose at once.
    Hold(HoldChoice),
    Direction(ScrollDirection),
    Button(MouseButton),
    KeyAction(KeyChoice),
    /// These open a menu of choices.
    ListKeys,
    ListKeyActions,
    ListClickActions,
    ListUnits,
    ListPositions,
    ListRepeats,
    Pick,
    GroupInRepeat,
    GroupInHold,
}

/// What is typed into a field.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum FieldRole {
    Clicker(AutoClickerField),
    Step(StepField),
    Playback(PlaybackField),
}
