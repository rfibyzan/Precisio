//! The list of steps: a child window that draws only the rows in view, so a long recording stays light. It looks
//! after scrolling, and after the keys and the mouse that move the selection. The page has the commands.

use std::cell::{Cell, RefCell};
use std::rc::Rc;

use precisio_core::macros::{
    CardText, HoldTarget, MacroDocument, MacroEditor, Step, StepKind, StepPath, StepRow, Toward, count_steps,
    held_input, sentence,
};
use precisio_core::text::group;
use precisio_core::view::{NavigationKey, RowStack, ScrollHandle, list_target, reveal};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{BeginPaint, EndPaint, PAINTSTRUCT};
use windows_sys::Win32::System::SystemServices::MK_LBUTTON;
use windows_sys::Win32::UI::HiDpi::GetSystemMetricsForDpi;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::*;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::strings;
use crate::ui::{
    Align, Canvas, CapSize, Icon, MousePart, Palette, Rect, Sign, Type, Ui, draw_chord, draw_mouse, name_changed, ui,
    win,
};

const CLASS: &str = "Precisio.Steps";

/// What the list tells the window, in `WM_COMMAND`.
pub const SELECTED: u32 = 0x200;
pub const EDITED: u32 = 0x201;
/// The menu of the selected rows is wanted at [`StepList::menu_place`].
pub const MENU: u32 = 0x202;

/// Where the list is in the window.
const AREA: Rect = Rect::new(0.0, 124.0, 440.0, 300.0);
const HEIGHT: i32 = AREA.h as i32;

// The rest in whole design pixels, from the left edge of the window and the top of the content.
const CARD: i32 = 40;
const END: i32 = 20;
const GAP: i32 = 5;
const ABOVE: i32 = 4;
const BELOW: i32 = 8;
/// More of it when the sideways scroll bar lies there.
const BELOW_WITH_BAR: i32 = 16;
/// Where the step numbers end, and where the cards begin and end. Six figures need more room.
const NUMBERS_END: i32 = 34;
const CARDS: i32 = 50;
const CARDS_END: i32 = 418;
const INDENT: i32 = 28;
/// Cards nested too deep for this do not get narrower: they go past the edge, and the list scrolls sideways.
const LEAST_CARD: i32 = 248;
/// From the left edge of a card to the line that ties the steps of the block to it.
const RAIL: i32 = 13;
/// Both scroll bars: this wide, on a track this far from the ends of the list.
const BAR: f32 = 4.0;
const BAR_X: f32 = 424.0;
const BAR_MARGIN: f32 = 6.0;
const LEAST_HANDLE: f32 = 24.0;

/// Scrolls while something is dragged to the edge.
const DRAG_TIMER: usize = 1;
const DRAG_STEP: i32 = 24;

pub type Document = Rc<RefCell<MacroDocument>>;

/// What a mouse button is doing in the list.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
enum Press {
    #[default]
    None,
    /// On a row. Inside a selection of several it selects the row only on release, so that all can be dragged.
    Row {
        row: usize,
        at: (i32, i32),
        selects: bool,
        dragging: bool,
    },
    /// Extended the selection; nothing to drag.
    Extended,
    Right,
    /// On the handle of a scroll bar, this far from its start.
    Bar {
        sideways: bool,
        grip: f32,
    },
}

pub struct StepList {
    pub hwnd: HWND,
    document: Document,
    rows: RefCell<RowStack>,
    /// How much further right everything is, for long step numbers.
    shift: Cell<i32>,
    deepest: Cell<i32>,
    scroll: Cell<i32>,
    /// How far the cards are scrolled sideways. The step numbers stay.
    side: Cell<i32>,
    playing: Cell<Option<StepPath>>,
    playing_row: Cell<Option<usize>>,
    press: Cell<Press>,
    /// While dragging: the steps go on the line above this row.
    drop: Cell<Option<usize>>,
    menu_place: Cell<(i32, i32)>,
}

