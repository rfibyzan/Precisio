//! The Macro tab: the open macro and its steps on the left, the selected step and playback on the right.

use std::cell::{Cell, RefCell};
use std::rc::Rc;

use precisio_core::input::KeyChord;
use precisio_core::macros::{
    MacroDocument, PlaybackError, PlaybackField, PlaybackForm, PlaybackOptions, Repeat, RepeatChoice, ShortcutFocus,
    StepPath, analyze, display_number, summary,
};
use precisio_core::text;
use precisio_core::time::Time;
use windows_sys::Win32::UI::WindowsAndMessaging::{ES_AUTOHSCROLL, ES_NUMBER};

use crate::action::{Action, FieldRole};
use crate::session::{MacroRun, Recording};
use crate::step_list::{Document, StepList};
use crate::step_panel::StepPanel;
use crate::strings;
use crate::ui::menu::{self, Entry, Place};
use crate::ui::{Align, Button, Canvas, Field, FieldLook, Icon, Look, Rect, Surface, Type, Ui, ui, win};

const LEFT: f32 = 24.0;
const WIDTH: f32 = 404.0;
const RIGHT: f32 = 476.0;
const RIGHT_WIDTH: f32 = 260.0;
/// Where the bar with Record, Add step and Play begins, and where it ends.
const FOOT: f32 = 424.0;
const FOOT_END: f32 = 496.0;
const PANE: f32 = 452.0;
/// The name of the macro, for its tooltip.
const NAME_TIP: usize = 1;

/// What the page is busy with.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Busy {
    /// Nothing, or something of another page.
    No,
    Playing,
    Recording,
}

/// The hotkeys that the page shows on its buttons.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct RunKeys {
    pub record: Option<KeyChord>,
    pub play: Option<KeyChord>,
}

pub struct MacroPage {
    pub document: Document,
    pub list: &'static StepList,
    pub panel: StepPanel,
    /// New, Open and Save.
    files: [&'static Button; 3],
    record: &'static Button,
    add: &'static Button,
    play: &'static Button,
    speed: &'static Button,
    count: &'static Field,
    minutes: &'static Field,
    repeat: &'static Button,
    playback: RefCell<PlaybackForm>,
    keys: Cell<RunKeys>,
    busy: Cell<Busy>,
    visible: Cell<bool>,
    /// The name as it fits, and where "unsaved" goes after it.
    name: RefCell<String>,
    name_end: Cell<f32>,
    summary: RefCell<String>,
    warning: RefCell<Option<String>>,
}

impl MacroPage {
    /// Makes the controls in the order of Tab: the left side from top to bottom, then the right side.
    pub fn new(ui: &Ui, playback: &PlaybackForm, keys: RunKeys) -> MacroPage {
        let document: Document = Rc::new(RefCell::new(MacroDocument::new()));
        let button = |action, look, surface, text| ui.button(action, look, Rect::default(), surface, text);
        let plain = |icon| Look::Plain { icon: Some(icon), key: None };
        let files = [
            (Action::NewMacro, Icon::NewFile, strings::NEW),
            (Action::OpenMacro, Icon::Folder, strings::OPEN),
            (Action::SaveMacro, Icon::Save, strings::SAVE),
        ]
        .map(|(action, icon, name)| button(action, plain(icon), Surface::Page, name));
        let list = StepList::new(ui, document.clone());
        let record = button(Action::Record, plain(Icon::Record), Surface::Pane, strings::RECORD);
        let add = button(Action::AddStep, plain(Icon::Plus), Surface::Pane, strings::ADD_STEP);
        let play = button(Action::Play, play_look(None, false), Surface::Pane, strings::PLAY);
        let panel = StepPanel::new(ui, document.clone());

        let speed = button(Action::Speed, Look::Select, Surface::Pane, "");
        speed.set_rect(Rect::new(548.0, 396.0, 188.0, 36.0));
        let number = |part, name, limit| {
            let rect = Rect::new(548.0, 440.0, 84.0, 36.0);
            let look = FieldLook::Box { prefix: "", unit: "" };
            ui.field(FieldRole::Playback(part), look, name, rect, Surface::Pane, ES_AUTOHSCROLL | ES_NUMBER, limit)
        };
        let count = number(PlaybackField::RepeatCount, strings::REPEAT_COUNT, 7);
        let minutes = number(PlaybackField::DurationMinutes, strings::REPEAT_MINUTES, 5);
        count.set_text(&playback.repeat_count);
        minutes.set_text(&playback.duration_minutes);
        let repeat = button(Action::PlayRepeat, Look::Select, Surface::Pane, "");

        let page = MacroPage {
            document,
            list,
            panel,
            files,
            record,
            add,
            play,
            speed,
            count,
            minutes,
            repeat,
            playback: RefCell::new(playback.clone()),
            keys: Cell::new(keys),
            busy: Cell::new(Busy::No),
            visible: Cell::new(false),
            name: RefCell::default(),
            name_end: Cell::new(0.0),
            summary: RefCell::default(),
            warning: RefCell::new(None),
        };
        page.show_playback();
        page
    }

