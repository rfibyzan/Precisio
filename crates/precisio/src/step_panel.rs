//! The settings of the selected step, beside the list. Every change goes into the macro at once: a choice when it is
//! made, a typed value when its field is left.

use std::cell::{Cell, RefCell};

use precisio_core::clicking::{PositionMode, RepeatMode};
use precisio_core::input::{ChordBuilder, Key, MouseButton, ScreenPoint, ScrollDirection};
use precisio_core::macros::{
    BlockKind, DurationUnit, HoldChoice, KeyChoice, Step, StepField, StepForm, StepKind, StepMistake, StepPath,
    count_steps, repeat_time, step_count,
};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    ES_AUTOHSCROLL, ES_AUTOVSCROLL, ES_MULTILINE, ES_NUMBER, ES_WANTRETURN, WS_VSCROLL,
};

use crate::action::{Action, FieldRole, StepAction};
use crate::step_list::Document;
use crate::strings;
use crate::ui::menu::{self, Entry, Place};
use crate::ui::{
    Align, Button, Canvas, Field, FieldLook, Icon, KeyField, Look, Rect, Sign, Surface, Type, Ui, ui, win,
};

const LEFT: f32 = 476.0;
const WIDTH: f32 = 260.0;
/// Up to where the panel goes; the playback settings are below.
const BOTTOM: f32 = 352.0;
const CONTROL: f32 = 36.0;
/// The middle of each label, and what its control is below it.
const LABELS: [f32; 3] = [102.0, 172.0, 242.0];
const BELOW: f32 = 14.0;
/// A row of mouse buttons is higher than other controls, and moves what follows down.
const TILE: f32 = 40.0;
const AFTER_TILES: f32 = 4.0;

/// What the panel is about.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Shape {
    Nothing,
    Several(usize),
    /// The row that closes a block.
    End(StepKind),
    Step,
}

/// Where the controls of a step are; `None` for those it does not have.
#[derive(Debug, Default, PartialEq)]
struct Layout {
    holds: bool,
    directions: bool,
    key: Option<Rect>,
    /// The top of the row of mouse buttons.
    tiles: Option<f32>,
    /// Press and Hold side by side, or a menu when there are more.
    key_choices: bool,
    key_menu: Option<Rect>,
    click_menu: Option<Rect>,
    duration: Option<Rect>,
    unit: Option<Rect>,
    ticks: Option<Rect>,
    position: Option<Rect>,
    /// The top of X, Y and Pick.
    point: Option<f32>,
    text: Option<Rect>,
    count: Option<Rect>,
    repeat: Option<Rect>,
}

/// A label with the fields whose mistakes show at its other end.
type Label = (f32, &'static str, &'static [StepField]);

const POINT: &[StepField] = &[StepField::X, StepField::Y];

fn control(x: f32, label: f32, width: f32) -> Rect {
    Rect::new(LEFT + x, label + BELOW, width, CONTROL)
}

impl Layout {
    fn of(form: &StepForm) -> Layout {
        let [first, second, third] = LABELS;
        let whole = |label| Some(control(0.0, label, WIDTH));
        let number = |label| Some(control(0.0, label, 124.0));
        let choice = |label| Some(control(132.0, label, WIDTH - 132.0));
        let is_fixed = form.position == PositionMode::Fixed;
        let place = |layout, label: f32| Layout {
            position: whole(label),
            point: is_fixed.then_some(label + BELOW + CONTROL + 8.0),
            ..layout
        };
        match form.kind {
            StepKind::Wait => Layout { duration: number(first), unit: choice(first), ..Layout::default() },
            StepKind::Key => {
                let several = form.key_choices().len() > 2;
                let held = form.has_duration();
                Layout {
                    key: whole(first),
                    key_choices: !several,
                    key_menu: if several { whole(second) } else { None },
                    duration: if held { number(third) } else { None },
                    unit: if held { choice(third) } else { None },
                    ..Layout::default()
                }
            }
            StepKind::Click => {
                let second = second + AFTER_TILES;
                let held = form.has_duration();
                let layout = Layout {
                    tiles: Some(first + BELOW),
                    click_menu: Some(control(0.0, second, if held { 92.0 } else { WIDTH })),
                    duration: held.then(|| control(100.0, second, 84.0)),
                    unit: held.then(|| control(192.0, second, WIDTH - 192.0)),
                    ..Layout::default()
                };
                place(layout, third + AFTER_TILES)
            }
            StepKind::Scroll => place(Layout { directions: true, ticks: number(second), ..Layout::default() }, third),
            StepKind::Move => Layout { point: Some(first + BELOW), ..Layout::default() },
            StepKind::Text => Layout { text: Some(Rect::new(LEFT, first + BELOW, WIDTH, 168.0)), ..Layout::default() },
            StepKind::Repeat => match form.repeat {
                RepeatMode::Count => Layout { count: number(first), repeat: choice(first), ..Layout::default() },
                RepeatMode::UntilStopped => Layout { repeat: whole(first), ..Layout::default() },
            },
            StepKind::HoldWhile => match form.holds {
                HoldChoice::Keys => Layout { holds: true, key: whole(second), ..Layout::default() },
                HoldChoice::Mouse => {
                    let layout = Layout { holds: true, tiles: Some(second + BELOW), ..Layout::default() };
                    place(layout, third + AFTER_TILES)
                }
            },
        }
    }
}

