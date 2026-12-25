use super::{Step, StepPath, count_steps};

/// One row of the editor's step list.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct StepRow {
    /// The step, or for the closing row of a block that block.
    pub path: StepPath,
    /// The step's 1-based number, which counts hidden steps too. A closing row carries its block's number.
    pub number: usize,
    /// The closing row of a block that is not folded.
    pub is_block_end: bool,
    /// A block shown without its steps and closing row, or a run of moves shown as this one row.
    pub is_folded: bool,
    /// On the first move of a run of moves: the whole run.
    pub run: Option<Box<MoveRun>>,
}

impl StepRow {
    /// How many blocks enclose the step.
    pub fn depth(&self) -> usize {
        self.path.level() - 1
    }
}

/// Consecutive cursor moves with only waits between them, as a recording makes them. The editor shows them as one
/// row unless the run is open.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct MoveRun {
    /// Where the run starts and ends in its list; both are moves.
    pub first: usize,
    pub last: usize,
    pub moves: usize,
    /// The waits between the moves, added up.
    pub us: i64,
    /// Whether every step of it has its own row. One open move opens its whole run, so a run that an edit splits
    /// or joins stays open if any part of it was.
    pub open: bool,
}

impl MoveRun {
    const MIN_MOVES: usize = 2;

    /// How many steps the run holds, waits included.
    pub fn count(&self) -> usize {
        self.last - self.first + 1
    }

    /// The run that the step at `index` belongs to.
    pub(super) fn at(level: &[Step], index: usize) -> Option<MoveRun> {
        let in_run = |step: &Step| matches!(step, Step::Move { .. } | Step::Wait { .. });
        if !in_run(level.get(index)?) {
            return None;
        }

        let start = level[..index].iter().rposition(|step| !in_run(step)).map_or(0, |before| before + 1);
        let mut run = MoveRun { first: 0, last: 0, moves: 0, us: 0, open: false };
        let mut pause = 0;
        for (i, step) in level.iter().enumerate().skip(start) {
            match step {
                Step::Wait { us } => pause += us,
                Step::Move { open, .. } => {
                    if run.moves == 0 {
                        run.first = i;
                    } else {
                        run.us += pause;
                    }

                    run.last = i;
                    run.moves += 1;
                    run.open |= open.0;
                    pause = 0;
                }
                _ => break,
            }
        }

        (run.moves >= Self::MIN_MOVES && (run.first..=run.last).contains(&index)).then_some(run)
    }
}

/// Every step in order. A block is followed by its steps and its closing row unless it is folded; a run of moves is
/// one row unless it is open.
pub fn rows(steps: &[Step]) -> Vec<StepRow> {
    let mut builder = Builder { rows: Vec::new(), number: 0 };
    builder.list(steps, StepPath::ROOT);
    builder.rows
}

struct Builder {
    rows: Vec<StepRow>,
    number: usize,
}

