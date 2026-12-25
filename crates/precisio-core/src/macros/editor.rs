use std::collections::VecDeque;
use std::sync::Arc;

use super::edit::Edit;
use super::rows::{MoveRun, StepRow, rows};
use super::{BlockKind, Step, StepPath, View};

/// The editor's model: the steps, the rows it shows, the selection, and the editing commands with undo and redo.
///
/// The selection is one step, or consecutive steps in one list; a selected block takes its rows down to its closing
/// row. Every command but [`MacroEditor::set`] acts on the whole selection. Commands return whether they did
/// anything.
#[derive(Debug)]
pub struct MacroEditor {
    /// Shared with a macro that is playing, which keeps the steps it started with.
    steps: Arc<Vec<Step>>,
    rows: Vec<StepRow>,
    selection: Option<Selection>,
    selected_rows: Option<SelectedRows>,
    undo: VecDeque<Entry>,
    redo: Vec<Entry>,
    version: u64,
    last_version: u64,
}

/// The selection as rows.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct SelectedRows {
    pub first: usize,
    /// The closing row when the selection ends with a block that is not folded.
    pub last: usize,
    /// The row selected or extended to last.
    pub active: usize,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Toward {
    Up,
    Down,
}

/// The steps from `anchor` to `active` in the list at `parent`.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
struct Selection {
    parent: StepPath,
    anchor: usize,
    active: usize,
    /// For a single block: its closing row is the active one.
    on_block_end: bool,
}

/// An edit in the history, with what was selected before and after it.
#[derive(Debug)]
struct Entry {
    edit: Edit,
    before: Option<Selection>,
    after: Option<Selection>,
    /// The version of the steps on the other side of the edit.
    version: u64,
}

impl Selection {
    fn span(parent: StepPath, first: usize, count: usize) -> Selection {
        Selection { parent, anchor: first, active: first + count - 1, on_block_end: false }
    }

    /// `None` for the macro as a whole.
    fn one(path: StepPath, on_block_end: bool) -> Option<Selection> {
        path.split_last().map(|(parent, index)| Selection { parent, anchor: index, active: index, on_block_end })
    }

    fn first(&self) -> usize {
        self.anchor.min(self.active)
    }

    fn last(&self) -> usize {
        self.anchor.max(self.active)
    }

    fn count(&self) -> usize {
        self.last() - self.first() + 1
    }

    fn at(&self, index: usize) -> StepPath {
        self.parent.child(index)
    }

    /// The same selection with its first step at `index` of the list at `parent`.
    fn moved_to(&self, parent: StepPath, index: usize) -> Selection {
        let first = self.first();
        Selection { parent, anchor: index + self.anchor - first, active: index + self.active - first, ..*self }
    }
}

impl MacroEditor {
    pub const UNDO_LIMIT: usize = 1000;

    /// Nothing is selected at first.
    pub fn new(steps: Vec<Step>) -> MacroEditor {
        MacroEditor {
            rows: rows(&steps),
            steps: Arc::new(steps),
            selection: None,
            selected_rows: None,
            undo: VecDeque::new(),
            redo: Vec::new(),
            version: 0,
            last_version: 0,
        }
    }

    pub fn steps(&self) -> &Arc<Vec<Step>> {
        &self.steps
    }

    pub fn rows(&self) -> &[StepRow] {
        &self.rows
    }

    /// The step of a row; for a closing row, its block.
    pub fn step(&self, row: &StepRow) -> &Step {
        row.path.step_in(&self.steps).expect("rows are built again after every change")
    }

    pub fn selected_rows(&self) -> Option<SelectedRows> {
        self.selected_rows
    }

    /// How many steps the selection holds in its list; a block counts once.
    pub fn selected_count(&self) -> usize {
        self.selection.map_or(0, |selected| selected.count())
    }

    /// Whether the selection is more than one step. A folded run of moves is one row, however many steps it holds.
    pub fn is_several(&self) -> bool {
        self.selection.is_some_and(|selected| {
            let run = self.folded_run(&selected.parent, selected.first());
            selected.count() > run.map_or(1, |run| run.count())
        })
    }