fn labels(form: &StepForm) -> Vec<Label> {
    let [first, second, third] = LABELS;
    match form.kind {
        StepKind::Wait => vec![(first, strings::DURATION, &[StepField::Duration])],
        StepKind::Key => {
            let mut labels: Vec<Label> = vec![(first, strings::KEY, &[]), (second, strings::ACTION, &[])];
            if form.has_duration() {
                labels.push((third, strings::DURATION, &[StepField::Duration]));
            }

            labels
        }
        StepKind::Click => vec![
            (first, strings::BUTTON, &[]),
            (second + AFTER_TILES, strings::ACTION, &[StepField::Duration]),
            (third + AFTER_TILES, strings::POSITION, POINT),
        ],
        StepKind::Scroll => vec![
            (first, strings::DIRECTION, &[]),
            (second, strings::TICKS, &[StepField::Ticks]),
            (third, strings::POSITION, POINT),
        ],
        StepKind::Move => vec![(first, strings::POSITION, POINT)],
        StepKind::Text => vec![(first, strings::TEXT, &[StepField::Text])],
        StepKind::Repeat => vec![(first, strings::HOW_MANY_TIMES, &[StepField::RepeatCount])],
        StepKind::HoldWhile => match form.holds {
            HoldChoice::Keys => vec![(first, strings::WHAT_TO_HOLD, &[]), (second, strings::KEY, &[])],
            HoldChoice::Mouse => vec![
                (first, strings::WHAT_TO_HOLD, &[]),
                (second, strings::BUTTON, &[]),
                (third + AFTER_TILES, strings::POSITION, POINT),
            ],
        },
    }
}

pub struct StepPanel {
    document: Document,
    shape: Cell<Shape>,
    /// The step's settings as typed, wrong values and all. Only for [`Shape::Step`].
    form: RefCell<Option<StepForm>>,
    /// The step the form is about.
    path: Cell<StepPath>,
    number: Cell<usize>,
    /// What a "Repeat" amounts to: "3 steps inside", "2.2 s per pass, 11 s in total".
    notes: RefCell<[String; 2]>,
    visible: Cell<bool>,