impl Builder {
    fn list(&mut self, steps: &[Step], parent: StepPath) {
        let mut open_until = 0; // The moves of an open run before this index have rows of their own.
        let mut next = 0;
        while let Some(step) = steps.get(next) {
            let index = next;
            next += 1;
            self.number += 1;
            let path = parent.child(index);
            let mut row = StepRow { path, number: self.number, is_block_end: false, is_folded: false, run: None };
            match step {
                Step::Block(block) if block.folded.0 => {
                    row.is_folded = true;
                    self.rows.push(row);
                    self.number += count_steps(&block.steps);
                }
                Step::Block(block) => {
                    let end = StepRow { is_block_end: true, ..row.clone() };
                    self.rows.push(row);
                    self.list(&block.steps, path);
                    self.rows.push(end);
                }
                Step::Move { .. } if index >= open_until => {
                    if let Some(run) = MoveRun::at(steps, index) {
                        if run.open {
                            open_until = run.last + 1;
                        } else {
                            row.is_folded = true;
                            self.number += run.count() - 1;
                            next = run.last + 1;
                        }

                        row.run = Some(Box::new(run));
                    }

                    self.rows.push(row);
                }
                _ => self.rows.push(row),
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::super::{View, display_number};
    use super::*;
    use crate::input::keys::*;
    use crate::input::{ClickType, MouseButton};

    fn click_left() -> Step {
        click(MouseButton::Left, ClickType::Single, None)
    }

    /// Rows when the run is folded: 0 Wait / 1 the run of steps 1-5 / 2 Click.
    fn recorded() -> Vec<Step> {
        vec![wait(1), move_to(1, 1), wait(2), move_to(2, 2), wait(3), move_to(3, 3), click_left()]
    }

    fn open(mut step: Step) -> Step {
        match &mut step {
            Step::Move { open, .. } => *open = View(true),
            _ => panic!("only moves open"),
        }

        step
    }

    #[test]
    fn rows_list_blocks_their_steps_and_closing_rows() {
        let steps = [
            wait(1000),
            repeat(5, vec![press(F), wait(200), hold_for(W, 2000)]),
            hold_while(SHIFT, vec![click_left()]),
        ];
        let shown: Vec<_> =
            rows(&steps).iter().map(|r| (r.path.to_string(), r.number, r.depth(), r.is_block_end)).collect();
        let expected = [
            ("0", 1, 0, false),
            ("1", 2, 0, false),
            ("1.0", 3, 1, false),
            ("1.1", 4, 1, false),
            ("1.2", 5, 1, false),
            ("1", 2, 0, true),
            ("2", 6, 0, false),
            ("2.0", 7, 1, false),
            ("2", 6, 0, true),
        ];
        assert_eq!(shown, expected.map(|(path, number, depth, end)| (path.to_string(), number, depth, end)));
    }

    #[test]
    fn row_numbers_are_display_numbers() {
        let steps = [
            wait(1),
            repeat(2, vec![wait(1), hold_while(SHIFT, vec![press(A), repeat(3, vec![wait(2)])]), wait(3)]),
            repeat(2, vec![]),
            press(B),
        ];
        for row in rows(&steps) {
            assert_eq!(Some(row.number), display_number(&steps, row.path), "{:?}", row.path);
        }
    }

    #[test]
    fn an_empty_macro_has_no_rows() {
        assert_eq!(rows(&[]), []);
    }

    #[test]
    fn moves_with_waits_between_them_fold_into_one_row() {
        let rows = rows(&recorded());
        assert_eq!(rows.len(), 3);
        assert_eq!((rows[1].path, rows[1].number, rows[1].is_folded), (path(&[1]), 2, true));
        let run = MoveRun { first: 1, last: 5, moves: 3, us: 5_000, open: false };
        assert_eq!((rows[1].run.as_deref(), run.count()), (Some(&run), 5));
        assert_eq!(rows[2].number, 7);
    }

    #[test]
    fn waits_at_either_end_stay_outside_the_run() {
        let rows = rows(&[wait(1), move_to(1, 1), move_to(2, 2), wait(2)]);
        assert_eq!(rows.iter().map(|r| r.path).collect::<Vec<_>>(), [path(&[0]), path(&[1]), path(&[3])]);
        assert_eq!(rows[1].run.as_ref().unwrap().count(), 2);
    }

    #[test]
    fn a_single_move_is_its_own_row() {
        let rows = rows(&[move_to(1, 1), wait(1), click_left(), move_to(2, 2)]);
        assert_eq!(rows.len(), 4);
        assert!(rows.iter().all(|row| row.run.is_none()));
    }

    #[test]
    fn runs_fold_inside_blocks_too() {
        let rows = rows(&[repeat(2, vec![move_to(1, 1), move_to(2, 2)])]);
        assert_eq!(rows.len(), 3);
        assert!(rows[1].run.is_some() && rows[1].depth() == 1);
    }

    #[test]
    fn one_open_move_opens_its_run_and_only_the_first_row_carries_it() {
        let mut steps = recorded();
        steps[3] = open(steps[3].clone());
        let rows = rows(&steps);
        assert_eq!(rows.len(), 7);
        assert!(rows[1].run.is_some() && !rows[1].is_folded);
        assert!(rows[2..].iter().all(|row| row.run.is_none()));
    }

    #[test]
    fn the_run_is_found_from_any_step_in_it() {
        let steps = recorded();
        let ends = |index| MoveRun::at(&steps, index).map(|run| (run.first, run.last));
        assert_eq!(ends(1), Some((1, 5)));
        assert_eq!(ends(4), Some((1, 5)));
        assert_eq!((ends(0), ends(6), ends(7)), (None, None, None));
    }
}