    /// The step whose settings can be changed: the only one selected, and not through its closing row.
    pub fn selected_step(&self) -> Option<&Step> {
        let selected = self.selection.filter(|selected| selected.count() == 1 && !selected.on_block_end)?;
        selected.at(selected.anchor).step_in(&self.steps)
    }

    /// Whether one block is selected, so that [`MacroEditor::unwrap_block`] can put its steps in its place.
    pub fn can_unwrap(&self) -> bool {
        self.selected_block().is_some()
    }

    pub fn can_undo(&self) -> bool {
        !self.undo.is_empty()
    }

    pub fn can_redo(&self) -> bool {
        !self.redo.is_empty()
    }

    /// A number for the steps as they are now: undo and redo bring back the number along with the steps.
    pub fn version(&self) -> u64 {
        self.version
    }

    /// The row that shows a step: its own, the folded run that holds it, or the folded block around it.
    pub fn row_of(&self, path: &StepPath) -> Option<usize> {
        path.step_in(&self.steps).map(|_| self.rows_of(path).0)
    }

    /// Selects the step of a row; a closing row stands for its block, and a folded run for all its steps.
    pub fn select(&mut self, row: usize) {
        let row = &self.rows[row];
        let selection = match &row.run {
            Some(run) if row.is_folded => {
                row.path.split_last().map(|(parent, _)| Selection::span(parent, run.first, run.count()))
            }
            _ => Selection::one(row.path, row.is_block_end),
        };
        self.show(selection);
    }

    /// Selects nothing. Commands on steps then do nothing, and new steps go to the end.
    pub fn clear_selection(&mut self) {
        self.show(None);
    }

    /// Selects from the step selected first to `row`. A row deeper in the same list brings the whole block it is
    /// in; a row outside that list is selected alone.
    pub fn extend_to(&mut self, row: usize) {
        let StepRow { path, is_block_end, .. } = self.rows[row];
        match self.selection {
            Some(selected) if path.is_under(&selected.parent) => {
                let level = selected.parent.level();
                let active = path.indices()[level] as usize;
                let on_block_end = is_block_end && active == selected.anchor && path.level() == level + 1;
                self.show(Some(Selection { on_block_end, ..self.reaching(selected, active) }));
            }
            _ => self.select(row),
        }
    }

    /// Moves the active end of the selection by one row of its list; a folded run is one row.
    pub fn extend(&mut self, toward: Toward) -> bool {
        let Some(selected) = self.selection else { return false };
        let (first, last) = self.ends(&selected.parent, selected.active);
        let next = match toward {
            Toward::Up => first.checked_sub(1),
            Toward::Down => Some(last + 1).filter(|&next| next < self.list(&selected.parent).len()),
        };
        let Some(next) = next else { return false };
        self.show(Some(self.reaching(selected, next)));
        true
    }

    /// Inserts steps after the selection, as the first steps of a selected block, or at the end when nothing is
    /// selected, and selects them.
    pub fn add(&mut self, steps: Vec<Step>) -> bool {
        let (parent, index) = match self.selection {
            None => (StepPath::ROOT, self.steps.len()),
            Some(selected) => match self.selected_step() {
                Some(Step::Block(_)) => (selected.at(selected.anchor), 0),
                _ => (selected.parent, selected.last() + 1),
            },
        };
        let at = parent.child(index);
        if steps.is_empty() || !steps.iter().all(|step| step.fits(at.level())) {
            return false;
        }

        let added = Selection::span(parent, index, steps.len());
        self.edit(Edit::Insert { at, steps }, |_| Some(added))
    }

    pub fn delete(&mut self) -> bool {
        let Some(selected) = self.selection else { return false };
        let edit = Edit::Remove { at: selected.at(selected.first()), count: selected.count() };
        self.edit(edit, |steps| selection_at_gap(steps, &selected))
    }