    tools: [&'static Button; 3],
    groups: [&'static Button; 2],
    holds: [&'static Button; 2],
    directions: [&'static Button; 4],
    key: &'static KeyField,
    tiles: [&'static Button; 5],
    key_choices: [&'static Button; 2],
    key_menu: &'static Button,
    click_menu: &'static Button,
    duration: &'static Field,
    ticks: &'static Field,
    count: &'static Field,
    unit: &'static Button,
    repeat: &'static Button,
    position: &'static Button,
    x: &'static Field,
    y: &'static Field,
    pick: &'static Button,
    text: &'static Field,
}

impl StepPanel {
    /// Makes the controls in the order of Tab, which is that of the panel from top to bottom.
    pub fn new(ui: &Ui, document: Document) -> StepPanel {
        let button = |action, look, text| ui.button(Action::Step(action), look, Rect::default(), Surface::Pane, text);
        let tool = |action, icon, x: f32, name, tooltip| {
            let button = button(action, Look::Tool { icon, on: false }, name);
            button.set_rect(Rect::new(LEFT + x, 56.0, 32.0, 32.0));
            ui.add_tooltip(button, tooltip);
            button
        };
        let tools = [
            tool(StepAction::Duplicate, Icon::Copy, 168.0, strings::DUPLICATE, strings::DUPLICATE_TIP),
            tool(StepAction::Delete, Icon::Trash, 202.0, strings::DELETE, strings::DELETE_TIP),
            tool(StepAction::Close, Icon::Close, 236.0, strings::CLOSE_STEP, strings::CLOSE_STEP_TIP),
        ];
        let group = |action, kind, x: f32| {
            let button = button(action, Look::Sign(Sign::of(kind)), strings::step_kind(kind));
            button.set_rect(Rect::new(LEFT + x, LABELS[0] + BELOW, 126.0, 44.0));
            button
        };
        let groups = [
            group(StepAction::GroupInRepeat, StepKind::Repeat, 0.0),
            group(StepAction::GroupInHold, StepKind::HoldWhile, 134.0),
        ];
        let [first, second, _] = LABELS;
        let strip = |label| control(0.0, label, WIDTH);
        let holds = ui.segments(
            Surface::Pane,
            strip(first),
            [HoldChoice::Keys, HoldChoice::Mouse]
                .map(|choice| (Action::Step(StepAction::Hold(choice)), strings::hold_choice(choice), 1.0)),
        );
        let directions = ui.segments(
            Surface::Pane,
            strip(first),
            [ScrollDirection::Up, ScrollDirection::Down, ScrollDirection::Left, ScrollDirection::Right]
                .map(|way| (Action::Step(StepAction::Direction(way)), strings::direction(way), 1.0)),
        );
        let key = ui.key_field(Action::Step(StepAction::ListKeys), strings::KEY, strip(first), Surface::Pane);
        let mouse_buttons = [
            (MouseButton::Left, strings::LEFT),
            (MouseButton::Middle, strings::MIDDLE),
            (MouseButton::Right, strings::RIGHT),
            (MouseButton::X1, "X1"),
            (MouseButton::X2, "X2"),
        ];
        let tiles = ui.choices(
            Surface::Pane,
            mouse_buttons.map(|(button, name)| {
                let look = Look::Mouse { button, named: false };
                (Action::Step(StepAction::Button(button)), look, Rect::default(), name)
            }),
        );
        let key_choices = ui.segments(
            Surface::Pane,
            strip(second),
            [KeyChoice::Press, KeyChoice::Hold]
                .map(|choice| (Action::Step(StepAction::KeyAction(choice)), strings::key_choice(choice), 1.0)),
        );
        let key_menu = button(StepAction::ListKeyActions, Look::Select, "");
        let click_menu = button(StepAction::ListClickActions, Look::Select, "");
        let field = |part, look, name, style, limit| {
            ui.field(FieldRole::Step(part), look, name, Rect::default(), Surface::Pane, style, limit)
        };
        let boxed = |prefix| FieldLook::Box { prefix, unit: "" };
        let duration = field(StepField::Duration, boxed(""), strings::DURATION, ES_AUTOHSCROLL, 24);
        let digits = ES_AUTOHSCROLL | ES_NUMBER;
        let ticks = field(StepField::Ticks, boxed(""), strings::TICKS, digits, 3);
        let count = field(StepField::RepeatCount, boxed(""), strings::HOW_MANY_TIMES, digits, 7);
        let unit = button(StepAction::ListUnits, Look::Select, "");
        let repeat = button(StepAction::ListRepeats, Look::Select, "");
        let position = button(StepAction::ListPositions, Look::Select, "");
        let x = field(StepField::X, boxed(strings::X), strings::X, ES_AUTOHSCROLL, 11);
        let y = field(StepField::Y, boxed(strings::Y), strings::Y, ES_AUTOHSCROLL, 11);
        let pick = button(StepAction::Pick, Look::Plain { icon: Some(Icon::Target), key: None }, strings::PICK);
        pick.set_text_and_name(strings::PICK, strings::PICK_ON_SCREEN);
        // Longer texts can be typed, so that what is too much shows as a mistake and is not cut without a word.
        let lines = ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN | WS_VSCROLL as i32;
        let text = field(StepField::Text, FieldLook::Lines, strings::TEXT, lines, 4 * Step::MAX_TEXT);

        for (of, buttons) in [
            (strings::WHAT_TO_HOLD, holds.as_slice()),
            (strings::DIRECTION, &directions),
            (strings::MOUSE_BUTTON, &tiles),
            (strings::ACTION, &key_choices),
        ] {
            buttons.iter().for_each(|button| button.set_name_of_choice(of));
        }

        StepPanel {
            document,
            shape: Cell::new(Shape::Nothing),
            form: RefCell::new(None),
            path: Cell::default(),
            number: Cell::new(0),
            notes: RefCell::default(),
            visible: Cell::new(false),
            tools,
            groups,
            holds,
            directions,
            key,
            tiles,
            key_choices,
            key_menu,
            click_menu,
            duration,
            ticks,
            count,
            unit,
            repeat,
            position,
            x,
            y,
            pick,
            text,
        }
    }

    fn fields(&self) -> [(StepField, &'static Field); 6] {
        [
            (StepField::Duration, self.duration),
            (StepField::Ticks, self.ticks),
            (StepField::RepeatCount, self.count),
            (StepField::X, self.x),
            (StepField::Y, self.y),
            (StepField::Text, self.text),
        ]
    }

    // ----- Following the macro

    pub fn show(&self, visible: bool) {
        self.visible.set(visible);
        self.arrange();
    }

    /// After any change to the macro or its selection. What is typed stays as it was typed for as long as it says
    /// the same as the step: "0.50" does not turn into "500" on the way.
    pub fn refresh(&self) {
        {
            let document = self.document.borrow();
            let editor = &document.editor;
            let selected = editor.selected_rows().map(|rows| &editor.rows()[rows.active]);
            let shape = match selected {
                None => Shape::Nothing,
                Some(_) if editor.is_several() => Shape::Several(editor.selected_count()),
                Some(row) if row.is_block_end => Shape::End(StepKind::of(editor.step(row))),
                Some(_) => Shape::Step,
            };
            self.shape.set(shape);
            let mut form = self.form.borrow_mut();
            match selected.filter(|_| shape == Shape::Step) {
                Some(row) => {
                    let step = editor.step(row);
                    let is_same =
                        self.path.replace(row.path) == row.path && form.as_ref().is_some_and(|form| says(form, step));
                    if !is_same {
                        *form = Some(StepForm::new(step));
                    }

                    self.number.set(row.number);
                    self.notes.replace(notes(step));
                }
                None => *form = None,
            }
        }
        self.write();
        self.arrange();
        self.mark(&[]);
    }

    /// Puts the form into the controls.
    fn write(&self) {
        let Some(form) = self.form.borrow().clone() else { return };
        for (part, field) in self.fields() {
            field.set_text(&shown(&form, part));
        }

        let choose = |buttons: &[&'static Button], chosen: StepAction| {
            buttons.iter().for_each(|button| button.check(button.action == Action::Step(chosen)));
        };
        choose(&self.holds, StepAction::Hold(form.holds));
        choose(&self.directions, StepAction::Direction(form.direction));
        choose(&self.tiles, StepAction::Button(form.button));
        choose(&self.key_choices, StepAction::KeyAction(form.key));
        if self.key.chord() != Some(form.keys) {
            self.key.set_chord(form.keys);
        }

        let select = |button: &Button, of: &str, text: &str| button.set_text_and_name(text, &strings::choice(of, text));
        select(self.key_menu, strings::ACTION, strings::key_choice(form.key));
        select(self.click_menu, strings::ACTION, strings::click_choice(form.click));
        select(self.position, strings::POSITION, position_name(form.position));
        select(self.repeat, strings::REPEAT, repeat_name(form.repeat, &form.repeat_count));
        // Beside the action of a click there is only room for the short form.
        let unit = strings::unit(form.unit);
        let text = if form.kind == StepKind::Click { strings::short_unit(form.unit) } else { unit };
        self.unit.set_text_and_name(text, &strings::choice(strings::DURATION_UNIT, unit));
    }

    /// Shows the controls that belong to the form, where they belong.
    fn arrange(&self) {
        let visible = self.visible.get();
        let shape = self.shape.get();
        let form = self.form.borrow().clone().filter(|_| visible && shape == Shape::Step);
        let layout = form.as_ref().map(Layout::of).unwrap_or_default();

        let place_button = |button: &Button, rect: Option<Rect>| {
            if let Some(rect) = rect {
                button.set_rect(rect);
            }

            button.show(rect.is_some());
        };
        let place_field = |field: &Field, rect: Option<Rect>| {
            if let Some(rect) = rect {
                field.set_rect(rect);
            }

            field.show(rect.is_some());
        };
        for button in self.tools {
            button.show(visible && shape != Shape::Nothing);
        }

        for button in self.groups {
            button.show(visible && matches!(shape, Shape::Several(_)));
        }

        self.holds.iter().for_each(|button| button.show(layout.holds));
        self.directions.iter().for_each(|button| button.show(layout.directions));
        self.key_choices.iter().for_each(|button| button.show(layout.key_choices));
        if let Some(rect) = layout.key {
            self.key.set_rect(rect);
        }

        self.key.show(layout.key.is_some());
        for (i, tile) in self.tiles.iter().enumerate() {
            let width = (WIDTH - 4.0 * 6.0) / 5.0;
            let rect = |top| Rect::new(LEFT + i as f32 * (width + 6.0), top, width, TILE);
            place_button(tile, layout.tiles.map(rect));
        }

        place_button(self.key_menu, layout.key_menu);
        place_button(self.click_menu, layout.click_menu);
        place_button(self.unit, layout.unit);
        place_button(self.repeat, layout.repeat);
        place_button(self.position, layout.position);
        place_button(self.pick, layout.point.map(|top| Rect::new(LEFT + 176.0, top, 84.0, CONTROL)));
        place_field(self.duration, layout.duration);
        place_field(self.ticks, layout.ticks);
        place_field(self.count, layout.count);
        place_field(self.x, layout.point.map(|top| Rect::new(LEFT, top, 80.0, CONTROL)));
        place_field(self.y, layout.point.map(|top| Rect::new(LEFT + 88.0, top, 80.0, CONTROL)));
        place_field(self.text, layout.text);
        self.repaint();
    }

    fn repaint(&self) {
        ui().repaint(Rect::new(LEFT - 8.0, 49.0, WIDTH + 28.0, BOTTOM - 49.0));
    }

    // ----- Changing the step

    /// Puts the form into the macro. Gives back whether that changed the macro; a form with mistakes does not, and
    /// shows them.
    pub fn commit(&self) -> bool {
        let Some(form) = self.form.borrow().clone() else { return false };
        match form.read() {
            Ok(step) => {
                self.mark(&[]);
                self.document.borrow_mut().editor.set(step)
            }
            Err(mistakes) => {
                self.mark(&mistakes);
                false
            }
        }
    }

    fn mark(&self, mistakes: &[StepMistake]) {
        for (part, field) in self.fields() {
            let mistake = mistakes.iter().find(|(wrong, _)| *wrong == part);
            field.set_error(mistake.map_or("", |&(_, error)| strings::step_error(error)));
        }

        self.repaint();
    }

    /// The user changed the text of a field.
    pub fn typed(&self, part: StepField) {
        let Some((_, field)) = self.fields().into_iter().find(|(known, _)| *known == part) else { return };
        let typed = field.text();
        if let Some(form) = &mut *self.form.borrow_mut() {
            *text_of(form, part) = typed.replace("\r\n", "\n");
        }

        field.set_error("");
        if part == StepField::RepeatCount {
            self.write();
        }

        self.repaint();
    }

    /// Changes the form and puts it into the macro. Gives back whether the macro changed.
    fn change(&self, change: impl FnOnce(&mut StepForm)) -> bool {
        match &mut *self.form.borrow_mut() {
            Some(form) => change(form),
            None => return false,
        }

        self.write();
        self.arrange();
        self.commit()
    }

    /// Makes a choice, from a menu if the button has one. Gives back whether the macro changed.
    pub fn choose(&self, action: StepAction) -> bool {
        let Some(form) = self.form.borrow().clone() else { return false };
        match action {
            StepAction::Hold(choice) => self.change(|form| form.hold(choice)),
            StepAction::Direction(way) => self.change(|form| form.direction = way),
            StepAction::Button(button) => self.change(|form| form.button = button),
            StepAction::KeyAction(choice) => self.change(|form| form.key = choice),
            StepAction::ListKeyActions => {
                let choice = select(self.key_menu, form.key_choices(), form.key, strings::key_choice);
                choice.is_some_and(|choice| self.change(|form| form.key = choice))
            }
            StepAction::ListClickActions => {
                let choice = select(self.click_menu, form.click_choices(), form.click, strings::click_choice);
                choice.is_some_and(|choice| self.change(|form| form.click = choice))
            }
            StepAction::ListUnits => {
                // The number stays, so 5 seconds become 5 minutes.
                let units = [DurationUnit::Milliseconds, DurationUnit::Seconds, DurationUnit::Minutes];
                let unit = select(self.unit, &units, form.unit, strings::unit);
                unit.is_some_and(|unit| self.change(|form| form.unit = unit))
            }
            StepAction::ListPositions => {
                let positions = [PositionMode::Cursor, PositionMode::Fixed];
                match select(self.position, &positions, form.position, position_name) {
                    Some(PositionMode::Fixed) => self.change(|form| form.fix_position(win::cursor())),
                    Some(mode) => self.change(|form| form.position = mode),
                    None => false,
                }
            }
            StepAction::ListRepeats => {
                let modes = [RepeatMode::Count, RepeatMode::UntilStopped];
                let mode = select(self.repeat, &modes, form.repeat, |mode| repeat_name(mode, &form.repeat_count));
                mode.is_some_and(|mode| self.change(|form| form.repeat = mode))
            }
            _ => false,
        }
    }

    /// Opens the list of the keys that the field cannot take. A modifier is added or removed, any other key takes
    /// the place of the one there is.
    pub fn choose_key(&self, hotkey_keys: &[Key]) -> bool {
        let Some(current) = self.form.borrow().as_ref().map(|form| form.keys) else { return false };
        self.key.cancel();
        let mut keys = Vec::new();
        let mut entries = Vec::new();
        for group in ChordBuilder::list_key_groups(hotkey_keys) {
            for (i, key) in group.into_iter().enumerate() {
                let entry = Entry::new(key.name()).checked(current.keys().contains(&key));
                entries.push(entry.line_above(i == 0 && !keys.is_empty()));
                keys.push(key);
            }
        }

        let at = keys.iter().position(|key| current.keys().contains(key));
        let whole = self.key.list.rect();
        let under = Rect::new(LEFT, whole.y, WIDTH, whole.h);
        let picked = menu::open(Place::Below(under), entries, at);
        picked.is_some_and(|i| self.change(|form| form.keys = ChordBuilder::pick(&form.keys, keys[i])))
    }

    /// The key field has another combination.
    pub fn key_pressed(&self) -> bool {
        self.key.chord().is_some_and(|chord| self.change(|form| form.keys = chord))
    }

    /// The point was picked on the screen.
    pub fn set_point(&self, point: ScreenPoint) -> bool {
        self.change(|form| {
            form.position = PositionMode::Fixed;
            form.x = point.x.to_string();
            form.y = point.y.to_string();
        })
    }

    pub fn focus_pick(&self) {
        win::focus(self.pick.hwnd);
    }

    pub fn is_listening(&self) -> bool {
        self.key.is_listening()
    }

    pub fn stop_listening(&self) {
        self.key.cancel();
    }

    // ----- Drawing

    pub fn draw(&self, c: &Canvas) {
        let p = &ui().palette();
        let title = |title: &str, more: &str| {
            let end = c.text_at(title, LEFT, 72.0, Type::TITLE, p.ink);
            c.text_at(more, end + 8.0, 73.0, Type::SMALL, p.muted);
        };
        let label = |y: f32, text: &str| c.text_at(text, LEFT, y, Type::SMALL, p.muted);
        match self.shape.get() {
            Shape::Nothing => {}
            Shape::Several(steps) => {
                title(&strings::steps_selected(steps), "");
                label(LABELS[0], strings::GROUP_HELP);
            }
            Shape::End(kind) => {
                title(strings::step_kind(kind), strings::END_OF_BLOCK);
                label(LABELS[0] + 2.0, strings::END_OF_BLOCK_HELP[0]);
                label(LABELS[0] + 21.0, strings::END_OF_BLOCK_HELP[1]);
            }
            Shape::Step => {
                let Some(form) = &*self.form.borrow() else { return };
                title(strings::step_kind(form.kind), &strings::step_number(self.number.get()));
                self.draw_labels(c, form);
                self.draw_help(c, form);
            }
        }
    }

    fn draw_labels(&self, c: &Canvas, form: &StepForm) {
        let p = ui().palette();
        for (y, name, parts) in labels(form) {
            c.text_at(name, LEFT, y, Type::SMALL, p.muted);
            let fields = self.fields();
            let wrong = fields.iter().find(|(part, field)| parts.contains(part) && field.has_error());
            let row = Rect::new(LEFT, y - 12.0, WIDTH, 24.0);
            if let Some((_, field)) = wrong {
                c.text(&field.error(), row, Type::SMALL, p.red, Align::Right);
            } else if form.kind == StepKind::Text {
                c.text(strings::TEXT_HELP, row, Type::TINY, p.muted, Align::Right);
            }
        }
    }

    fn draw_help(&self, c: &Canvas, form: &StepForm) {
        let p = ui().palette();
        let [first, _, third] = LABELS;
        let line = |y: f32, text: &str| c.text_at(text, LEFT, y, Type::TINY, p.muted);
        let is_key = form.kind == StepKind::HoldWhile && form.holds == HoldChoice::Keys;
        match form.kind {
            StepKind::Wait => {
                line(first + 66.0, strings::DURATION_HELP);
            }
            StepKind::Key if form.has_duration() => {
                line(third + 66.0, strings::HOLD_HELP);
            }
            StepKind::Key | StepKind::HoldWhile if is_key || form.kind == StepKind::Key => {
                line(third - 2.0, strings::KEY_HELP[0]);
                line(third + 15.0, strings::KEY_HELP[1]);
            }
            StepKind::Repeat => {
                let notes = self.notes.borrow();
                c.text_at(&notes[0], LEFT, first + 68.0, Type::SMALL, p.muted);
                c.text_at(&notes[1], LEFT, first + 88.0, Type::SMALL, p.muted);
            }
            _ => {}
        }
    }
}

/// Lets the user pick one of `choices` below a button.
fn select<T: Copy + PartialEq>(
    button: &Button,
    choices: &[T],
    current: T,
    name: impl Fn(T) -> &'static str,
) -> Option<T> {
    let entries = choices.iter().map(|&choice| Entry::new(name(choice)).checked(choice == current)).collect();
    let at = choices.iter().position(|&choice| choice == current);
    menu::open(Place::Below(button.rect()), entries, at).map(|i| choices[i])
}

fn position_name(position: PositionMode) -> &'static str {
    match position {
        PositionMode::Cursor => strings::AT_THE_CURSOR,
        PositionMode::Fixed => strings::FIXED_POINT,
    }
}

fn repeat_name(repeat: RepeatMode, count: &str) -> &'static str {
    match repeat {
        RepeatMode::Count => strings::times(count),
        RepeatMode::UntilStopped => strings::UNTIL_STOPPED_AFTER,
    }
}

/// Whether the form still describes the step. The steps in a block are none of its settings.
fn says(form: &StepForm, step: &Step) -> bool {
    match (form.read(), step) {
        (Ok(Step::Block(said)), Step::Block(block)) => said.kind == block.kind,
        (Ok(said), step) => said == *step,
        (Err(_), _) => false,
    }
}

fn notes(step: &Step) -> [String; 2] {
    match step.as_block() {
        Some(block) => match block.kind {
            BlockKind::Repeat(times) => [
                strings::steps_inside(&step_count(count_steps(&block.steps))),
                repeat_time(&block.steps, times).unwrap_or_default(),
            ],
            BlockKind::HoldWhile(_) => Default::default(),
        },
        None => Default::default(),
    }
}

fn text_of(form: &mut StepForm, part: StepField) -> &mut String {
    match part {
        StepField::Duration => &mut form.duration,
        StepField::Ticks => &mut form.ticks,
        StepField::X => &mut form.x,
        StepField::Y => &mut form.y,
        StepField::Text => &mut form.text,
        StepField::RepeatCount => &mut form.repeat_count,
    }
}

/// A value as its field shows it: only `\r\n` starts a new line there.
fn shown(form: &StepForm, part: StepField) -> String {
    match part {
        StepField::Duration => form.duration.clone(),
        StepField::Ticks => form.ticks.clone(),
        StepField::X => form.x.clone(),
        StepField::Y => form.y.clone(),
        StepField::RepeatCount => form.repeat_count.clone(),
        StepField::Text => form.text.replace("\r\n", "\n").replace(['\r', '\n'], "\r\n"),
    }
}

#[cfg(test)]
mod tests {
    use precisio_core::input::keys;
    use precisio_core::macros::{HoldTarget, KeyAction};

    use super::*;

    /// The controls of a form that take room, by name.
    fn rects(form: &StepForm) -> Vec<(&'static str, Rect)> {
        let layout = Layout::of(form);
        let strip = |label| control(0.0, label, WIDTH);
        [
            ("holds", layout.holds.then(|| strip(LABELS[0]))),
            ("directions", layout.directions.then(|| strip(LABELS[0]))),
            ("key", layout.key),
            ("tiles", layout.tiles.map(|top| Rect::new(LEFT, top, WIDTH, TILE))),
            ("key choices", layout.key_choices.then(|| strip(LABELS[1]))),
            ("key menu", layout.key_menu),
            ("click menu", layout.click_menu),
            ("duration", layout.duration),
            ("unit", layout.unit),
            ("ticks", layout.ticks),
            ("position", layout.position),
            ("point", layout.point.map(|top| Rect::new(LEFT, top, WIDTH, CONTROL))),
            ("text", layout.text),
            ("count", layout.count),
            ("repeat", layout.repeat),
        ]
        .into_iter()
        .filter_map(|(name, rect)| rect.map(|rect| (name, rect)))
        .collect()
    }

    fn forms() -> Vec<StepForm> {
        let at = Some(ScreenPoint::new(-1920, 1080));
        let mouse = HoldTarget::Mouse { button: MouseButton::X2, at };
        let mut steps: Vec<Step> = StepKind::ALL.iter().map(|kind| kind.new_step(ScreenPoint::new(1, 2))).collect();
        steps.extend([
            Step::Key { keys: keys::A.into(), action: KeyAction::Down },
            Step::HoldFor { target: HoldTarget::Keys(keys::A.into()), us: 1_500 },
            Step::HoldFor { target: mouse, us: 2_000_000 },
            Step::Scroll { direction: ScrollDirection::Left, ticks: 1, at },
            Step::block(BlockKind::HoldWhile(mouse), Vec::new()),
            Step::repeat(None, Vec::new()),
        ]);
        steps.iter().map(StepForm::new).collect()
    }

    #[test]
    fn the_controls_of_every_step_fit_without_touching() {
        for form in forms() {
            let rects = rects(&form);
            assert!(!rects.is_empty(), "{:?} has settings", form.kind);
            for (i, (name, rect)) in rects.iter().enumerate() {
                assert!(rect.x >= LEFT && rect.right() <= LEFT + WIDTH, "{name} of {:?}", form.kind);
                assert!(rect.y >= 92.0 && rect.bottom() <= BOTTOM - 8.0, "{name} of {:?}", form.kind);
                for (other, second) in &rects[i + 1..] {
                    let apart = rect.right() + 6.0 <= second.x
                        || second.right() + 6.0 <= rect.x
                        || rect.bottom() + 6.0 <= second.y
                        || second.bottom() + 6.0 <= rect.y;
                    assert!(apart, "{name} and {other} of {:?}", form.kind);
                }
            }
        }
    }

    #[test]
    fn every_label_stands_above_a_control() {
        for form in forms() {
            let rects = rects(&form);
            for (y, name, _) in labels(&form) {
                assert!(rects.iter().any(|(_, rect)| rect.y == y + BELOW), "{name} of {:?}", form.kind);
                assert!(!rects.iter().any(|(_, rect)| rect.y < y + 8.0 && rect.bottom() > y - 8.0), "{name}");
            }
        }
    }

    #[test]
    fn every_field_has_a_place_for_its_mistake() {
        for form in forms() {
            let layout = Layout::of(&form);
            let told: Vec<StepField> = labels(&form).iter().flat_map(|(_, _, parts)| parts.iter().copied()).collect();
            for (part, shown) in [
                (StepField::Duration, layout.duration.is_some()),
                (StepField::Ticks, layout.ticks.is_some()),
                (StepField::X, layout.point.is_some()),
                (StepField::Y, layout.point.is_some()),
                (StepField::Text, layout.text.is_some()),
                (StepField::RepeatCount, layout.count.is_some()),
            ] {
                assert!(!shown || told.contains(&part), "{part:?} of {:?}", form.kind);
            }
        }
    }

    #[test]
    fn a_typed_value_is_kept_while_it_means_the_same() {
        let mut form = StepForm::new(&Step::Wait { us: 500_000 });
        form.duration = "500.0".to_string();
        assert!(says(&form, &Step::Wait { us: 500_000 }));
        assert!(!says(&form, &Step::Wait { us: 1 }));
        form.duration = "x".to_string();
        assert!(!says(&form, &Step::Wait { us: 500_000 }));

        let filled = Step::repeat(Some(3), vec![Step::Wait { us: 1 }]);
        assert!(says(&StepForm::new(&filled), &filled));
    }

    #[test]
    fn the_text_field_gets_line_breaks_it_can_show() {
        let form = StepForm::new(&Step::Text("a\nb\r\nc\rd".into()));
        assert_eq!(shown(&form, StepField::Text), "a\r\nb\r\nc\r\nd");
    }
}
