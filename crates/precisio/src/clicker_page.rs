//! The Auto Clicker tab: the interval on the left, everything else about a click on the right.

use std::cell::{Cell, RefCell};

use precisio_core::clicking::{
    AutoClickerField, AutoClickerForm, AutoClickerSettings, FieldError, FormError, PositionMode, RepeatMode, rate,
};
use precisio_core::input::{ClickType, KeyChord, MouseButton, ScreenPoint};
use precisio_core::text;
use windows_sys::Win32::UI::WindowsAndMessaging::{ES_AUTOHSCROLL, ES_NUMBER};

use crate::action::{Action, FieldRole};
use crate::session::ClickerRun;
use crate::strings;
use crate::ui::{Align, Button, Canvas, Field, FieldLook, Icon, Look, Rect, Slider, Surface, Type, Ui, ui, win};

const LEFT: f32 = 24.0;
const LEFT_END: f32 = 428.0;
const RIGHT: f32 = 476.0;
const RIGHT_WIDTH: f32 = 260.0;
const START: Rect = Rect::new(LEFT, 404.0, 404.0, 60.0);
/// The number of characters a field takes. All of them fit in view.
const LIMIT: usize = 8;

const INTERVAL: [AutoClickerField; 4] =
    [AutoClickerField::Hours, AutoClickerField::Minutes, AutoClickerField::Seconds, AutoClickerField::Milliseconds];

