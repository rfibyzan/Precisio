//! The window's part in the Macro tab: playing, recording, files, and the commands of the editor.

use precisio_core::hotkeys::{HotkeyAction, Hotkeys};
use precisio_core::input::Key;
use precisio_core::macros::{EditorCommand, MacroDocument, MacroEditor, Modifiers, Step, StepKind, Toward};
use precisio_core::recording::{MacroRecorder, RecordingCut};
use precisio_core::settings::Tab;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::{VK_CONTROL, VK_SHIFT};
use windows_sys::Win32::UI::WindowsAndMessaging::{MB_ICONWARNING, MSG, WM_KEYDOWN, WM_SYSKEYDOWN};

use super::{App, Picking, RUN_ENDED};
use crate::action::{Action, StepAction};
use crate::macro_files::{self, Unsaved};
use crate::session::{MacroRun, Recording};
use crate::step_list::{self, is_foldable};
use crate::strings;
use crate::ui::menu::{self, Entry, Place};
use crate::ui::{Sign, win};

/// Set in a key message for a key that is held and repeats.
const REPEATS: isize = 1 << 30;
const ALT_IS_DOWN: isize = 1 << 29;

impl App {
    pub(super) fn is_macro_tab(&self) -> bool {
        self.settings.borrow().tab == Tab::Macro && !self.settings_page.is_open()
    }

    pub(super) fn run_macro_action(&self, action: Action) {
        match action {
            Action::NewMacro => {
                if self.may_drop_macro() {
                    self.set_document(MacroDocument::new());
                }
            }
            Action::OpenMacro => self.open_macro(),
            Action::SaveMacro => {
                self.save_macro();
            }
            Action::Record => self.record_or_stop(RecordingCut::LastPress),
            Action::AddStep => self.add_step(),
            Action::Play => self.play_or_stop(),
            Action::Speed => self.page.choose_speed(),
            Action::PlayRepeat => {
                self.clear_message();
                self.page.choose_repeat();
                self.repaint_status(); // How it repeats decides what there is to warn about.
            }
            Action::Step(action) => self.run_step_action(action),
            _ => {}
        }
    }

    fn run_step_action(&self, action: StepAction) {
        match action {
            StepAction::Duplicate => self.run_editor_command(EditorCommand::Duplicate),
            StepAction::Delete => self.run_editor_command(EditorCommand::Delete),
            StepAction::Close => self.close_step(),
            StepAction::Pick => self.pick(Picking::ForStep),
            StepAction::GroupInRepeat => self.group(StepKind::Repeat),
            StepAction::GroupInHold => self.group(StepKind::HoldWhile),
            StepAction::ListKeys => {
                let hotkeys = self.hotkeys.hotkeys();
                let in_use = HotkeyAction::ALL.iter().filter_map(|&action| hotkeys.get(action));
                let keys: Vec<Key> = in_use.map(|chord| Hotkeys::registration(&chord).0).collect();
                self.after_step_change(self.page.panel.choose_key(&keys));
            }
            _ => self.after_step_change(self.page.panel.choose(action)),
        }
    }

    // ----- Editing

    /// After the settings of a step went into the macro, if they did.
    pub(super) fn after_step_change(&self, changed: bool) {
        if changed {
            self.macro_edited();
        }
    }

    fn macro_edited(&self) {
        self.message.replace(None);
        self.page.edited();
        self.repaint_status(); // The warnings about the macro show there.
    }

    /// Runs a command of the editor. One that cannot run beeps.
    fn edit(&self, command: impl FnOnce(&mut MacroEditor) -> bool) -> bool {
        let changed = command(&mut self.page.document.borrow_mut().editor);
        if changed {
            self.macro_edited();
        } else {
            win::beep();
        }

        changed
    }

    /// Puts what is being typed for a step into the macro. A value that is wrong stays marked.
    pub(super) fn apply_typed(&self) {
        self.after_step_change(self.page.commit_focused());
    }

    /// Runs the editor shortcut that a key message stands for, if it is one.
    pub(super) fn takes_shortcut(&self, message: &MSG) -> bool {
        let is_key = matches!(message.message, WM_KEYDOWN | WM_SYSKEYDOWN);
        if !is_key || !self.is_macro_tab() || self.recording.borrow().is_some() || self.page.list.is_dragging() {
            return false;
        }

        let modifiers = Modifiers {
            ctrl: win::is_down(VK_CONTROL),
            shift: win::is_down(VK_SHIFT),
            alt: message.message == WM_SYSKEYDOWN && message.lParam & ALT_IS_DOWN != 0,
        };
        let key = Key(message.wParam as u16);
        let Some(command) = EditorCommand::of(key, modifiers, self.page.shortcut_focus()) else { return false };
        // Save and Duplicate are about what was just typed, too.
        self.apply_typed();
        let opens_something = matches!(command, EditorCommand::Save | EditorCommand::AddStep | EditorCommand::Group);
        if message.lParam & REPEATS == 0 || !opens_something {
            self.run_editor_command(command);
        }

        true
    }

