use super::super::builders::*;
use super::super::{HoldTarget, count_steps};
use super::Toward::{Down, Up};
use super::*;
use crate::input::keys::*;
use crate::input::{ClickType, MouseButton};

/// Rows: 0 Wait(1) / 1 Repeat / 2 Press F / 3 Wait(2) / 4 end of Repeat / 5 Wait(3) / 6 Wait(4)
fn sample() -> Vec<Step> {
    vec![wait(1), repeat(2, vec![press(F), wait(2)]), wait(3), wait(4)]
}

/// Rows while the run is folded: 0 Wait(1) / 1 the run of steps 1-5 / 2 Click
fn recorded() -> Vec<Step> {
    vec![wait(1), move_to(1, 1), wait(2), move_to(2, 2), wait(3), move_to(3, 3), click_left()]
}

fn click_left() -> Step {
    click(MouseButton::Left, ClickType::Single, None)
}

fn editor_at(steps: Vec<Step>, row: usize) -> MacroEditor {
    let mut editor = MacroEditor::new(steps);
    editor.select(row);
    editor
}

fn editor_over(steps: Vec<Step>, from: usize, to: usize) -> MacroEditor {
    let mut editor = editor_at(steps, from);
    editor.extend_to(to);
    editor
}

/// The first and last selected row.
fn range(editor: &MacroEditor) -> Option<(usize, usize)> {
    editor.selected_rows().map(|rows| (rows.first, rows.last))
}

fn active(editor: &MacroEditor) -> Option<usize> {
    editor.selected_rows().map(|rows| rows.active)
}

fn shown(editor: &MacroEditor) -> Vec<String> {
    let mark = |set, text| if set { text } else { "" };
    let row = |r: &StepRow| format!("{}{}{}", r.path, mark(r.is_block_end, " end"), mark(r.is_folded, " folded"));
    editor.rows().iter().map(row).collect()
}

#[track_caller]
fn assert_steps(editor: &MacroEditor, expected: Vec<Step>) {
    assert_eq!(**editor.steps(), expected);
}

/// Blocks inside each other, `innermost` at the bottom of `depth` of them.
fn nested(depth: usize, innermost: Vec<Step>) -> Vec<Step> {
    (0..depth).fold(innermost, |inside, _| vec![repeat(2, inside)])
}

// Selecting

#[test]
fn a_new_editor_has_nothing_selected_and_no_history() {
    let editor = MacroEditor::new(sample());
    assert_eq!((range(&editor), editor.selected_count(), editor.rows().len()), (None, 0, 7));
    assert!(!editor.can_undo() && !editor.can_redo() && !editor.is_several());
}

#[test]
fn a_selection_covers_its_row_or_its_whole_block() {
    assert_eq!(range(&editor_at(sample(), 0)), Some((0, 0)));
    for row in [1, 4] {
        let editor = editor_at(sample(), row);
        assert_eq!((range(&editor), active(&editor), editor.selected_count()), (Some((1, 4)), Some(row), 1));
    }
}

#[test]
fn extending_selects_the_steps_between_and_keeps_the_first() {
    let editor = editor_over(sample(), 0, 5);
    assert_eq!((range(&editor), active(&editor), editor.selected_count()), (Some((0, 5)), Some(5), 3));

    let mut editor = editor_over(sample(), 6, 1);
    assert_eq!((range(&editor), active(&editor)), (Some((1, 6)), Some(1)));
    editor.extend_to(5);
    assert_eq!(range(&editor), Some((5, 6)));
}

#[test]
fn extending_to_a_row_in_a_block_beside_it_takes_the_block() {
    let editor = editor_over(sample(), 6, 3);
    assert_eq!((range(&editor), editor.selected_count()), (Some((1, 6)), 3));
}

#[test]
fn extending_out_of_the_list_selects_that_row_alone() {
    assert_eq!(range(&editor_over(sample(), 2, 6)), Some((6, 6)));
}