    // ----- Following the macro

    /// After another macro was opened, or a new one begun.
    pub fn document_replaced(&self) {
        self.list.rewind();
        self.edited();
    }

    /// After the steps changed, or the macro was saved.
    pub fn edited(&self) {
        self.list.refresh();
        self.describe();
        self.selected();
    }

    /// After the macro was written to its file.
    pub fn saved(&self) {
        self.describe();
        self.arrange();
    }

    /// After another step was selected.
    pub fn selected(&self) {
        self.panel.refresh();
        self.arrange();
        self.rescue_focus();
    }

    /// Works out what the page says about the macro as a whole.
    fn describe(&self) {
        {
            let document = self.document.borrow();
            let steps = document.editor.steps();
            self.summary.replace(summary(steps));
            let repeat = match self.playback.borrow().repeat {
                RepeatChoice::Count => Repeat::Times(1),
                RepeatChoice::UntilStopped => Repeat::UntilStopped,
                RepeatChoice::ForDuration => Repeat::For(Time::from_secs(60)),
            };
            let issues = analyze(steps, repeat);
            self.warning.replace(issues.first().map(|issue| {
                let number = display_number(steps, issue.path).unwrap_or_default();
                strings::issue(issue, &text::group(number as i64), issues.len() - 1)
            }));
        }
        self.fit_name();
    }

    /// Cuts the name where it has no room, and lets a tooltip say the whole of it.
    fn fit_name(&self) {
        let (name, is_dirty) = {
            let document = self.document.borrow();
            (document.name().unwrap_or_else(|| strings::UNTITLED.to_string()), document.is_dirty())
        };
        let (end, is_cut) = ui().measure(|c| {
            let after = if is_dirty { c.width(strings::UNSAVED, Type::SMALL) + 10.0 } else { 0.0 };
            let (width, room) = (c.width(&name, Type::NAME), WIDTH - after);
            (LEFT + width.min(room), width > room)
        });
        let row = Rect::new(LEFT, 56.0, end - LEFT, 30.0);
        ui().set_area_tooltip(NAME_TIP, row, if is_cut && self.visible.get() { &name } else { "" });
        self.name.replace(name);
        self.name_end.set(end);
        ui().repaint(Rect::new(0.0, 49.0, PANE, 75.0));
    }

    /// What is worth knowing before the macro is played.
    pub fn warning(&self) -> Option<String> {
        self.warning.borrow().clone().filter(|_| self.busy.get() == Busy::No)
    }

    pub fn has_steps(&self) -> bool {
        !self.document.borrow().editor.steps().is_empty()
    }

    // ----- What shows

    pub fn show(&self, visible: bool) {
        self.visible.set(visible);
        self.arrange();
        self.fit_name();
    }

    pub fn place(&self) {
        self.list.place();
        self.list.refresh();
        self.arrange();
        self.fit_name();
    }

    pub fn set_keys(&self, keys: RunKeys) {
        self.keys.set(keys);
        self.arrange();
    }

    /// Whether there is something to write to a file.
    pub fn can_save(&self) -> bool {
        let document = self.document.borrow();
        let is_new = document.path().is_none() && !document.editor.steps().is_empty();
        self.busy.get() == Busy::No && (document.is_dirty() || is_new)
    }