thread_local!(static LIST: Cell<Option<&'static StepList>> = const { Cell::new(None) });

/// Whether a row can be folded: a block, or the first of a run of moves.
pub fn is_foldable(row: &StepRow, step: &Step) -> bool {
    (matches!(step, Step::Block(_)) && !row.is_block_end) || row.run.is_some()
}

impl StepList {
    pub fn new(ui: &Ui, document: Document) -> &'static StepList {
        win::register_class(CLASS, IDC_ARROW, Some(procedure));
        let hwnd = win::create_child(ui.window, CLASS, strings::STEPS, WS_TABSTOP | WS_GROUP, 0xFFFC);
        let list = Box::leak(Box::new(StepList {
            hwnd,
            document,
            rows: RefCell::default(),
            shift: Cell::new(0),
            deepest: Cell::new(0),
            scroll: Cell::new(0),
            side: Cell::new(0),
            playing: Cell::new(None),
            playing_row: Cell::new(None),
            press: Cell::default(),
            drop: Cell::new(None),
            menu_place: Cell::default(),
        }));
        LIST.set(Some(list));
        list
    }

    pub fn place(&self) {
        win::place(self.hwnd, &AREA.physical(ui().scale()));
        win::invalidate(self.hwnd);
    }

    pub fn show(&self, visible: bool) {
        if !visible {
            self.end_press();
        }

        if win::is_visible(self.hwnd) != visible {
            win::show(self.hwnd, visible);
        }
    }

    pub fn menu_place(&self) -> (i32, i32) {
        self.menu_place.get()
    }

    /// After any change to the macro or its selection: lays the rows out again and shows the selected one.
    pub fn refresh(&self) {
        self.measure();
        self.moved();
    }

    /// Goes to the top, for another macro.
    pub fn rewind(&self) {
        self.scroll.set(0);
        self.side.set(0);
        self.playing.set(None);
    }

    /// Marks the step that is playing and scrolls to it. Not sideways: steps at different levels follow each other
    /// quickly, and the list would keep swinging.
    pub fn set_playing(&self, path: Option<StepPath>) {
        self.playing.set(path);
        let row = path.and_then(|path| self.document.borrow().editor.row_of(&path));
        if self.playing_row.replace(row) != row {
            if let Some(row) = row {
                self.reveal_row(row);
            }

            win::invalidate(self.hwnd);
        }
    }

    fn measure(&self) {
        let widest = {
            let document = self.document.borrow();
            let editor = &document.editor;
            let deepest = editor.rows().iter().map(StepRow::depth).max().unwrap_or(0);
            self.deepest.set(deepest as i32);
            group(count_steps(editor.steps()) as i64)
        };
        let width = ui().measure(|c| c.width(&widest, Type::TINY_STRONG)).ceil() as i32;
        self.shift.set((width + 4 - NUMBERS_END).max(0));
        let below = if self.overflow() > 0 { BELOW_WITH_BAR } else { BELOW };
        let document = self.document.borrow();
        let heights = document.editor.rows().iter().map(|row| if row.is_block_end { END } else { CARD });
        self.rows.replace(RowStack::new(heights, GAP, ABOVE, below));
        let playing = self.playing.get().and_then(|path| document.editor.row_of(&path));
        self.playing_row.set(playing);
    }

    // ----- Where things are

    fn card_left(&self, depth: usize) -> i32 {
        CARDS + self.shift.get() + INDENT * depth as i32 - self.side.get()
    }

    fn card_right(&self, depth: usize) -> i32 {
        (CARDS_END - self.side.get()).max(self.card_left(depth) + LEAST_CARD)
    }

    /// How far cards go past the edge.
    fn overflow(&self) -> i32 {
        (CARDS + self.shift.get() + INDENT * self.deepest.get() + LEAST_CARD - CARDS_END).max(0)
    }

    /// A card, in the pixels the window is drawn with.
    fn card(&self, row: &StepRow, top: i32) -> Rect {
        let (left, right) = (self.card_left(row.depth()), self.card_right(row.depth()));
        let y = AREA.y + (top - self.scroll.get()) as f32;
        Rect::new(left as f32, y, (right - left) as f32, CARD as f32)
    }

    fn vertical_track() -> f32 {
        AREA.h - 2.0 * BAR_MARGIN
    }

    fn sideways_track(&self) -> f32 {
        (CARDS_END - CARDS - self.shift.get()) as f32
    }

    fn handle(&self) -> Option<ScrollHandle> {
        let content = self.rows.borrow().height();
        ScrollHandle::new(self.scroll.get(), HEIGHT, content, Self::vertical_track(), LEAST_HANDLE)
    }

    fn sideways_handle(&self) -> Option<ScrollHandle> {
        let (view, track) = (CARDS_END - CARDS - self.shift.get(), self.sideways_track());
        ScrollHandle::new(self.side.get(), view, view + self.overflow(), track, LEAST_HANDLE)
    }

    /// A point of the list in design pixels: `x` as in the window, `y` from the top of the list.
    fn design(&self, (x, y): (i32, i32)) -> (f32, f32) {
        (x as f32 / ui().scale(), y as f32 / ui().scale())
    }

    fn row_at(&self, y: f32) -> Option<usize> {
        self.rows.borrow().row_at(y.floor() as i32 + self.scroll.get())
    }

    // ----- Scrolling

    fn scroll_to(&self, offset: i32) {
        let most = (self.rows.borrow().height() - HEIGHT).max(0);
        let offset = offset.clamp(0, most);
        if self.scroll.replace(offset) != offset {
            win::invalidate(self.hwnd);
        }
    }

    fn scroll_sideways_to(&self, offset: i32) {
        let offset = offset.clamp(0, self.overflow());
        if self.side.replace(offset) != offset {
            win::invalidate(self.hwnd);
        }
    }

    fn reveal_row(&self, row: usize) {
        let (start, end) = self.rows.borrow().surroundings(row);
        self.scroll_to(reveal(self.scroll.get(), HEIGHT, start, end));
    }

    /// Shows the active row and says it to screen readers: they read the name of the window with the focus.
    fn moved(&self) {
        let (active, depth, name) = {
            let document = self.document.borrow();
            let editor = &document.editor;
            match editor.selected_rows() {
                None => (None, 0, strings::STEPS.to_string()),
                Some(rows) => {
                    let row = &editor.rows()[rows.active];
                    let name = if editor.is_several() {
                        strings::steps_selected(editor.selected_count())
                    } else {
                        sentence(row, editor.step(row))
                    };
                    (Some(rows.active), row.depth(), name)
                }
            }
        };
        match active {
            Some(row) => {
                self.reveal_row(row);
                let start = INDENT * depth as i32;
                let end = self.card_right(depth) + self.side.get() - CARDS - self.shift.get();
                let view = CARDS_END - CARDS - self.shift.get();
                self.scroll_sideways_to(reveal(self.side.get(), view, start, end));
            }
            None => {
                self.scroll_to(self.scroll.get());
                self.scroll_sideways_to(self.side.get());
            }
        }

        if win::text_of(self.hwnd) != name {
            win::set_text(self.hwnd, &name);
            name_changed(self.hwnd);
        }

        win::invalidate(self.hwnd);
    }

    // ----- Changing the selection

    fn tell(&self, code: u32) {
        win::send(ui().window, WM_COMMAND, (code as usize) << 16 | 0xFFFC, self.hwnd as LPARAM);
    }

    /// Does something to the selection, shows it and tells the window.
    fn change(&self, change: impl FnOnce(&mut MacroEditor)) {
        change(&mut self.document.borrow_mut().editor);
        self.moved();
        self.tell(SELECTED);
    }

    fn select(&self, row: usize) {
        let is_selected = {
            let document = self.document.borrow();
            let editor = &document.editor;
            !editor.is_several() && editor.selected_rows().is_some_and(|rows| rows.active == row)
        };
        if is_selected {
            self.moved();
        } else {
            self.change(|editor| editor.select(row));
        }
    }

    /// Folds or unfolds a block or a run of moves. While nothing is selected it stays that way, so that looking
    /// into a block does not open its settings.
    pub fn toggle_fold(&self, row: usize) {
        {
            let editor = &mut self.document.borrow_mut().editor;
            let nothing = editor.selected_rows().is_none();
            let folded = editor.rows()[row].is_folded;
            editor.select(row);
            editor.set_folded(!folded);
            if nothing {
                editor.clear_selection();
            }
        }
        self.measure();
        self.moved();
        self.tell(SELECTED);
    }

    /// Whether the list took care of a key.
    fn key(&self, key: VIRTUAL_KEY) -> bool {
        let shift = win::is_down(VK_SHIFT);
        let (active, count) = {
            let document = self.document.borrow();
            (document.editor.selected_rows().map(|rows| rows.active), document.editor.rows().len())
        };
        let target = match (key, active) {
            (VK_UP | VK_DOWN, Some(_)) if shift => {
                let toward = if key == VK_UP { Toward::Up } else { Toward::Down };
                let extended = self.document.borrow_mut().editor.extend(toward);
                if extended {
                    self.change(|_| {});
                } else {
                    win::beep();
                }

                return true;
            }
            (VK_LEFT, Some(row)) => {
                self.fold_or_leave(row);
                return true;
            }
            (VK_RIGHT, Some(row)) => {
                self.unfold_or_enter(row);
                return true;
            }
            (VK_UP, _) => NavigationKey::Up,
            (VK_DOWN, _) => NavigationKey::Down,
            (VK_HOME, _) => NavigationKey::Home,
            (VK_END, _) => NavigationKey::End,
            (VK_PRIOR, _) => NavigationKey::PageUp,
            (VK_NEXT, _) => NavigationKey::PageDown,
            _ => return false,
        };
        let page = (HEIGHT / (CARD + GAP)) as usize;
        if let Some(row) = list_target(target, active, count, page) {
            self.select(row);
        }

        true
    }

    /// Left: folds the block, or goes to what the row is in, as the tree in Explorer does.
    fn fold_or_leave(&self, row: usize) {
        let (folds, goes_to) = {
            let document = self.document.borrow();
            let editor = &document.editor;
            let at = &editor.rows()[row];
            let folds = is_foldable(at, editor.step(at)) && !at.is_folded;
            let around = if at.is_block_end { Some(at.path) } else { at.path.split_last().map(|(around, _)| around) };
            (folds, around.filter(|path| path.level() > 0).and_then(|path| editor.row_of(&path)))
        };
        if folds {
            self.toggle_fold(row);
            return;
        }

        // A step in an open run of moves folds the run.
        let folded = self.document.borrow_mut().editor.set_folded(true);
        if folded {
            self.measure();
            self.change(|_| {});
        } else if let Some(row) = goes_to {
            self.select(row);
        }
    }

    /// Right: unfolds the block, or goes to its first step.
    fn unfold_or_enter(&self, row: usize) {
        let (foldable, folded, has_next) = {
            let document = self.document.borrow();
            let editor = &document.editor;
            let at = &editor.rows()[row];
            (is_foldable(at, editor.step(at)), at.is_folded, row + 1 < editor.rows().len())
        };
        if foldable && folded {
            self.toggle_fold(row);
        } else if foldable && has_next {
            self.select(row + 1);
        }
    }

    // ----- The mouse

    fn left_down(&self, at: (i32, i32), shift: bool) {
        let (x, y) = self.design(at);
        // The row under the pointer, before the focus moves: a field that loses it applies its value, and that
        // scrolls back to the step it changed.
        let hit = self.row_at(y);
        win::focus(self.hwnd);
        if self.press_bar(x, y) {
            return;
        }

        let Some(row) = hit.filter(|&row| row < self.document.borrow().editor.rows().len()) else { return };
        let (on_mark, in_selection) = {
            let document = self.document.borrow();
            let editor = &document.editor;
            let line = &editor.rows()[row];
            let card = self.card_left(line.depth()) as f32;
            let on_mark = is_foldable(line, editor.step(line)) && x >= card - 16.0 && x < card + 4.0;
            let in_selection = editor.is_several()
                && editor.selected_rows().is_some_and(|rows| (rows.first..=rows.last).contains(&row));
            (on_mark && (self.side.get() == 0 || x >= self.numbers_edge()), in_selection)
        };
        if on_mark {
            self.toggle_fold(row);
            return;
        }

        self.capture();
        if shift {
            self.press.set(Press::Extended);
            self.change(|editor| editor.extend_to(row));
            return;
        }

        self.press.set(Press::Row { row, at, selects: in_selection, dragging: false });
        if !in_selection {
            self.select(row);
        }
    }

    /// Starts dragging a scroll bar. A press beside its handle brings the handle there first.
    fn press_bar(&self, x: f32, y: f32) -> bool {
        let (sideways, along, handle) = if (BAR_X - 4.0..BAR_X + BAR + 6.0).contains(&x) {
            (false, y - BAR_MARGIN, self.handle())
        } else if y >= AREA.h - 11.0 {
            (true, x - (CARDS + self.shift.get()) as f32, self.sideways_handle())
        } else {
            return false;
        };
        let Some(handle) = handle else { return false };
        let on_handle = along >= handle.start && along <= handle.start + handle.length;
        let grip = if on_handle { along - handle.start } else { handle.length / 2.0 };
        self.capture();
        self.press.set(Press::Bar { sideways, grip });
        self.drag_bar(x, y);
        true
    }

    fn drag_bar(&self, x: f32, y: f32) {
        let Press::Bar { sideways, grip } = self.press.get() else { return };
        if sideways {
            let start = x - (CARDS + self.shift.get()) as f32 - grip;
            let (view, track) = (CARDS_END - CARDS - self.shift.get(), self.sideways_track());
            self.scroll_sideways_to(ScrollHandle::offset_at(start, view, view + self.overflow(), track, LEAST_HANDLE));
        } else {
            let content = self.rows.borrow().height();
            let start = y - BAR_MARGIN - grip;
            self.scroll_to(ScrollHandle::offset_at(start, HEIGHT, content, Self::vertical_track(), LEAST_HANDLE));
        }
    }

    fn capture(&self) {
        // SAFETY: a window of ours.
        unsafe { SetCapture(self.hwnd) };
    }

    fn mouse_moved(&self, point: (i32, i32)) {
        let (x, y) = self.design(point);
        match self.press.get() {
            Press::Bar { .. } => self.drag_bar(x, y),
            Press::Row { row, at, selects, dragging } => {
                if !dragging {
                    let dpi = (ui().scale() * 96.0).round() as u32;
                    // SAFETY: takes and returns plain numbers.
                    let least =
                        unsafe { (GetSystemMetricsForDpi(SM_CXDRAG, dpi), GetSystemMetricsForDpi(SM_CYDRAG, dpi)) };
                    if (point.0 - at.0).abs() < least.0 && (point.1 - at.1).abs() < least.1 {
                        return;
                    }

                    self.press.set(Press::Row { row, at, selects, dragging: true });
                    // SAFETY: the list handles the timer.
                    unsafe { SetTimer(self.hwnd, DRAG_TIMER, 50, None) };
                }

                self.aim(y);
            }
            _ => {}
        }
    }

    /// Marks the line nearest to the pointer, where a drop would go.
    fn aim(&self, y: f32) {
        let line = self.rows.borrow().line_near(y.floor() as i32 + self.scroll.get());
        if self.drop.replace(Some(line)) != Some(line) {
            win::invalidate(self.hwnd);
        }
    }

    fn drag_timer(&self) {
        let cursor = win::cursor();
        let origin = win::to_screen(self.hwnd, (0, 0));
        let (_, y) = self.design((cursor.x - origin.0, cursor.y - origin.1));
        let edge = CARD as f32 / 2.0;
        let step = if y < edge {
            -DRAG_STEP
        } else if y > AREA.h - edge {
            DRAG_STEP
        } else {
            return;
        };
        self.scroll_to(self.scroll.get() + step);
        self.aim(y);
    }

    /// Ends whatever a mouse button was doing. Forgotten first: releasing the capture sends a message.
    fn end_press(&self) -> (Press, Option<usize>) {
        let ended = (self.press.take(), self.drop.take());
        // SAFETY: a window of ours.
        unsafe {
            KillTimer(self.hwnd, DRAG_TIMER);
            if GetCapture() == self.hwnd {
                ReleaseCapture();
            }
        }
        if ended.1.is_some() {
            win::invalidate(self.hwnd);
        }

        ended
    }

    fn left_up(&self) {
        match self.end_press() {
            (Press::Row { dragging: true, .. }, Some(line)) => {
                let moved = self.document.borrow_mut().editor.move_to(line);
                if moved {
                    self.tell(EDITED);
                }
            }
            (Press::Row { row, selects: true, .. }, _) => self.select(row),
            _ => {}
        }
    }

    fn is_dragging_without_button(&self, held: WPARAM) -> bool {
        let is_left = matches!(self.press.get(), Press::Row { .. } | Press::Bar { .. } | Press::Extended);
        is_left && held as u32 & MK_LBUTTON == 0
    }

    pub fn is_dragging(&self) -> bool {
        matches!(self.press.get(), Press::Row { dragging: true, .. })
    }

    fn right_down(&self, at: (i32, i32)) {
        let hit = self.row_at(self.design(at).1);
        win::focus(self.hwnd);
        self.press.set(Press::Right);
        self.capture();
        // Inside the selection it keeps it, so that the menu is about all of it.
        let outside = hit.filter(|row| {
            let document = self.document.borrow();
            !document.editor.selected_rows().is_some_and(|rows| (rows.first..=rows.last).contains(row))
        });
        if let Some(row) = outside {
            self.select(row);
        }
    }

    fn right_up(&self, at: (i32, i32)) {
        self.end_press();
        let area = win::client_rect(self.hwnd);
        let inside = at.0 >= 0 && at.1 >= 0 && at.0 < area.right && at.1 < area.bottom;
        if inside && self.row_at(self.design(at).1).is_some() {
            self.open_menu(win::to_screen(self.hwnd, at));
        }
    }

    /// The point of the screen under the active row, for a menu that a key opens.
    pub fn below_active(&self) -> Option<(i32, i32)> {
        let place = {
            let document = self.document.borrow();
            let rows = document.editor.selected_rows()?;
            let left = self.card_left(document.editor.rows()[rows.active].depth()).max(CARDS);
            (left as f32, (self.rows.borrow().bottom(rows.active) - self.scroll.get()) as f32)
        };
        let scale = ui().scale();
        Some(win::to_screen(self.hwnd, ((place.0 * scale) as i32, (place.1 * scale) as i32)))
    }

    fn open_menu(&self, place: (i32, i32)) {
        if self.document.borrow().editor.selected_rows().is_some() {
            self.menu_place.set(place);
            self.tell(MENU);
        }
    }

    // ----- Drawing

    fn paint(&self) {
        let ui = ui();
        let mut paint = PAINTSTRUCT::default();
        // SAFETY: `paint` is ours, and the painting ends below.
        let dc = unsafe { BeginPaint(self.hwnd, &mut paint) };
        Canvas::buffered(dc, &AREA.physical(ui.scale()), (0, 0), ui.scale(), &ui.fonts(), |c| self.draw(c));
        // SAFETY: ends the painting begun above.
        unsafe { EndPaint(self.hwnd, &paint) };
    }

    /// Where the column of numbers ends, which the cards go under.
    fn numbers_edge(&self) -> f32 {
        (NUMBERS_END + self.shift.get() + 4) as f32
    }

    fn draw(&self, c: &Canvas) {
        let p = &ui().palette();
        c.fill(AREA, p.page);
        let document = self.document.borrow();
        let editor = &document.editor;
        let focused = win::focused() == self.hwnd && ui().shows_focus();
        let selected = editor.selected_rows();
        if editor.rows().is_empty() {
            draw_empty(c, p);
        }

        let stack = self.rows.borrow();
        let scroll = self.scroll.get();
        let first = stack.first_below(scroll);
        let in_view = || (first..editor.rows().len()).take_while(|&row| stack.top(row) < scroll + HEIGHT);
        let is_selected = |row| selected.is_some_and(|rows| (rows.first..=rows.last).contains(&row));
        for index in in_view() {
            let row = &editor.rows()[index];
            let after_header = index.checked_sub(1).map(|before| &editor.rows()[before]);
            self.draw_rails(c, p, row, after_header, stack.top(index));
            let state = RowState {
                selected: is_selected(index),
                playing: self.playing_row.get() == Some(index),
                focused: focused && selected.is_some_and(|rows| rows.active == index),
            };
            let card = self.card(row, stack.top(index));
            if row.is_block_end {
                self.draw_end(c, p, row, editor.step(row), card, state);
            } else {
                draw_card(c, p, row, editor.step(row), card, state);
            }
        }

        if let Some(line) = self.drop.get() {
            self.draw_drop_line(c, p, editor, &stack, line);
        }

        if self.side.get() > 0 {
            let edge = self.numbers_edge();
            c.fill(Rect::new(0.0, AREA.y, edge, AREA.h), p.page);
            c.vertical_line(edge, AREA.y, AREA.h, p.line);
        }

        for index in in_view().filter(|&index| !editor.rows()[index].is_block_end) {
            let y = AREA.y + (stack.top(index) - scroll) as f32;
            let right = (NUMBERS_END + self.shift.get()) as f32;
            if self.playing_row.get() == Some(index) {
                Icon::Play.draw(c, right - 13.0, y + 13.0, 14.0, p.green);
                continue;
            }

            let (style, ink) = if is_selected(index) { (Type::TINY_STRONG, p.blue) } else { (Type::TINY, p.muted) };
            let number = group(editor.rows()[index].number as i64);
            c.text(&number, Rect::new(0.0, y, right, CARD as f32), style, ink, Align::Right);
        }

        self.draw_bars(c, p);
        if focused && selected.is_none() {
            c.outline(Rect::new(12.0, AREA.y + 2.0, AREA.w - 16.0, AREA.h - 6.0), 8.0, 2.0, p.ink);
        }
    }

    /// The lines that tie steps to the blocks they are in, for one row and the gap above it.
    fn draw_rails(&self, c: &Canvas, p: &Palette, row: &StepRow, before: Option<&StepRow>, top: i32) {
        let y = top - self.scroll.get();
        let is_end = row.is_block_end;
        let levels = row.depth() + usize::from(is_end);
        for level in 0..levels {
            // Under a block's own card the line begins a little lower, so that it does not touch the card.
            let own_card = before.is_some_and(|before| before.depth() == level && !before.is_block_end);
            let from = if own_card && level + 1 == levels { y - 1 } else { y - GAP };
            let until = if is_end { if level == row.depth() { y + END / 2 + 1 } else { y + END } } else { y + CARD };
            let x = (self.card_left(level) + RAIL) as f32;
            c.fill(Rect::new(x, AREA.y + from as f32, 2.0, (until - from) as f32), p.control);
        }
    }

    /// Where a block ends: its line turns into a few quiet words.
    fn draw_end(&self, c: &Canvas, p: &Palette, row: &StepRow, step: &Step, card: Rect, state: RowState) {
        let middle = card.y + (END / 2) as f32;
        let text = CardText::new(row, step).action;
        let left = card.x + INDENT as f32;
        if state.selected {
            let width = c.width(text, Type::TINY_STRONG) + 16.0;
            let label = Rect::new(left, card.y, width, END as f32);
            c.round_box(label, 6.0, p.soft, 2.0, p.blue);
            if state.focused {
                c.outline(label.inset(-4.0), 9.0, 2.0, p.ink);
            }
        }

        c.fill(Rect::new(card.x + RAIL as f32, middle - 1.0, 10.0, 2.0), p.control);
        let (style, ink) = if state.selected { (Type::TINY_STRONG, p.ink) } else { (Type::TINY, p.muted) };
        c.text_at(text, left + 8.0, middle, style, ink);
    }

    /// Where dragged steps would go, as far in as they would be there.
    fn draw_drop_line(&self, c: &Canvas, p: &Palette, editor: &MacroEditor, stack: &RowStack, line: usize) {
        let row = editor.rows().get(line);
        let depth = row.map_or(0, |row| row.depth() + usize::from(row.is_block_end));
        let y = match row {
            Some(_) => stack.top(line) - GAP / 2 - 2,
            None => stack.bottom(line - 1) + GAP / 2 - 1,
        } - self.scroll.get();
        let (left, right) = (self.card_left(depth), self.card_right(depth));
        let y = AREA.y + y.max(0) as f32;
        c.circle(left as f32, y + 1.0, 3.0, p.blue);
        c.fill(Rect::new(left as f32, y, (right - left) as f32, 2.0), p.blue);
    }

    fn draw_bars(&self, c: &Canvas, p: &Palette) {
        if let Some(handle) = self.handle() {
            let y = AREA.y + BAR_MARGIN + handle.start;
            c.round(Rect::new(BAR_X, y, BAR, handle.length), BAR / 2.0, p.scroll_bar);
        }

        if let Some(handle) = self.sideways_handle() {
            let x = (CARDS + self.shift.get()) as f32 + handle.start;
            let bar = Rect::new(x, AREA.bottom() - 7.0, handle.length, BAR);
            // On a strip of the page, so that it does not lie across a card.
            c.fill(Rect::new(0.0, AREA.bottom() - 10.0, AREA.w, 10.0), p.page);
            c.round(bar, BAR / 2.0, p.scroll_bar);
        }
    }
}