    /// Inserts a copy of the selected steps right after them and selects the copies.
    pub fn duplicate(&mut self) -> bool {
        let Some(selected) = self.selection else { return false };
        let steps = self.list(&selected.parent)[selected.first()..=selected.last()].to_vec();
        let next = selected.last() + 1;
        self.edit(Edit::Insert { at: selected.at(next), steps }, |_| Some(selected.moved_to(selected.parent, next)))
    }

    /// Moves the selection one row up or down: past an action, into the block there, or out of its own block.
    pub fn shift(&mut self, toward: Toward) -> bool {
        let Some(selected) = self.selection else { return false };
        let list = self.list(&selected.parent);
        let (first, next) = (selected.first(), selected.last() + 1);
        // Paths are as they are once the steps are out.
        let to = match toward {
            Toward::Up if first > 0 => match &list[first - 1] {
                Step::Block(block) => selected.at(first - 1).child(block.steps.len()),
                _ => selected.at(first - 1),
            },
            Toward::Down if next < list.len() => match &list[next] {
                Step::Block(_) => selected.at(first).child(0),
                _ => selected.at(first + 1),
            },
            _ => match selected.parent.split_last() {
                Some((outer, block)) => outer.child(if toward == Toward::Up { block } else { block + 1 }),
                None => return false,
            },
        };
        self.move_selected(selected, to)
    }

    /// Moves the selection to the line above a row: before that step, at the end of the block for a closing row,
    /// or to the very end for the number of rows. Does nothing for a line inside or next to the selection.
    pub fn move_to(&mut self, row: usize) -> bool {
        assert!(row <= self.rows.len(), "row {row} of {}", self.rows.len());
        let Some(selected) = self.selection else { return false };
        let line = match self.rows.get(row) {
            None => StepPath::ROOT.child(self.steps.len()),
            Some(row) if row.is_block_end => row.path.child(self.list(&row.path).len()),
            Some(row) => row.path,
        };

        let to = if line.is_under(&selected.parent) {
            // The line is in the selection's own list or in a block of it: account for the steps taken out.
            let level = selected.parent.level();
            let index = line.indices()[level] as usize;
            let in_same_list = line.level() == level + 1;
            if index >= selected.first() && (index <= selected.last() || (in_same_list && index == selected.last() + 1))
            {
                return false;
            }

            let index = if index > selected.last() { index - selected.count() } else { index };
            line.indices()[level + 1..].iter().fold(selected.at(index), |path, &inner| path.child(inner as usize))
        } else {
            line
        };
        self.move_selected(selected, to)
    }

    /// Gives the selected step new settings, as one entry in the history. A block keeps its steps, so `step` may
    /// come without them.
    pub fn set(&mut self, step: Step) -> bool {
        let Some(current) = self.selected_step() else { return false };
        let same = match (current, &step) {
            (Step::Block(current), Step::Block(new)) => current.kind == new.kind,
            (current, new) => {
                assert!(current.as_block().is_none() && new.as_block().is_none(), "a block stays a block");
                current == new
            }
        };
        let selection = self.selection;
        match selection {
            Some(selected) if !same => self.edit(Edit::Set { at: selected.at(selected.anchor), step }, |_| selection),
            _ => false,
        }
    }

    /// Folds or opens the block on the active row, or the run of moves the active step is in. A folded run is
    /// selected whole. Only the view changes, so this is not in the history.
    pub fn set_folded(&mut self, folded: bool) -> bool {
        let Some(selected) = self.selection else { return false };
        let list = self.list(&selected.parent);
        let (selection, run) = match &list[selected.active] {
            Step::Block(block) if block.folded.0 != folded => (Selection { on_block_end: false, ..selected }, None),
            Step::Block(_) => return false,
            _ => match MoveRun::at(list, selected.active) {
                Some(run) if run.open == folded => {
                    let whole = Selection::span(selected.parent, run.first, run.count());
                    (if folded { whole } else { selected }, Some(run))
                }
                _ => return false,
            },
        };

        let list = selected.parent.list_mut(Arc::make_mut(&mut self.steps));
        match run {
            Some(run) => open_run(list, &run, !folded),
            None => fold_block(&mut list[selected.active], folded),
        }

        self.rebuild(Some(selection));
        true
    }