    /// Follows the start and the end of playing or recording.
    pub fn set_busy(&self, busy: Busy) {
        if busy != Busy::Playing {
            self.list.set_playing(None);
        }

        self.busy.set(busy);
        self.arrange();
        self.rescue_focus();
        ui().repaint_all();
    }

    /// Shows the controls that go with the macro and with what is going on, where they belong.
    fn arrange(&self) {
        let visible = self.visible.get();
        let busy = self.busy.get();
        let (idle, recording) = (busy == Busy::No, busy == Busy::Recording);
        let (has_steps, can_save) = (self.has_steps(), self.can_save());
        let has_selection = self.document.borrow().editor.selected_rows().is_some();

        let mut right = LEFT + WIDTH;
        for button in self.files.iter().rev() {
            let width = ui().measure(|c| c.width(&win::text_of(button.hwnd), Type::BODY)).ceil() + 46.0;
            button.set_rect(Rect::new(right - width, 86.0, width, 32.0));
            right -= width + 8.0;
            button.show(visible);
            button.enable(idle && (button.action != Action::SaveMacro || can_save));
        }

        self.list.show(visible && !recording);

        let keys = self.keys.get();
        let row = |x: f32, width: f32| Rect::new(x, FOOT + 16.0, width, 40.0);
        let mut x = LEFT;
        if recording {
            self.record.set_look(Look::Run { icon: Icon::Stop, key: keys.record, stop: true });
            self.record.set_text(strings::STOP_RECORDING);
            self.record.set_rect(row(LEFT, WIDTH));
        } else {
            let (name, width) = if has_selection { (strings::RECORD_HERE, 162.0) } else { (strings::RECORD, 132.0) };
            // The label is as strong as that of Play, also without a hotkey.
            self.record.set_look(Look::Plain { icon: Some(Icon::Record), key: keys.record });
            self.record.set_text(name);
            self.record.set_rect(row(x, width));
            x += width + 8.0;
            self.add.set_rect(row(x, 116.0));
            x += 124.0;
            self.play.set_rect(row(x, LEFT + WIDTH - x));
        }

        let playing = busy == Busy::Playing;
        self.play.set_look(play_look(keys.play.filter(|_| has_steps), playing));
        self.play.set_text(if playing { strings::STOP } else { strings::PLAY });
        self.record.show(visible);
        self.record.enable(!playing);
        self.add.show(visible && !recording);
        self.add.enable(idle);
        self.play.show(visible && !recording);
        self.play.enable(playing || has_steps);

        self.panel.show(visible && !recording);
        self.arrange_playback();
        ui().repaint(Rect::new(0.0, FOOT, PANE, FOOT_END - FOOT));
        ui().repaint(Rect::new(PANE + 1.0, 49.0, 306.0, 304.0));
    }

    fn arrange_playback(&self) {
        let visible = self.visible.get();
        let idle = self.busy.get() == Busy::No;
        let repeat = self.playback.borrow().repeat;
        self.speed.show(visible);
        self.speed.enable(idle);
        for (field, choice) in [(self.count, RepeatChoice::Count), (self.minutes, RepeatChoice::ForDuration)] {
            field.show(visible && repeat == choice);
            if win::is_enabled(field.edit) != idle {
                win::enable(field.edit, idle);
                field.repaint();
            }

            if repeat != choice {
                field.set_error("");
            }
        }

        let has_number = repeat != RepeatChoice::UntilStopped;
        let left = if has_number { 640.0 } else { 548.0 };
        self.repeat.set_rect(Rect::new(left, 440.0, RIGHT + RIGHT_WIDTH - left, 36.0));
        self.repeat.show(visible);
        self.repeat.enable(idle);
        ui().repaint(Rect::new(PANE + 1.0, 353.0, 306.0, FOOT_END - 353.0));
    }

    /// Gives the focus to the list when the control that had it is gone. Not while another program has it.
    pub fn rescue_focus(&self) {
        let focus = win::focused();
        let is_lost = focus == ui().window || !win::is_visible(focus) || !win::is_enabled(focus);
        if self.visible.get() && ui().is_active() && is_lost && !menu::is_open() {
            self.focus_list();
        }
    }