pub struct ClickerPage {
    /// The choices of the buttons. The texts of the fields are in the fields.
    choices: RefCell<AutoClickerForm>,
    fields: [&'static Field; 9],
    slider: &'static Slider,
    start: &'static Button,
    pick: &'static Button,
    mouse_buttons: [&'static Button; 3],
    click_types: [&'static Button; 2],
    repeats: [&'static Button; 2],
    positions: [&'static Button; 2],
    /// "10" and "clicks per second".
    rate: RefCell<(String, String)>,
    is_fast: Cell<bool>,
    running: Cell<bool>,
    visible: Cell<bool>,
}

impl ClickerPage {
    pub fn new(ui: &Ui, saved: &AutoClickerForm, hotkey: Option<KeyChord>) -> ClickerPage {
        use AutoClickerField::*;
        let field = |field, look, name, rect, surface, digits_only: bool| {
            let style = ES_AUTOHSCROLL | if digits_only { ES_NUMBER } else { 0 };
            ui.field(FieldRole::Clicker(field), look, name, rect, surface, style, LIMIT)
        };
        let number = |part, name, unit, x, width, room| {
            field(part, FieldLook::Number { unit, room }, name, Rect::new(x, 100.0, width, 72.0), Surface::Page, true)
        };
        let boxed = |prefix, unit| FieldLook::Box { prefix, unit };
        let pane = |x, y, width, height| Rect::new(RIGHT + x, y, width, height);

        // In the order of Tab: the interval, Start, then the pane from top to bottom.
        let hours = number(Hours, strings::HOURS, strings::UNIT_HOURS, 24.0, 74.0, 68.0);
        let minutes = number(Minutes, strings::MINUTES, strings::UNIT_MINUTES, 114.0, 92.0, 68.0);
        let seconds = number(Seconds, strings::SECONDS, strings::UNIT_SECONDS, 222.0, 74.0, 68.0);
        let milliseconds = number(Milliseconds, strings::MILLISECONDS, strings::UNIT_MILLISECONDS, 312.0, 116.0, 89.0);
        let slider = Slider::new(ui.window, strings::INTERVAL, Rect::new(LEFT, 214.0, 404.0, 3.0));
        let variation = field(
            IntervalJitter,
            boxed("", strings::PLUS_MINUS_MS),
            strings::INTERVAL_VARIATION,
            Rect::new(338.0, 292.0, 90.0, 36.0),
            Surface::Page,
            true,
        );
        let start = ui.button(Action::StartStop, run_look(hotkey, false), START, Surface::Page, strings::START);

        let tile = |button, text, i: f32| {
            let look = Look::Mouse { button, named: true };
            (Action::ClickWith(button), look, pane(i * (244.0 / 3.0 + 8.0), 92.0, 244.0 / 3.0, 76.0), text)
        };
        let mouse_buttons = ui.choices(
            Surface::Pane,
            [
                tile(MouseButton::Left, strings::LEFT, 0.0),
                tile(MouseButton::Middle, strings::MIDDLE, 1.0),
                tile(MouseButton::Right, strings::RIGHT, 2.0),
            ],
        );
        let click_types = ui.segments(
            Surface::Pane,
            pane(0.0, 178.0, RIGHT_WIDTH, 36.0),
            [
                (Action::ClickType(ClickType::Single), strings::SINGLE_CLICK, 1.0),
                (Action::ClickType(ClickType::Double), strings::DOUBLE_CLICK, 1.0),
            ],
        );
        let repeats = ui.segments(
            Surface::Pane,
            pane(0.0, 264.0, 168.0, 36.0),
            [
                (Action::ClickRepeat(RepeatMode::UntilStopped), strings::UNTIL_STOPPED, 106.0),
                (Action::ClickRepeat(RepeatMode::Count), strings::COUNT, 56.0),
            ],
        );
        let count = field(
            RepeatCount,
            boxed("", ""),
            strings::REPEAT_COUNT,
            pane(176.0, 264.0, 84.0, 36.0),
            Surface::Pane,
            true,
        );
        let positions = ui.segments(
            Surface::Pane,
            pane(0.0, 350.0, RIGHT_WIDTH, 36.0),
            [
                (Action::ClickPosition(PositionMode::Cursor), strings::AT_THE_CURSOR, 1.0),
                (Action::ClickPosition(PositionMode::Fixed), strings::FIXED_POINT, 1.0),
            ],
        );
        let coordinate =
            |part, name, x| field(part, boxed(name, ""), name, pane(x, 394.0, 80.0, 36.0), Surface::Pane, false);
        let x = coordinate(X, strings::X, 0.0);
        let y = coordinate(Y, strings::Y, 88.0);
        let pick = ui.button(
            Action::PickClickPosition,
            Look::Plain { icon: Some(Icon::Target), key: None },
            pane(176.0, 394.0, 84.0, 36.0),
            Surface::Pane,
            strings::PICK,
        );
        pick.set_text_and_name(strings::PICK, strings::PICK_ON_SCREEN);
        let spread = field(
            PositionJitter,
            boxed("", strings::PLUS_MINUS_PX),
            strings::POSITION_VARIATION,
            pane(88.0, 438.0, 80.0, 36.0),
            Surface::Pane,
            true,
        );

        for (of, buttons) in [
            (strings::MOUSE_BUTTON, mouse_buttons.as_slice()),
            (strings::CLICK_TYPE, &click_types),
            (strings::REPEAT, &repeats),
            (strings::POSITION, &positions),
        ] {
            buttons.iter().for_each(|button| button.set_name_of_choice(of));
        }

        let page = ClickerPage {
            choices: RefCell::new(saved.clone()),
            fields: [hours, minutes, seconds, milliseconds, variation, count, x, y, spread],
            slider,
            start,
            pick,
            mouse_buttons,
            click_types,
            repeats,
            positions,
            rate: RefCell::default(),
            is_fast: Cell::new(false),
            running: Cell::new(false),
            visible: Cell::new(false),
        };
        page.write(saved);
        page.show_choices();
        page.refresh();
        page
    }

    // ----- The form

    /// The form as it is now, wrong values and all.
    pub fn form(&self) -> AutoClickerForm {
        let mut form = self.choices.borrow().clone();
        for field in self.fields {
            *text_of(&mut form, part_of(field)) = field.text();
        }

        form
    }

    fn write(&self, form: &AutoClickerForm) {
        let mut form = form.clone();
        for field in self.fields {
            field.set_text(text_of(&mut form, part_of(field)));
        }
    }

    fn field(&self, wanted: AutoClickerField) -> &'static Field {
        self.fields.into_iter().find(|field| field.role == FieldRole::Clicker(wanted)).expect("every part has a field")
    }

    /// The settings, or what is wrong first, after marking every wrong field and going to the first of them.
    pub fn read(&self) -> Result<AutoClickerSettings, String> {
        let result = self.form().parse();
        let errors = result.as_ref().err().map_or(&[][..], Vec::as_slice);
        for field in self.fields {
            let part = part_of(field);
            field.set_error(&errors.iter().find(|error| error.field == part).map_or(String::new(), error_text));
        }

        if let Some(first) = errors.first() {
            win::focus(self.field(first.field).edit);
            return Err(error_text(first));
        }

        Ok(result.expect("a form without errors has settings"))
    }

    pub fn choose(&self, action: Action) {
        {
            let mut form = self.choices.borrow_mut();
            match action {
                Action::ClickWith(button) => form.button = button,
                Action::ClickType(click_type) => form.click_type = click_type,
                Action::ClickRepeat(repeat) => form.repeat_mode = repeat,
                Action::ClickPosition(position) => form.position_mode = position,
                _ => return,
            }
        }
        self.show_choices();
        self.enable();
        self.refresh();
    }

    fn show_choices(&self) {
        let form = self.choices.borrow().clone();
        let chosen = [
            Action::ClickWith(form.button),
            Action::ClickType(form.click_type),
            Action::ClickRepeat(form.repeat_mode),
            Action::ClickPosition(form.position_mode),
        ];
        let groups = [self.mouse_buttons.as_slice(), &self.click_types, &self.repeats, &self.positions];
        for button in groups.into_iter().flatten() {
            button.check(chosen.contains(&button.action));
        }
    }

    pub fn focus_count(&self) {
        win::focus(self.field(AutoClickerField::RepeatCount).edit);
    }

    pub fn set_point(&self, point: ScreenPoint) {
        self.field(AutoClickerField::X).set_text(&point.x.to_string());
        self.field(AutoClickerField::Y).set_text(&point.y.to_string());
        self.field(AutoClickerField::X).set_error("");
        self.field(AutoClickerField::Y).set_error("");
    }

    pub fn focus_pick(&self) {
        win::focus(self.pick.hwnd);
    }

    // ----- Following changes

    /// The user changed the text of a field.
    pub fn typed(&self, part: AutoClickerField) {
        self.field(part).set_error("");
        if INTERVAL.contains(&part) {
            // The interval is wrong as a whole, so any part of it can put it right.
            INTERVAL.iter().for_each(|&part| self.field(part).set_error(""));
            self.refresh();
        }
    }

    /// The user is done with a field: 5000 ms becomes 5 s.
    pub fn left(&self, part: AutoClickerField) {
        if INTERVAL.contains(&part) {
            let mut form = self.form();
            form.tidy_interval();
            self.write(&form);
        }
    }

    /// The user moved the slider.
    pub fn slid(&self) {
        let mut form = self.form();
        form.set_interval(self.slider.interval());
        self.write(&form);
        self.fields.iter().for_each(|field| field.set_error(""));
        self.refresh();
    }

    pub fn is_slider(&self, hwnd: windows_sys::Win32::Foundation::HWND) -> bool {
        self.slider.hwnd == hwnd
    }

    /// Works out what follows from the interval: the rate, the place of the slider, and the warning.
    fn refresh(&self) {
        let form = self.form();
        let interval = form.interval();
        let rate = match interval {
            Some(interval) => {
                self.slider.set(interval, &text::duration(interval.as_micros()));
                rate(interval, form.click_type)
            }
            None => (strings::NO_RATE.to_string(), strings::CLICKS_PER_SECOND.to_string()),
        };
        let fast = interval.is_some_and(|interval| interval < AutoClickerSettings::RECOMMENDED_MINIMUM_INTERVAL);
        if self.rate.replace(rate.clone()) != rate || self.is_fast.replace(fast) != fast {
            ui().repaint(Rect::new(0.0, 70.0, LEFT_END, 36.0));
            ui().repaint(Rect::new(0.0, 290.0, LEFT_END, 40.0));
        }
    }

    pub fn set_hotkey(&self, hotkey: Option<KeyChord>) {
        self.start.set_look(run_look(hotkey, self.running.get()));
    }

    pub fn set_running(&self, running: bool, hotkey: Option<KeyChord>) {
        if running {
            // What has the focus may be about to go; the run is stopped from here.
            win::focus(self.start.hwnd);
        }

        self.running.set(running);
        self.start.set_look(run_look(hotkey, running));
        self.start.set_text(if running { strings::STOP } else { strings::START });
        self.show(self.visible.get());
        self.enable();
        ui().repaint_all();
    }

    pub fn show(&self, visible: bool) {
        self.visible.set(visible);
        let idle = visible && !self.running.get();
        for field in self.fields {
            let part = part_of(field);
            let left = INTERVAL.contains(&part) || part == AutoClickerField::IntervalJitter;
            field.show(if left { idle } else { visible });
        }

        win::show(self.slider.hwnd, idle);
        self.start.show(visible);
        self.pick.show(visible);
        let groups = [self.mouse_buttons.as_slice(), &self.click_types, &self.repeats, &self.positions];
        groups.into_iter().flatten().for_each(|button| button.show(visible));
    }

    fn enable(&self) {
        use AutoClickerField::*;
        let idle = !self.running.get();
        let (count, fixed) = {
            let form = self.choices.borrow();
            (form.repeat_mode == RepeatMode::Count, form.position_mode == PositionMode::Fixed)
        };
        for (part, enabled) in [(RepeatCount, count), (X, fixed), (Y, fixed), (PositionJitter, fixed)] {
            let field = self.field(part);
            win::enable(field.edit, idle && enabled);
            field.repaint();
            if !enabled {
                field.set_error(""); // Another choice left it out, so it no longer matters.
            }
        }

        self.pick.enable(idle && fixed);
        let groups = [self.mouse_buttons.as_slice(), &self.click_types, &self.repeats, &self.positions];
        groups.into_iter().flatten().for_each(|button| button.enable(idle));
        ui().repaint(Rect::new(RIGHT, 60.0, RIGHT_WIDTH, 430.0));
    }

    pub fn place(&self) {
        self.slider.place();
    }

    // ----- Drawing

    pub fn draw(&self, c: &Canvas, run: Option<&ClickerRun>) {
        match run {
            Some(run) => self.draw_progress(c, run),
            None => self.draw_interval(c),
        }

        let p = ui().palette();
        let faded = p.dimmed(p.pane);
        let heading = if run.is_some() { faded.ink } else { p.ink };
        for (y, name) in [(74.0, strings::MOUSE_BUTTON), (246.0, strings::REPEAT), (332.0, strings::POSITION)] {
            c.text_at(name, RIGHT, y, Type::STRONG, heading);
        }

        let fixed = self.choices.borrow().position_mode == PositionMode::Fixed;
        let label = if run.is_some() || !fixed { faded.muted } else { p.muted };
        c.text_at(strings::VARY_BY, RIGHT, 456.0, Type::BODY, label);
    }

    fn draw_interval(&self, c: &Canvas) {
        let p = ui().palette();
        c.text_at(strings::CLICK_EVERY, LEFT, 88.0, Type::BODY, p.muted);
        if self.is_fast.get() {
            let room = Rect::new(LEFT + 100.0, 76.0, LEFT_END - LEFT - 100.0, 24.0);
            c.text(strings::FAST_INTERVAL, room, Type::SMALL, p.warning, Align::Right);
        }

        let (number, unit) = &*self.rate.borrow();
        let end = c.text_at(number, LEFT, 310.0, Type::RATE, p.ink);
        c.text_at(unit, end + 7.0, 312.0, Type::BODY, p.muted);
        c.text(strings::VARY_BY, Rect::new(240.0, 298.0, 88.0, 24.0), Type::BODY, p.muted, Align::Right);
    }

    /// What changes while clicking.
    pub fn repaint_progress(&self) {
        ui().repaint(Rect::new(0.0, 100.0, LEFT_END + 10.0, 160.0));
    }

    fn draw_progress(&self, c: &Canvas, run: &ClickerRun) {
        let p = ui().palette();
        c.text_at(strings::CLICKS_SO_FAR, LEFT, 88.0, Type::BODY, p.muted);
        let clicks = run.clicks();
        let end = c.text_at(&text::group(clicks.into()), LEFT, 134.0, Type::NUMBER, p.ink);
        if let Some(limit) = run.settings.repeat_count {
            c.text_at(&strings::of_total(&text::group(limit.into())), end + 8.0, 148.0, Type::TAB, p.muted);
            let bar = Rect::new(LEFT, 214.0, LEFT_END - LEFT, 6.0);
            c.round(bar, 3.0, p.rest);
            let done = Rect { w: bar.w * (clicks as f32 / limit as f32).min(1.0), ..bar };
            c.round_within(bar, 3.0, done, p.blue);
        }

        // Without a bar, the line moves up into its place.
        let y = if run.settings.repeat_count.is_some() { 240.0 } else { 208.0 };
        c.text_at(&text::clock(whole_seconds(run)), LEFT, y, Type::SMALL_STRONG, p.ink);
        let every = strings::every(&text::duration(run.settings.interval.as_micros()));
        c.text(&every, Rect::new(200.0, y - 12.0, LEFT_END - 200.0, 24.0), Type::SMALL, p.muted, Align::Right);
    }
}

/// The time a run took so far, in microseconds. The seconds that are full, as a stopwatch shows them.
fn whole_seconds(run: &ClickerRun) -> i64 {
    run.elapsed().as_micros() / 1_000_000 * 1_000_000
}

fn run_look(key: Option<KeyChord>, running: bool) -> Look {
    Look::Run { icon: if running { Icon::Stop } else { Icon::Play }, key, stop: running }
}

fn part_of(field: &Field) -> AutoClickerField {
    match field.role {
        FieldRole::Clicker(part) => part,
        role => unreachable!("{role:?} is on another page"),
    }
}

fn text_of(form: &mut AutoClickerForm, part: AutoClickerField) -> &mut String {
    match part {
        AutoClickerField::Hours => &mut form.hours,
        AutoClickerField::Minutes => &mut form.minutes,
        AutoClickerField::Seconds => &mut form.seconds,
        AutoClickerField::Milliseconds => &mut form.milliseconds,
        AutoClickerField::IntervalJitter => &mut form.interval_jitter,
        AutoClickerField::RepeatCount => &mut form.repeat_count,
        AutoClickerField::X => &mut form.x,
        AutoClickerField::Y => &mut form.y,
        AutoClickerField::PositionJitter => &mut form.position_jitter,
    }
}

fn error_text(error: &FieldError) -> String {
    match error.error {
        FormError::NotAWholeNumber => strings::enter_a_whole_number(match error.field {
            AutoClickerField::Hours => strings::HOURS,
            AutoClickerField::Minutes => strings::MINUTES,
            AutoClickerField::Seconds => strings::SECONDS,
            AutoClickerField::Milliseconds => strings::MILLISECONDS,
            AutoClickerField::IntervalJitter => strings::INTERVAL_VARIATION,
            AutoClickerField::RepeatCount => strings::REPEAT_COUNT,
            AutoClickerField::X => strings::X,
            AutoClickerField::Y => strings::Y,
            AutoClickerField::PositionJitter => strings::POSITION_VARIATION,
        }),
        FormError::IntervalTooShort => strings::INTERVAL_TOO_SHORT.to_string(),
        FormError::IntervalTooLong => strings::INTERVAL_TOO_LONG.to_string(),
        FormError::JitterTooLarge => strings::VARIATION_TOO_LARGE.to_string(),
        FormError::RepeatCountTooSmall => strings::REPEAT_COUNT_TOO_SMALL.to_string(),
    }
}