    /// Puts the selected steps in a new block and selects the block.
    pub fn wrap(&mut self, kind: BlockKind) -> bool {
        let Some(selected) = self.selection else { return false };
        let at = selected.at(selected.first());
        // Inside the block the steps are one level deeper.
        let steps = &self.list(&selected.parent)[selected.first()..=selected.last()];
        if at.level() > super::MAX_DEPTH || !steps.iter().all(|step| step.fits(at.level() + 1)) {
            return false;
        }

        let edit = Edit::Wrap { at, count: selected.count(), kind, folded: View(false) };
        self.edit(edit, |_| Selection::one(at, false))
    }

    /// Puts the steps of the selected block in its place and selects them.
    pub fn unwrap_block(&mut self) -> bool {
        let Some((selected, count)) = self.selected_block() else { return false };
        self.edit(Edit::Unwrap { at: selected.at(selected.anchor) }, |steps| match count {
            0 => selection_at_gap(steps, &selected),
            _ => Some(Selection::span(selected.parent, selected.anchor, count)),
        })
    }

    pub fn undo(&mut self) -> bool {
        let Some(entry) = self.undo.pop_back() else { return false };
        let selection = entry.before;
        let entry = self.replay(entry);
        self.redo.push(entry);
        self.rebuild(selection);
        true
    }

    pub fn redo(&mut self) -> bool {
        let Some(entry) = self.redo.pop() else { return false };
        let selection = entry.after;
        let entry = self.replay(entry);
        self.undo.push_back(entry);
        self.rebuild(selection);
        true
    }

    fn list(&self, parent: &StepPath) -> &[Step] {
        parent.list_in(&self.steps).expect("the selection and the rows only name lists that exist")
    }

    /// The selected block, if just one is selected, and how many steps are in it.
    fn selected_block(&self) -> Option<(Selection, usize)> {
        let selected = self.selection.filter(|selected| selected.count() == 1)?;
        let block = self.list(&selected.parent)[selected.anchor].as_block()?;
        Some((selected, block.steps.len()))
    }

    fn folded_run(&self, parent: &StepPath, index: usize) -> Option<MoveRun> {
        MoveRun::at(self.list(parent), index).filter(|run| !run.open)
    }

    /// The first and last step that share a row with the step at `index`.
    fn ends(&self, parent: &StepPath, index: usize) -> (usize, usize) {
        self.folded_run(parent, index).map_or((index, index), |run| (run.first, run.last))
    }

    /// The selection from its anchor to `active`, with a folded run at either end taken whole.
    fn reaching(&self, selected: Selection, active: usize) -> Selection {
        let from = self.ends(&selected.parent, selected.anchor);
        let to = self.ends(&selected.parent, active);
        let (anchor, active) = if to.0 < from.0 { (from.1, to.0) } else { (from.0, to.1) };
        Selection { anchor, active, on_block_end: false, ..selected }
    }

    fn move_selected(&mut self, selected: Selection, to: StepPath) -> bool {
        let steps = &self.list(&selected.parent)[selected.first()..=selected.last()];
        let Some((parent, index)) = to.split_last() else { return false };
        if !steps.iter().all(|step| step.fits(to.level())) {
            return false;
        }

        let edit = Edit::Move { from: selected.at(selected.first()), count: selected.count(), to };
        self.edit(edit, |_| Some(selected.moved_to(parent, index)))
    }

    /// Makes an edit and puts it in the history. `after` is what to select in the changed steps.
    fn edit(&mut self, edit: Edit, after: impl FnOnce(&[Step]) -> Option<Selection>) -> bool {
        let before = self.selection;
        let undo = edit.apply(Arc::make_mut(&mut self.steps));
        let after = after(&self.steps);
        self.last_version += 1;
        let version = std::mem::replace(&mut self.version, self.last_version);
        self.redo.clear();
        if self.undo.len() == Self::UNDO_LIMIT {
            self.undo.pop_front();
        }

        self.undo.push_back(Entry { edit: undo, before, after, version });
        self.rebuild(after);
        true
    }