    fn run_editor_command(&self, command: EditorCommand) {
        match command {
            EditorCommand::AddStep => self.add_step(),
            EditorCommand::Save => {
                if self.page.can_save() {
                    self.save_macro();
                }
            }
            EditorCommand::Group => self.choose_group(),
            EditorCommand::Delete => drop(self.edit(MacroEditor::delete)),
            EditorCommand::Duplicate => drop(self.edit(MacroEditor::duplicate)),
            EditorCommand::MoveUp => drop(self.edit(|editor| editor.shift(Toward::Up))),
            EditorCommand::MoveDown => drop(self.edit(|editor| editor.shift(Toward::Down))),
            EditorCommand::Undo => drop(self.edit(MacroEditor::undo)),
            EditorCommand::Redo => drop(self.edit(MacroEditor::redo)),
            EditorCommand::Ungroup => drop(self.edit(MacroEditor::unwrap_block)),
        }
    }

    fn add_step(&self) {
        if self.is_running() {
            return;
        }

        let entry = |&kind: &StepKind| {
            let entry = Entry::new(strings::step_kind(kind)).sign(Sign::of(kind));
            entry.line_above(kind == StepKind::Repeat)
        };
        let picked = menu::open(self.page.add_place(), StepKind::ALL.iter().map(entry).collect(), None);
        if let Some(i) = picked {
            let step = StepKind::ALL[i].new_step(win::cursor());
            if !self.edit(|editor| editor.add(vec![step])) {
                self.show_message(strings::TOO_DEEP.to_string(), false);
            }

            // The keyboard goes on with the new step.
            self.page.focus_list();
        }
    }

    /// Asks which block to put the selected steps in.
    fn choose_group(&self) {
        let Some(place) = self.page.list.below_active() else { return win::beep() };
        let kinds = [StepKind::Repeat, StepKind::HoldWhile];
        let entries = kinds.map(|kind| Entry::new(strings::step_kind(kind)).sign(Sign::of(kind)));
        if let Some(i) = menu::open(Place::At(place), entries.into(), None) {
            self.group(kinds[i]);
        }
    }

    fn group(&self, kind: StepKind) {
        if let Step::Block(block) = kind.new_step(win::cursor())
            && !self.edit(|editor| editor.wrap(block.kind))
        {
            self.show_message(strings::TOO_DEEP.to_string(), false);
        }

        self.page.focus_list();
    }

    /// Puts the settings of the selected step away.
    fn close_step(&self) {
        self.page.document.borrow_mut().editor.clear_selection();
        self.page.list.refresh();
        self.page.selected();
        self.page.focus_list();
    }

    /// Esc: first gives up waiting for a key, then closes the settings of the step.
    pub(super) fn press_escape(&self) {
        if !self.is_macro_tab() || self.recording.borrow().is_some() {
            return;
        }

        if self.page.panel.is_listening() {
            self.page.panel.stop_listening();
        } else {
            self.apply_typed();
            self.close_step();
        }
    }

    pub(super) fn list_told(&self, notification: u32) {
        match notification {
            step_list::SELECTED => {
                self.clear_message();
                self.page.selected();
            }
            step_list::EDITED => self.macro_edited(),
            step_list::MENU => self.open_row_menu(),
            _ => {}
        }
    }

    /// The menu of a right click: what can be done with the selected steps.
    fn open_row_menu(&self) {
        let (active, folds, is_folded, can_unwrap) = {
            let document = self.page.document.borrow();
            let editor = &document.editor;
            let Some(rows) = editor.selected_rows() else { return };
            let row = &editor.rows()[rows.active];
            (rows.active, is_foldable(row, editor.step(row)), row.is_folded, editor.can_unwrap())
        };
        let (fold, key) = if is_folded { (strings::UNFOLD, "→") } else { (strings::FOLD, "←") };
        let entries = vec![
            Entry::new(strings::GROUP_IN_REPEAT).shortcut("Ctrl+G"),
            Entry::new(strings::GROUP_IN_HOLD),
            Entry::new(strings::UNGROUP).shortcut("Ctrl+Shift+G").enabled(can_unwrap),
            Entry::new(fold).shortcut(key).enabled(folds).line_above(true),
            Entry::new(strings::DUPLICATE).shortcut("Ctrl+D").line_above(true),
            Entry::new(strings::DELETE).shortcut("Del"),
        ];
        match menu::open(Place::At(self.page.list.menu_place()), entries, None) {
            Some(0) => self.group(StepKind::Repeat),
            Some(1) => self.group(StepKind::HoldWhile),
            Some(2) => self.run_editor_command(EditorCommand::Ungroup),
            Some(3) => self.page.list.toggle_fold(active),
            Some(4) => self.run_editor_command(EditorCommand::Duplicate),
            Some(5) => self.run_editor_command(EditorCommand::Delete),
            _ => {}
        }
    }

    // ----- Playing