#[derive(Clone, Copy)]
struct RowState {
    selected: bool,
    playing: bool,
    focused: bool,
}

fn draw_card(c: &Canvas, p: &Palette, row: &StepRow, step: &Step, card: Rect, state: RowState) {
    let (_, middle) = card.center();
    if is_foldable(row, step) {
        let mark = if row.is_folded { Icon::ChevronRight } else { Icon::ChevronDown };
        mark.draw(c, card.x - 13.0, middle - 6.0, 12.0, p.muted);
    }

    let (fill, width, line) = match state {
        RowState { selected: true, .. } => (p.soft, 2.0, p.blue),
        RowState { playing: true, .. } => (p.green_soft, 1.5, p.green),
        _ => (p.pane, 1.0, p.line),
    };
    c.round_box(card, 8.0, fill, width, line);
    if state.focused {
        c.outline(card.inset(-4.0), 11.0, 2.0, p.ink);
    }

    let text = CardText::new(row, step);
    let style = if state.selected { Type::STRONG } else { Type::BODY };
    let right = card.right() - 14.0;
    let action = right - c.width(text.action, style);
    let (x, y) = (card.x + 8.0, card.y + 7.0);
    let end = match held_input(row, step) {
        Some(HoldTarget::Keys(keys)) => {
            let room = action - 10.0;
            let size = CapSize::fitting(c, &keys, room - x);
            draw_chord(c, &keys, x, y + (CapSize::KEY.height - size.height) / 2.0, room, size, &p.cap)
        }
        Some(HoldTarget::Mouse { button, .. }) => Sign::button(button).draw(c, x, y, &p.cap),
        None => match step {
            Step::Scroll { direction, .. } => Sign::Mouse(MousePart::Wheel(*direction)),
            _ => Sign::of(StepKind::of(step)),
        }
        .draw(c, x, y, &p.cap),
    };
    c.text(text.action, Rect::new(action - 4.0, card.y, right - action + 4.0, card.h), style, p.ink, Align::Right);
    let details = Rect::new(end + 11.0, card.y, action - 10.0 - end - 11.0, card.h);
    if details.w >= 24.0 {
        c.text(&text.details, details, Type::SMALL, p.muted, Align::Left);
    }
}