    /// Applies an entry of the history and gives back the one that goes the other way.
    fn replay(&mut self, entry: Entry) -> Entry {
        let edit = entry.edit.apply(Arc::make_mut(&mut self.steps));
        Entry { edit, version: std::mem::replace(&mut self.version, entry.version), ..entry }
    }

    /// Selects steps whose rows are up to date.
    fn show(&mut self, selection: Option<Selection>) {
        if selection.is_some_and(|selected| self.reveal(&selected)) {
            self.rows = rows(&self.steps);
        }

        self.mark(selection);
    }

    /// Selects steps after a change to them.
    fn rebuild(&mut self, selection: Option<Selection>) {
        if let Some(selected) = &selection {
            self.reveal(selected);
        }

        self.rows = rows(&self.steps);
        self.mark(selection);
    }

    fn mark(&mut self, selection: Option<Selection>) {
        self.selection = selection;
        self.selected_rows = selection.map(|selected| {
            let active = self.rows_of(&selected.at(selected.active));
            SelectedRows {
                first: self.rows_of(&selected.at(selected.first())).0,
                last: self.rows_of(&selected.at(selected.last())).1,
                active: if selected.on_block_end && selected.count() == 1 { active.1 } else { active.0 },
            }
        });
    }

    /// Opens what would hide a selected step: the folded blocks around it, and a folded run that is only partly
    /// selected. Returns whether anything was opened.
    fn reveal(&mut self, selected: &Selection) -> bool {
        let parent = &selected.parent;
        let folded: Vec<StepPath> = (1..=parent.level())
            .map(|level| parent.up_to(level))
            .filter(|path| path.step_in(&self.steps).and_then(Step::as_block).is_some_and(|block| block.folded.0))
            .collect();
        let cut: Vec<MoveRun> = [selected.first(), selected.last()]
            .iter()
            .filter_map(|&end| self.folded_run(parent, end))
            .filter(|run| run.first < selected.first() || run.last > selected.last())
            .collect();
        if folded.is_empty() && cut.is_empty() {
            return false;
        }

        let steps = Arc::make_mut(&mut self.steps);
        for path in folded {
            let (outer, index) = path.split_last().expect("a block is in a list");
            fold_block(&mut outer.list_mut(steps)[index], false);
        }

        let list = parent.list_mut(steps);
        cut.iter().for_each(|run| open_run(list, run, true));
        true
    }

    /// The first and last row of a step: for an open block its own and its closing row, for a hidden step the row
    /// that hides it.
    fn rows_of(&self, path: &StepPath) -> (usize, usize) {
        // The rows before a step, its own and those of its block follow each other, so each group ends at a point
        // that a binary search finds. A closing row comes after everything in its block.
        let before = |row: &StepRow| row.path < *path && !(row.is_block_end && path.is_under(&row.path));
        let own = |row: &StepRow| row.path == *path;
        let first = self.rows.partition_point(|row| before(row) || (own(row) && !row.is_block_end));
        let last = self.rows.partition_point(|row| before(row) || own(row) || row.path.is_under(path));
        (first.saturating_sub(1), last.saturating_sub(1))
    }
}

/// What to select once the selected steps are gone: the row in their place, the step before, or the block around.
fn selection_at_gap(steps: &[Step], removed: &Selection) -> Option<Selection> {
    let list = removed.parent.list_in(steps)?;
    let first = removed.first();
    if first < list.len() {
        let run = MoveRun::at(list, first).filter(|run| !run.open && run.first == first);
        Some(Selection::span(removed.parent, first, run.map_or(1, |run| run.count())))
    } else if first > 0 {
        Selection::one(removed.at(first - 1), false)
    } else {
        Selection::one(removed.parent, false)
    }
}

fn open_run(list: &mut [Step], run: &MoveRun, opened: bool) {
    for step in &mut list[run.first..=run.last] {
        if let Step::Move { open, .. } = step {
            *open = View(opened);
        }
    }
}

fn fold_block(step: &mut Step, folded: bool) {
    if let Step::Block(block) = step {
        block.folded = View(folded);
    }
}

#[cfg(test)]
mod tests;