    pub(super) fn play_or_stop(&self) {
        if let Some(run) = &*self.playing.borrow() {
            run.stop();
            return;
        }

        if self.is_running() {
            return;
        }

        self.apply_typed();
        if !self.page.has_steps() {
            return;
        }

        self.go_to_tab(Tab::Macro);
        let options = match self.page.read_playback() {
            Ok(options) => options,
            Err(mistake) => return self.show_message(mistake, true),
        };
        let steps = self.page.document.borrow().editor.steps().clone();
        match MacroRun::start(steps, options, self.window, RUN_ENDED) {
            Ok(run) => {
                self.playing.replace(Some(run));
                self.run_began(true);
            }
            Err(error) => self.tell(strings::PLAY_FAILED, &strings::reason(&error)),
        }
    }

    // ----- Recording

    /// `cut` is what to leave out at the end: the press of Precisio's own button that stops it.
    pub(super) fn record_or_stop(&self, cut: RecordingCut) {
        if self.recording.borrow().is_some() {
            self.stop_recording(cut);
            return;
        }

        if self.is_running() {
            return;
        }

        self.apply_typed();
        self.go_to_tab(Tab::Macro);
        if self.keyboard.is_none() {
            self.tell(strings::RECORDING_FAILED, strings::NO_KEYBOARD);
            return;
        }

        match Recording::start(&self.keys) {
            Ok(recording) => {
                self.recording.replace(Some(recording));
                // Nothing is sent, so there is nothing to stop in an emergency, and Esc is worth recording.
                self.run_began(false);
            }
            Err(error) => self.tell(strings::RECORDING_FAILED, &strings::reason(&error)),
        }
    }

    /// Ends the recording and puts its steps after the selected ones, or at the end.
    pub(super) fn stop_recording(&self, cut: RecordingCut) {
        let Some(recording) = self.recording.take() else { return };
        let is_full = recording.is_full();
        let steps = recording.finish(cut);
        self.stop_timer();
        self.show_running();
        if steps.is_empty() {
            self.show_message(strings::RECORDING_EMPTY.to_string(), false);
            return;
        }

        self.edit(|editor| editor.add(steps));
        if is_full {
            self.show_message(strings::recording_full(MacroRecorder::MAX_STEPS), false);
        }
    }

    /// Takes in what was recorded since the last time.
    pub(super) fn follow_recording(&self) {
        let is_full = self.recording.borrow().as_ref().is_some_and(|recording| {
            recording.collect();
            recording.is_full()
        });
        if is_full {
            self.stop_recording(RecordingCut::None);
        } else {
            self.page.repaint_recording();
        }
    }

    // ----- Files

    fn set_document(&self, document: MacroDocument) {
        self.page.document.replace(document);
        self.last_play.set(None);
        self.message.replace(None);
        self.page.document_replaced();
        self.page.focus_list();
        self.repaint_status();
    }

    /// Asks about changes that are not saved. `false` keeps the macro open.
    pub(super) fn may_drop_macro(&self) -> bool {
        let name = {
            let document = self.page.document.borrow();
            if !document.is_dirty() {
                return true;
            }

            document.name().unwrap_or_else(|| strings::UNTITLED.to_string())
        };
        match self.modal(|| macro_files::ask_unsaved(self.window, &name)) {
            Unsaved::Save => self.save_macro(),
            Unsaved::Discard => true,
            Unsaved::Cancel => false,
        }
    }

    /// A file that cannot be opened leaves the macro as it was.
    fn open_macro(&self) {
        if !self.may_drop_macro() {
            return;
        }

        let Some(path) = self.modal(|| macro_files::ask_open(self.window)) else { return };
        match macro_files::read(&path) {
            Ok(steps) => self.set_document(MacroDocument::opened(path, steps)),
            Err(problem) => self.tell(strings::OPEN_FAILED, &problem),
        }
    }

    /// Gives back whether the macro is in its file now.
    fn save_macro(&self) -> bool {
        let (known, name, steps) = {
            let document = self.page.document.borrow();
            let name = document.name().unwrap_or_else(|| strings::UNTITLED.to_string());
            (document.path().map(|path| path.to_path_buf()), name, document.editor.steps().clone())
        };
        let path = known.or_else(|| self.modal(|| macro_files::ask_save(self.window, &name)));
        let Some(path) = path else { return false };
        if let Err(error) = macro_files::write(&path, &steps) {
            self.tell(strings::SAVE_FAILED, &strings::reason(&error));
            return false;
        }

        self.page.document.borrow_mut().saved_as(path);
        self.page.saved();
        true
    }

    // ----- Dialogs

    /// Runs a dialog of Windows. It hands out messages itself, so hotkeys wait until it is closed.
    pub(super) fn modal<T>(&self, dialog: impl FnOnce() -> T) -> T {
        self.dialogs.set(self.dialogs.get() + 1);
        let answer = dialog();
        self.dialogs.set(self.dialogs.get() - 1);
        answer
    }

    pub(super) fn tell(&self, title: &str, text: &str) {
        self.reveal(false);
        self.modal(|| win::message_box(self.window, title, text, MB_ICONWARNING));
    }
}