/// What a macro is made of, and how to begin one.
fn draw_empty(c: &Canvas, p: &Palette) {
    let middle = 226.0;
    for i in 0..3 {
        let cap = Rect::new(middle - 78.0 + 54.0 * i as f32, 196.0, 46.0, 44.0);
        c.round(cap, 8.0, p.cap.edge);
        let face = Rect { h: cap.h - 4.0, ..cap };
        c.round_box(face, 8.0, p.cap.face, 1.0, p.cap.line);
        let (x, y) = face.center();
        match i {
            0 => c.text("F", face, Type::ACTION, p.cap.ink, Align::Center),
            1 => {
                draw_mouse(c, x, y, 24.0, MousePart::Button(precisio_core::input::MouseButton::Left), 1.5, p.cap.ink);
            }
            _ => Icon::Clock.draw(c, x - 10.0, y - 10.0, 20.0, p.cap.ink),
        }
    }

    let line = |y: f32| Rect::new(24.0, y - 12.0, 404.0, 24.0);
    c.text(strings::NO_STEPS, line(272.0), Type::HEADING, p.ink, Align::Center);
    for (text, y) in strings::NO_STEPS_HELP.into_iter().zip([298.0, 318.0]) {
        c.text(text, line(y), Type::BODY, p.muted, Align::Center);
    }
}