    /// Goes to the list, or to the button that stands in its place.
    pub fn focus_list(&self) {
        let recording = self.busy.get() == Busy::Recording;
        win::focus(if recording { self.record.hwnd } else { self.list.hwnd });
    }

    // ----- Playback settings

    pub fn playback(&self) -> PlaybackForm {
        self.playback.borrow().clone()
    }

    fn show_playback(&self) {
        let form = self.playback.borrow().clone();
        let speed = strings::speed(form.speed);
        self.speed.set_text_and_name(&speed, &strings::choice(strings::SPEED, &speed));
        let number = if form.repeat == RepeatChoice::ForDuration { &form.duration_minutes } else { &form.repeat_count };
        let repeat = strings::repeat_choice(form.repeat, number);
        self.repeat.set_text_and_name(repeat, &strings::choice(strings::REPEAT, repeat));
    }

    pub fn choose_speed(&self) {
        let current = self.playback.borrow().speed;
        let speeds = PlaybackForm::SPEED_PRESETS;
        let entries = speeds.iter().map(|&speed| Entry::new(strings::speed(speed)).checked(speed == current));
        let at = speeds.iter().position(|&speed| speed == current);
        if let Some(i) = menu::open(Place::Above(self.speed.rect()), entries.collect(), at) {
            self.playback.borrow_mut().speed = speeds[i];
            self.show_playback();
        }
    }

    pub fn choose_repeat(&self) {
        let form = self.playback();
        let choices = [
            (RepeatChoice::Count, &form.repeat_count),
            (RepeatChoice::ForDuration, &form.duration_minutes),
            (RepeatChoice::UntilStopped, &form.repeat_count),
        ];
        let entries = choices.iter().map(|(choice, number)| {
            Entry::new(strings::repeat_choice(*choice, number)).checked(*choice == form.repeat)
        });
        let at = choices.iter().position(|(choice, _)| *choice == form.repeat);
        let Some(i) = menu::open(Place::Above(self.repeat.rect()), entries.collect(), at) else { return };
        let repeat = choices[i].0;
        self.playback.borrow_mut().repeat = repeat;
        self.show_playback();
        self.arrange_playback();
        self.describe();
        match repeat {
            RepeatChoice::Count => win::focus(self.count.edit),
            RepeatChoice::ForDuration => win::focus(self.minutes.edit),
            RepeatChoice::UntilStopped => {}
        }
    }

    pub fn playback_typed(&self, part: PlaybackField) {
        {
            let mut form = self.playback.borrow_mut();
            match part {
                PlaybackField::RepeatCount => form.repeat_count = self.count.text(),
                PlaybackField::DurationMinutes => form.duration_minutes = self.minutes.text(),
            }
        }
        self.playback_field(part).set_error("");
        self.show_playback();
    }

    fn playback_field(&self, part: PlaybackField) -> &'static Field {
        match part {
            PlaybackField::RepeatCount => self.count,
            PlaybackField::DurationMinutes => self.minutes,
        }
    }

    /// How to play, or what is wrong, after marking the field and going to it.
    pub fn read_playback(&self) -> Result<PlaybackOptions, String> {
        let result = self.playback.borrow().parse();
        result.map_err(|error| {
            let (part, text) = match error {
                PlaybackError::NotAWholeNumber(part) => (part, strings::enter_a_whole_number(strings::REPEAT)),
                PlaybackError::OutOfRange(part) => {
                    (part, strings::repeat_out_of_range(part == PlaybackField::DurationMinutes))
                }
            };
            let field = self.playback_field(part);
            field.set_error(&text);
            win::focus(field.edit);
            text
        })
    }

    // ----- The keyboard

    /// What has the focus, for the shortcuts of the editor.
    pub fn shortcut_focus(&self) -> ShortcutFocus {
        if self.panel.is_listening() {
            ShortcutFocus::KeyCapture
        } else if ui().field_with(win::focused()).is_some() {
            ShortcutFocus::TextField
        } else {
            ShortcutFocus::Other
        }
    }

    /// Puts what is being typed for a step into the macro. Gives back whether that changed it.
    pub fn commit_focused(&self) -> bool {
        let is_step = |field: &'static Field| matches!(field.role, FieldRole::Step(_));
        ui().field_with(win::focused()).is_some_and(is_step) && self.panel.commit()
    }