#[test]
fn extending_by_one_moves_the_active_end_within_its_list() {
    let mut editor = editor_at(sample(), 0);
    assert!(!editor.extend(Up));
    assert!(editor.extend(Down));
    assert_eq!(range(&editor), Some((0, 4)));
    assert!(editor.extend(Down));
    assert_eq!(range(&editor), Some((0, 5)));
    assert!(editor.extend(Up));
    assert_eq!(range(&editor), Some((0, 4)));

    let mut inside = editor_at(sample(), 2);
    assert!(!inside.extend(Up));
    assert!(inside.extend(Down) && !inside.extend(Down));
    assert_eq!(range(&inside), Some((2, 3)));
}

#[test]
fn selecting_after_a_range_selects_one_row_again() {
    let mut editor = editor_over(sample(), 0, 6);
    editor.select(5);
    assert_eq!(range(&editor), Some((5, 5)));
    editor.clear_selection();
    assert_eq!((range(&editor), editor.can_undo()), (None, false));
}

#[test]
fn only_a_single_step_can_have_its_settings_changed() {
    assert_eq!(editor_at(sample(), 3).selected_step(), Some(&wait(2)));
    assert_eq!(editor_at(sample(), 1).selected_step().and_then(Step::as_block).map(|b| b.steps.len()), Some(2));
    assert_eq!(editor_at(sample(), 4).selected_step(), None, "a closing row");
    assert_eq!(editor_over(sample(), 5, 6).selected_step(), None);
    assert_eq!(MacroEditor::new(sample()).selected_step(), None);
}

// Adding

#[test]
fn steps_go_after_the_selection_and_are_selected() {
    let mut editor = editor_at(sample(), 2);
    assert!(editor.add(vec![wait(8), wait(9)]));
    assert_steps(&editor, vec![wait(1), repeat(2, vec![press(F), wait(8), wait(9), wait(2)]), wait(3), wait(4)]);
    assert_eq!((range(&editor), editor.selected_count()), (Some((3, 4)), 2));

    let mut editor = editor_over(sample(), 0, 1);
    editor.add(vec![wait(9)]);
    assert_eq!((&editor.steps()[2], range(&editor)), (&wait(9), Some((5, 5))));
}