unsafe extern "system" fn procedure(hwnd: HWND, message: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let Some(list) = LIST.get().filter(|list| list.hwnd == hwnd) else {
        // SAFETY: passes the message on as it came.
        return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) };
    };
    let turned = win::high_word(wparam) as u16 as i16 as i32;
    match message {
        WM_PAINT => list.paint(),
        WM_ERASEBKGND => return 1,
        // While dragging also Esc, which cancels it; and letters, which would beep.
        WM_GETDLGCODE => {
            let keys = if list.is_dragging() { DLGC_WANTALLKEYS } else { DLGC_WANTARROWS };
            return (keys | DLGC_WANTCHARS) as LRESULT;
        }
        WM_SETFOCUS | WM_KILLFOCUS => win::invalidate(hwnd),
        WM_LBUTTONDOWN | WM_LBUTTONDBLCLK if list.press.get() == Press::None => {
            list.left_down(win::point_of(lparam), win::is_down(VK_SHIFT));
        }
        // The button came up where the list did not hear of it: nothing is dragged any more.
        WM_MOUSEMOVE if list.is_dragging_without_button(wparam) => drop(list.end_press()),
        WM_MOUSEMOVE => list.mouse_moved(win::point_of(lparam)),
        WM_LBUTTONUP if list.press.get() != Press::Right => list.left_up(),
        WM_RBUTTONDOWN if list.press.get() == Press::None => list.right_down(win::point_of(lparam)),
        WM_RBUTTONUP if list.press.get() == Press::Right => list.right_up(win::point_of(lparam)),
        // Another window took the mouse: a drag ends without a drop.
        WM_CAPTURECHANGED if list.press.get() != Press::None => drop(list.end_press()),
        WM_KEYDOWN if list.is_dragging() => {
            if wparam as VIRTUAL_KEY == VK_ESCAPE {
                list.end_press();
            }
        }
        WM_KEYDOWN if list.key(wparam as VIRTUAL_KEY) => {}
        WM_CHAR => {}
        WM_TIMER if wparam == DRAG_TIMER => list.drag_timer(),
        // The mouse opens the menu itself, when the button comes up.
        WM_CONTEXTMENU => {
            if lparam == -1
                && let Some(place) = list.below_active()
            {
                list.open_menu(place);
            }
        }
        // Touchpads turn the wheel by small parts of a notch.
        WM_MOUSEWHEEL if win::is_down(VK_SHIFT) => {
            list.scroll_sideways_to(list.side.get() - turned * 3 * INDENT / 120);
        }
        WM_MOUSEWHEEL => list.scroll_to(list.scroll.get() - turned * 3 * (CARD + GAP) / 120),
        WM_MOUSEHWHEEL => list.scroll_sideways_to(list.side.get() + turned * 3 * INDENT / 120),
        // SAFETY: passes the message on as it came.
        _ => return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) },
    }

    0
}