    pub fn add_place(&self) -> Place {
        Place::Above(self.add.rect())
    }

    // ----- While something goes on

    pub fn follow_playing(&self, run: &MacroRun) {
        // The steps on the list may be others by now.
        let is_current = std::sync::Arc::ptr_eq(&run.steps, self.document.borrow().editor.steps());
        let path: Option<StepPath> = run.position().filter(|_| is_current).map(|position| position.path);
        self.list.set_playing(path);
    }

    pub fn repaint_recording(&self) {
        ui().repaint(Rect::new(LEFT, 210.0, WIDTH, 96.0));
    }

    // ----- Drawing

    pub fn draw(&self, c: &Canvas, recording: Option<&Recording>) {
        let p = &ui().palette();
        let end = self.name_end.get();
        c.text(&self.name.borrow(), Rect::new(LEFT, 57.0, end - LEFT, 30.0), Type::NAME, p.ink, Align::Left);
        if self.document.borrow().is_dirty() {
            c.text_at(strings::UNSAVED, end + 10.0, 73.0, Type::SMALL, p.muted);
        }

        let room = self.files[0].rect().x - 8.0 - LEFT;
        c.text(&self.summary.borrow(), Rect::new(LEFT, 90.0, room, 24.0), Type::SMALL, p.muted, Align::Left);
        c.fill(Rect::new(0.0, FOOT, PANE, FOOT_END - FOOT), p.pane);
        c.horizontal_line(0.0, FOOT, PANE, p.line);
        match recording {
            Some(recording) => self.draw_recording(c, recording),
            None => self.panel.draw(c),
        }

        if recording.is_some() || self.document.borrow().editor.selected_rows().is_none() {
            let key = self.keys.get().record.map(|key| key.to_string());
            let [first, second] = match recording {
                Some(_) => [strings::press_to_stop(key.as_deref()), strings::RECORDING_PANE_HELP.to_string()],
                None => strings::CHOOSE_STEP.map(str::to_string),
            };
            let line = |y: f32| Rect::new(PANE + 8.0, y - 12.0, 292.0, 24.0);
            c.text(&first, line(184.0), Type::STRONG, p.ink, Align::Center);
            c.text(&second, line(206.0), Type::BODY, p.muted, Align::Center);
        }

        self.draw_playback(c);
    }

    fn draw_recording(&self, c: &Canvas, recording: &Recording) {
        let p = ui().palette();
        let middle = LEFT + WIDTH / 2.0;
        let width = c.width(strings::RECORDING, Type::HEADING);
        let left = middle - (width + 20.0) / 2.0;
        c.circle(left + 6.0, 196.0, 6.0, p.red);
        c.text_at(strings::RECORDING, left + 20.0, 196.0, Type::HEADING, p.ink);
        let line = |y: f32, h: f32| Rect::new(LEFT, y - h / 2.0, WIDTH, h);
        let steps = recording.step_count();
        c.text(&text::group(steps as i64), line(246.0, 64.0), Type::NUMBER, p.ink, Align::Center);
        let time = text::clock(recording.elapsed().as_micros() / 1_000_000 * 1_000_000);
        c.text(&strings::recorded(steps, &time), line(290.0, 24.0), Type::BODY, p.muted, Align::Center);
        c.text(strings::RECORDING_HELP, line(330.0, 24.0), Type::BODY, p.muted, Align::Center);
    }

    fn draw_playback(&self, c: &Canvas) {
        let palette = ui().palette();
        let p = if self.busy.get() == Busy::No { palette } else { palette.dimmed(palette.pane) };
        c.horizontal_line(PANE + 1.0, 354.0, 308.0, palette.line);
        c.text_at(strings::PLAYBACK, RIGHT, 378.0, Type::TITLE, p.ink);
        c.text_at(strings::SPEED, RIGHT, 414.0, Type::BODY, p.muted);
        c.text_at(strings::REPEAT, RIGHT, 458.0, Type::BODY, p.muted);
    }
}

fn play_look(key: Option<KeyChord>, playing: bool) -> Look {
    Look::Run { icon: if playing { Icon::Stop } else { Icon::Play }, key, stop: playing }
}