#[test]
fn steps_go_first_in_a_selected_block_and_after_its_closing_row() {
    let mut editor = editor_at(sample(), 1);
    editor.add(vec![wait(9)]);
    assert_steps(&editor, vec![wait(1), repeat(2, vec![wait(9), press(F), wait(2)]), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((2, 2)));

    let mut editor = editor_at(sample(), 4);
    editor.add(vec![wait(9)]);
    assert_steps(&editor, vec![wait(1), repeat(2, vec![press(F), wait(2)]), wait(9), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((5, 5)));
}

#[test]
fn steps_go_to_the_end_when_nothing_is_selected() {
    let mut editor = MacroEditor::new(vec![]);
    assert!(editor.add(vec![wait(5)]));
    editor.clear_selection();
    assert!(editor.add(vec![wait(6), press(A)]));
    assert_steps(&editor, vec![wait(5), wait(6), press(A)]);
    assert_eq!(range(&editor), Some((1, 2)));

    editor.undo();
    assert_eq!(range(&editor), None, "as it was before");
    assert!(!editor.add(vec![]));
}

#[test]
fn a_block_that_would_nest_too_deep_is_not_added() {
    let mut editor = editor_at(nested(8, vec![]), 7);
    assert!(!editor.add(vec![wait(1), repeat(2, vec![])]));
    assert!(!editor.can_undo());
    assert!(editor.add(vec![wait(1)]));
    assert_eq!(path(&[0; 9]).step_in(editor.steps()), Some(&wait(1)));
}

#[test]
fn a_full_recording_goes_in_and_out_at_once() {
    let mut editor = editor_at(vec![wait(1)], 0);
    let recording: Vec<Step> = (0..350_000).map(|i| move_to(i, 0)).collect();
    editor.add(recording);
    assert_eq!(editor.rows().len(), 2);
    editor.delete();
    assert_steps(&editor, vec![wait(1)]);
    editor.undo();
    assert_eq!((editor.steps().len(), editor.selected_count()), (350_001, 350_000));
}

// Deleting and duplicating

#[test]
fn deleting_takes_a_block_with_its_steps() {
    for row in [1, 4] {
        let mut editor = editor_at(sample(), row);
        assert!(editor.delete());
        assert_steps(&editor, vec![wait(1), wait(3), wait(4)]);
        assert_eq!(range(&editor), Some((1, 1)), "the step in its place");
    }
}

#[test]
fn deleting_the_last_steps_selects_the_step_before_or_the_block_around() {
    let mut editor = editor_over(sample(), 5, 6);
    editor.delete();
    assert_eq!((range(&editor), active(&editor)), (Some((1, 4)), Some(1)));

    editor.select(3);
    editor.delete();
    assert_eq!(range(&editor), Some((2, 2)));
    editor.delete();
    assert_eq!(range(&editor), Some((1, 2)), "the empty block");
}

#[test]
fn deleting_everything_selects_nothing() {
    let mut editor = editor_at(vec![wait(1)], 0);
    assert!(editor.delete());
    assert_eq!((editor.steps().len(), range(&editor)), (0, None));
    assert!(!editor.delete());
}

#[test]
fn deleting_a_range_is_one_entry_in_the_history() {
    let mut editor = editor_over(sample(), 0, 5);
    editor.delete();
    assert_steps(&editor, vec![wait(4)]);
    editor.undo();
    assert_steps(&editor, sample());
    assert_eq!((range(&editor), editor.can_undo()), (Some((0, 5)), false));
}

#[test]
fn duplicating_puts_copies_after_the_selection_and_selects_them() {
    let mut editor = editor_over(sample(), 5, 6);
    assert!(editor.duplicate());
    assert_steps(&editor, [sample(), vec![wait(3), wait(4)]].concat());
    assert_eq!(range(&editor), Some((7, 8)));

    let mut editor = editor_at(sample(), 4);
    editor.duplicate();
    assert_eq!(editor.steps()[1], editor.steps()[2]);
    assert_eq!((range(&editor), active(&editor)), (Some((5, 8)), Some(8)), "the closing row stays the active one");

    let mut deepest = editor_at(nested(8, vec![]), 7);
    assert!(deepest.duplicate(), "a copy is as deep as its original");
}

// Moving

#[test]
fn shifting_past_an_action() {
    let mut editor = editor_at(sample(), 3);
    assert!(editor.shift(Up));
    assert_steps(&editor, vec![wait(1), repeat(2, vec![wait(2), press(F)]), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((2, 2)));
    assert!(editor.shift(Down));
    assert_steps(&editor, sample());
    assert_eq!(range(&editor), Some((3, 3)));
}

#[test]
fn shifting_a_range_into_a_block_from_either_side() {
    let mut editor = editor_over(sample(), 5, 6);
    assert!(editor.shift(Up));
    assert_steps(&editor, vec![wait(1), repeat(2, vec![press(F), wait(2), wait(3), wait(4)])]);
    assert_eq!(range(&editor), Some((4, 5)));

    let mut editor = editor_at(sample(), 0);
    assert!(editor.shift(Down));
    assert_steps(&editor, vec![repeat(2, vec![wait(1), press(F), wait(2)]), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((1, 1)));
}

#[test]
fn shifting_a_range_out_of_its_block_at_either_side() {
    let mut editor = editor_over(sample(), 2, 3);
    assert!(editor.shift(Up));
    assert_steps(&editor, vec![wait(1), press(F), wait(2), repeat(2, vec![]), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((1, 2)));

    let mut editor = editor_over(sample(), 2, 3);
    assert!(editor.shift(Down));
    assert_steps(&editor, vec![wait(1), repeat(2, vec![]), press(F), wait(2), wait(3), wait(4)]);
    assert_eq!(range(&editor), Some((3, 4)));
}

#[test]
fn shifting_past_the_ends_of_the_macro_does_nothing() {
    let mut top = editor_at(sample(), 0);
    let mut bottom = editor_over(sample(), 5, 6);
    assert!(!top.shift(Up) && !bottom.shift(Down));
    assert!(!top.can_undo() && !bottom.can_undo());
}

#[test]
fn shifting_into_a_block_too_deep_is_refused() {
    // Six blocks deep: an empty block, then a block that holds a block. Up into the empty one is a level too many.
    let steps = nested(6, vec![repeat(9, vec![]), repeat(3, vec![repeat(4, vec![])])]);
    let mut editor = editor_at(steps.clone(), 8);
    assert_eq!(editor.rows()[8].path, path(&[0, 0, 0, 0, 0, 0, 1]));
    assert!(!editor.shift(Up));
    assert_steps(&editor, steps);
}

#[test]
fn a_moved_block_keeps_its_closing_row_selected() {
    let mut editor = editor_at(sample(), 4);
    editor.shift(Down);
    assert_eq!((range(&editor), active(&editor)), (Some((2, 5)), Some(5)));
}

#[test]
fn dropping_above_a_row() {
    // The row the selection starts at and ends at, the row it is dropped above, and the steps after that.
    let cases = [
        (6, 6, 0, vec![wait(4), wait(1), repeat(2, vec![press(F), wait(2)]), wait(3)]),
        (0, 0, 7, vec![repeat(2, vec![press(F), wait(2)]), wait(3), wait(4), wait(1)]),
        (5, 5, 4, vec![wait(1), repeat(2, vec![press(F), wait(2), wait(3)]), wait(4)]),
        (0, 0, 2, vec![repeat(2, vec![wait(1), press(F), wait(2)]), wait(3), wait(4)]),
        (0, 0, 4, vec![repeat(2, vec![press(F), wait(2), wait(1)]), wait(3), wait(4)]),
        (2, 2, 5, vec![wait(1), repeat(2, vec![wait(2)]), press(F), wait(3), wait(4)]),
        (0, 1, 7, vec![wait(3), wait(4), wait(1), repeat(2, vec![press(F), wait(2)])]),
    ];
    for (from, to, row, expected) in cases {
        let mut editor = editor_over(sample(), from, to);
        let count = editor.selected_count();
        assert!(editor.move_to(row), "{from}-{to} above {row}");
        assert_steps(&editor, expected);
        assert_eq!(editor.selected_count(), count);
        assert!(editor.undo() && !editor.can_undo(), "one entry");
        assert_steps(&editor, sample());
    }
}

#[test]
fn dropping_selects_the_steps_in_their_new_place() {
    let mut editor = editor_at(sample(), 0);
    editor.move_to(2);
    assert_eq!(editor.rows()[active(&editor).unwrap()].path, path(&[0, 0]));
    let mut editor = editor_over(sample(), 0, 1);
    editor.move_to(7);
    assert_eq!(range(&editor), Some((2, 6)));
}

#[test]
fn dropping_a_step_into_itself_or_where_it_is_does_nothing() {
    // Into its own steps, above its own end, onto itself, right below itself.
    for (selected, row) in [(1, 2), (1, 4), (1, 1), (1, 5), (5, 5), (5, 6), (3, 4)] {
        let mut editor = editor_at(sample(), selected);
        assert!(!editor.move_to(row), "{selected} above {row}");
        assert!(!editor.can_undo());
    }
}

#[test]
fn dropping_a_block_too_deep_is_refused() {
    let mut editor = editor_at([nested(8, vec![]), vec![repeat(2, vec![])]].concat(), 16);
    assert!(!editor.move_to(8));
}

#[test]
#[should_panic(expected = "row 8 of 7")]
fn dropping_outside_the_rows_panics() {
    editor_at(sample(), 0).move_to(8);
}

// Settings

#[test]
fn new_settings_are_one_entry_in_the_history() {
    let mut editor = editor_at(sample(), 3);
    assert!(editor.set(wait(7)));
    assert_eq!((editor.selected_step(), range(&editor)), (Some(&wait(7)), Some((3, 3))));

    editor.select(0);
    assert!(editor.undo());
    assert_steps(&editor, sample());
    assert_eq!((range(&editor), editor.can_undo()), (Some((3, 3)), false));
    assert!(editor.redo());
    assert_eq!(editor.selected_step(), Some(&wait(7)));
}

#[test]
fn a_block_keeps_its_steps_when_its_settings_change() {
    let mut editor = editor_at(sample(), 1);
    assert!(editor.set(forever(vec![])));
    assert_steps(&editor, vec![wait(1), forever(vec![press(F), wait(2)]), wait(3), wait(4)]);
}

#[test]
fn the_same_settings_leave_no_history() {
    let mut editor = editor_at(sample(), 1);
    assert!(!editor.set(repeat(2, vec![])));
    editor.select(0);
    assert!(!editor.set(wait(1)));
    assert!(!editor.can_undo());
}

#[test]
fn settings_need_a_single_step() {
    assert!(!editor_over(sample(), 5, 6).set(wait(9)));
    assert!(!editor_at(sample(), 4).set(forever(vec![])), "a closing row");
    assert!(!MacroEditor::new(sample()).set(wait(9)));
}

#[test]
#[should_panic(expected = "a block stays a block")]
fn a_block_cannot_become_an_action() {
    editor_at(sample(), 1).set(wait(1));
}

// Blocks

#[test]
fn wrapping_puts_the_selection_in_a_new_block() {
    let mut editor = editor_over(sample(), 5, 6);
    assert!(editor.wrap(BlockKind::Repeat(Some(2))));
    assert_steps(&editor, vec![wait(1), repeat(2, vec![press(F), wait(2)]), repeat(2, vec![wait(3), wait(4)])]);
    assert_eq!((range(&editor), active(&editor)), (Some((5, 8)), Some(5)));

    assert!(editor.undo());
    assert_steps(&editor, sample());
    assert_eq!((range(&editor), editor.can_undo()), (Some((5, 6)), false));
}

#[test]
fn wrapping_inside_a_block() {
    let mut editor = editor_at(sample(), 2);
    assert!(editor.wrap(BlockKind::HoldWhile(HoldTarget::Keys(SHIFT.into()))));
    let inside = vec![hold_while(SHIFT, vec![press(F)]), wait(2)];
    assert_steps(&editor, vec![wait(1), repeat(2, inside), wait(3), wait(4)]);
}

#[test]
fn wrapping_too_deep_or_nothing_is_refused() {
    let mut editor = editor_at(nested(8, vec![wait(1)]), 7);
    assert!(!editor.wrap(BlockKind::Repeat(None)));
    editor.select(8);
    assert!(!editor.wrap(BlockKind::Repeat(None)));
    assert!(!MacroEditor::new(sample()).wrap(BlockKind::Repeat(None)));
}

#[test]
fn unwrapping_puts_the_steps_in_the_place_of_the_block() {
    for row in [1, 4] {
        let mut editor = editor_at(sample(), row);
        assert!(editor.can_unwrap() && editor.unwrap_block());
        assert_steps(&editor, vec![wait(1), press(F), wait(2), wait(3), wait(4)]);
        assert_eq!(range(&editor), Some((1, 2)));
        editor.undo();
        assert_steps(&editor, sample());
        assert_eq!(range(&editor), Some((1, 4)));
    }
}

#[test]
fn unwrapping_an_empty_block_removes_it() {
    let mut editor = editor_at(vec![wait(1), repeat(2, vec![]), wait(2)], 1);
    assert!(editor.unwrap_block());
    assert_steps(&editor, vec![wait(1), wait(2)]);
    assert_eq!(range(&editor), Some((1, 1)));
}

#[test]
fn only_a_single_block_unwraps() {
    for mut editor in [editor_at(sample(), 0), editor_over(sample(), 1, 5)] {
        assert!(!editor.can_unwrap() && !editor.unwrap_block());
    }
}

// History

#[test]
fn undo_and_redo_restore_steps_and_selection() {
    type Command = fn(&mut MacroEditor) -> bool;
    let commands: [(usize, Command); 7] = [
        (2, |editor| editor.add(vec![wait(9)])),
        (1, MacroEditor::delete),
        (4, MacroEditor::duplicate),
        (5, |editor| editor.shift(Up)),
        (0, |editor| editor.shift(Down)),
        (3, |editor| editor.wrap(BlockKind::Repeat(None))),
        (1, MacroEditor::unwrap_block),
    ];
    for (i, (row, command)) in commands.into_iter().enumerate() {
        let mut editor = editor_at(sample(), row);
        let before = editor.selected_rows();
        assert!(command(&mut editor), "command {i}");
        let (steps, after) = (editor.steps().to_vec(), editor.selected_rows());

        assert!(editor.undo());
        assert_steps(&editor, sample());
        assert_eq!((editor.selected_rows(), editor.can_undo(), editor.can_redo()), (before, false, true));

        assert!(editor.redo());
        assert_steps(&editor, steps);
        assert_eq!((editor.selected_rows(), editor.can_undo(), editor.can_redo()), (after, true, false));
    }
}

#[test]
fn a_new_edit_clears_redo() {
    let mut editor = editor_at(sample(), 0);
    editor.add(vec![wait(9)]);
    editor.undo();
    editor.add(vec![wait(8)]);
    assert!(!editor.can_redo() && !editor.redo());
}

#[test]
fn the_history_keeps_the_last_thousand_edits() {
    let mut editor = MacroEditor::new(vec![]);
    for i in 0..=MacroEditor::UNDO_LIMIT as i64 {
        editor.add(vec![wait(i)]);
    }

    let undone = std::iter::from_fn(|| editor.undo().then_some(())).count();
    assert_eq!(undone, MacroEditor::UNDO_LIMIT);
    assert_steps(&editor, vec![wait(0)]);
}

#[test]
fn commands_do_nothing_without_a_selection() {
    let mut editor = MacroEditor::new(sample());
    assert!(!editor.delete() && !editor.duplicate() && !editor.shift(Up) && !editor.shift(Down));
    assert!(!editor.move_to(0) && !editor.extend(Down) && !editor.set_folded(true) && !editor.unwrap_block());
    assert!(!editor.can_undo() && !editor.undo());
}

#[test]
fn the_version_comes_back_with_the_steps() {
    let mut editor = editor_at(sample(), 0);
    let start = editor.version();
    editor.delete();
    let deleted = editor.version();
    assert_ne!(deleted, start);

    editor.undo();
    assert_eq!(editor.version(), start);
    editor.redo();
    assert_eq!(editor.version(), deleted);
    editor.undo();
    editor.delete();
    assert!(editor.version() != start && editor.version() != deleted, "a version is never used twice");
}

#[test]
fn a_macro_that_plays_keeps_the_steps_it_started_with() {
    let mut editor = editor_at(sample(), 0);
    let playing = Arc::clone(editor.steps());
    editor.delete();
    assert_eq!(*playing, sample());
    assert_eq!(editor.steps().len(), 3);
}

// Folding

#[test]
fn folding_hides_the_steps_and_the_closing_row_of_a_block() {
    let mut editor = editor_at(sample(), 4);
    assert!(editor.set_folded(true));
    assert_eq!(shown(&editor), ["0", "1 folded", "2", "3"]);
    assert_eq!(editor.rows().iter().map(|row| row.number).collect::<Vec<_>>(), [1, 2, 5, 6]);
    assert_eq!((range(&editor), active(&editor), editor.can_undo()), (Some((1, 1)), Some(1), false));
    assert!(!editor.set_folded(true), "it is already folded");

    assert!(editor.set_folded(false));
    assert_eq!(editor.rows().len(), 7);
    assert!(!editor_at(sample(), 0).set_folded(true), "not a block");
}

#[test]
fn a_block_stays_folded_through_edits() {
    let mut editor = editor_at(sample(), 1);
    editor.set_folded(true);
    editor.set(forever(vec![]));
    editor.shift(Up);
    assert_eq!(shown(&editor), ["0 folded", "1", "2", "3"]);

    editor.duplicate();
    editor.select(2);
    editor.delete();
    assert_eq!(shown(&editor), ["0 folded", "1 folded", "2", "3"]);

    editor.select(0);
    editor.wrap(BlockKind::Repeat(None));
    assert_eq!(shown(&editor), ["0", "0.0 folded", "0 end", "1 folded", "2", "3"]);
}

#[test]
fn a_selection_that_ends_with_a_folded_block_ends_at_its_row() {
    let mut editor = editor_at(sample(), 1);
    editor.set_folded(true);
    editor.select(0);
    editor.extend_to(1);
    assert_eq!(range(&editor), Some((0, 1)));
}

#[test]
fn selecting_a_hidden_step_opens_its_block() {
    let mut editor = editor_at(sample(), 2);
    editor.shift(Up);
    editor.select(2);
    editor.set_folded(true);
    editor.undo();
    assert_eq!(editor.rows()[active(&editor).unwrap()].path, path(&[1, 0]));

    editor.select(1);
    editor.set_folded(true);
    editor.add(vec![wait(9)]);
    assert_eq!((editor.rows().len(), active(&editor)), (8, Some(2)));
}

// Runs of moves

#[test]
fn the_row_of_a_run_stands_for_all_its_steps() {
    let mut editor = editor_at(recorded(), 1);
    assert_eq!((editor.selected_count(), range(&editor), active(&editor)), (5, Some((1, 1)), Some(1)));
    assert!(!editor.is_several());

    editor.delete();
    assert_steps(&editor, vec![wait(1), click_left()]);
    editor.undo();
    assert_eq!((editor.rows().len(), editor.selected_count()), (3, 5));

    editor.move_to(0);
    let mut expected = recorded();
    expected[..6].rotate_left(1);
    assert_steps(&editor, expected);
}

#[test]
fn opening_a_run_shows_its_steps_and_folding_from_one_selects_it_whole() {
    let mut editor = editor_at(recorded(), 1);
    assert!(editor.set_folded(false));
    assert_eq!((editor.rows().len(), range(&editor), editor.can_undo()), (7, Some((1, 5)), false));
    assert!(editor.is_several());

    editor.select(3);
    assert!(editor.set_folded(true));
    assert_eq!((editor.rows().len(), range(&editor), editor.selected_count()), (3, Some((1, 1)), 5));

    editor.select(0);
    assert!(!editor.set_folded(true), "outside any run");
}

#[test]
fn extending_over_a_folded_run_takes_it_whole() {
    // From the wait before it, from the click after it, and from the run to either side.
    let extend: [(usize, Toward, (usize, usize), usize); 4] =
        [(0, Down, (0, 1), 1), (2, Up, (1, 2), 1), (1, Up, (0, 1), 0), (1, Down, (1, 2), 2)];
    for (from, toward, rows, end) in extend {
        let mut editor = editor_at(recorded(), from);
        assert!(editor.extend(toward));
        assert_eq!((editor.selected_count(), editor.rows().len()), (6, 3));
        assert_eq!((range(&editor), active(&editor)), (Some(rows), Some(end)));
        assert!(editor.is_several());

        let mut editor = editor_at(recorded(), from);
        editor.extend_to(end);
        assert_eq!((editor.selected_count(), range(&editor)), (6, Some(rows)));
    }
}

#[test]
fn a_run_that_is_only_partly_selected_opens() {
    // The new move joins the run before it, but only the new one is selected.
    let mut editor = editor_at(vec![move_to(1, 1), move_to(2, 2), click_left()], 0);
    editor.add(vec![move_to(3, 3)]);
    assert_eq!((editor.rows().len(), range(&editor), editor.selected_count()), (4, Some((2, 2)), 1));
}

#[test]
fn a_run_that_moves_into_the_gap_is_selected_whole() {
    let mut editor = editor_at(recorded(), 0);
    editor.delete();
    assert_eq!((editor.rows().len(), editor.selected_count()), (2, 5));
}

#[test]
fn the_row_of_a_hidden_step_is_the_one_that_hides_it() {
    let mut editor = editor_at(vec![repeat(2, vec![wait(1), move_to(1, 1), move_to(2, 2)]), press(A)], 0);
    let row_of = |editor: &MacroEditor, indices: &[usize]| editor.row_of(&path(indices));
    assert_eq!(
        [row_of(&editor, &[0]), row_of(&editor, &[0, 0]), row_of(&editor, &[0, 2])],
        [Some(0), Some(1), Some(2)]
    );
    assert_eq!((row_of(&editor, &[1]), row_of(&editor, &[2])), (Some(4), None));

    editor.set_folded(true);
    assert_eq!((row_of(&editor, &[0, 2]), row_of(&editor, &[1])), (Some(0), Some(1)));
}

#[test]
fn rows_and_selection_agree_after_random_edits() {
    // A small generator, so that a failure can be repeated.
    let mut seed = 7u32;
    let mut random = |below: usize| {
        seed = seed.wrapping_mul(1_103_515_245).wrapping_add(12_345);
        (seed >> 16) as usize % below
    };
    let mut editor = MacroEditor::new([sample(), recorded()].concat());
    for round in 0..3_000 {
        let rows = editor.rows().len();
        if rows > 0 {
            match random(4) {
                0 => editor.extend_to(random(rows)),
                _ => editor.select(random(rows)),
            }
        }

        let before = editor.steps().to_vec();
        let changed = match random(12) {
            0 => editor.add(vec![wait(1), move_to(1, 1), move_to(2, 2)]),
            1 | 2 if count_steps(editor.steps()) > 5 => editor.delete(),
            3 if rows < 60 => editor.duplicate(),
            4 => editor.shift(Up),
            5 => editor.shift(Down),
            6 => editor.move_to(random(rows + 1)),
            7 => editor.wrap(BlockKind::Repeat(None)),
            8 => editor.unwrap_block(),
            9 | 10 => {
                editor.set_folded(random(2) == 0);
                false
            }
            _ => false,
        };

        assert_eq!(editor.rows(), rows_of_fresh(&editor), "round {round}");
        assert!(editor.steps().iter().all(|step| step.fits(1)), "round {round}");
        if let Some(selected) = editor.selected_rows() {
            assert!(selected.first <= selected.active && selected.active <= selected.last, "round {round}");
            assert!(selected.last < editor.rows().len(), "round {round}");
        }

        if changed {
            let after = editor.steps().to_vec();
            assert!(editor.undo());
            assert_eq!(**editor.steps(), before, "undo in round {round}");
            assert!(editor.redo());
            assert_eq!(**editor.steps(), after, "redo in round {round}");
        }
    }
}

fn rows_of_fresh(editor: &MacroEditor) -> Vec<StepRow> {
    rows(editor.steps())
}
