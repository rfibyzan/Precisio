use super::{Block, BlockKind, Step, StepPath, View};

/// One change to a macro's steps. Applying it gives back the edit that undoes it, and steps are moved rather than
/// copied, so history costs nothing for a recording of thousands of steps.
#[derive(Debug)]
pub(super) enum Edit {
    /// Puts the steps in a list, the first of them at this path.
    Insert {
        at: StepPath,
        steps: Vec<Step>,
    },
    Remove {
        at: StepPath,
        count: usize,
    },
    /// Takes steps out and puts them in at `to`, a path as it is once they are out.
    Move {
        from: StepPath,
        count: usize,
        to: StepPath,
    },
    /// Puts steps in a new block that takes their place.
    Wrap {
        at: StepPath,
        count: usize,
        kind: BlockKind,
        folded: View,
    },
    /// Puts the steps of a block in its place.
    Unwrap {
        at: StepPath,
    },
    /// Changes the settings of a step. A block keeps its steps, and every step how it is shown.
    Set {
        at: StepPath,
        step: Step,
    },
}

impl Edit {
    pub fn apply(self, steps: &mut Vec<Step>) -> Edit {
        match self {
            Edit::Insert { at, steps: new } => {
                let count = new.len();
                let (list, index) = place(steps, at);
                list.splice(index..index, new);
                Edit::Remove { at, count }
            }
            Edit::Remove { at, count } => {
                let (list, index) = place(steps, at);
                Edit::Insert { at, steps: list.drain(index..index + count).collect() }
            }
            Edit::Move { from, count, to } => {
                let (list, index) = place(steps, from);
                let moved: Vec<Step> = list.drain(index..index + count).collect();
                let (list, index) = place(steps, to);
                list.splice(index..index, moved);
                Edit::Move { from: to, count, to: from }
            }
            Edit::Wrap { at, count, kind, folded } => {
                let (list, index) = place(steps, at);
                let inside = list.drain(index..index + count).collect();
                list.insert(index, Step::Block(Box::new(Block { kind, steps: inside, folded })));
                Edit::Unwrap { at }
            }
            Edit::Unwrap { at } => {
                let (list, index) = place(steps, at);
                let Step::Block(block) = list.remove(index) else { panic!("no block at {at:?}") };
                let Block { kind, steps: inside, folded } = *block;
                let count = inside.len();
                list.splice(index..index, inside);
                Edit::Wrap { at, count, kind, folded }
            }
            Edit::Set { at, mut step } => {
                let (list, index) = place(steps, at);
                let current = &mut list[index];
                match (&mut *current, &mut step) {
                    (Step::Block(current), Step::Block(new)) => std::mem::swap(&mut current.kind, &mut new.kind),
                    (current, new) => {
                        if let (Step::Move { open, .. }, Step::Move { open: new, .. }) = (&*current, &mut *new) {
                            *new = *open;
                        }

                        std::mem::swap(current, new);
                    }
                }

                Edit::Set { at, step }
            }
        }
    }
}

/// The list a path leads into, and the index in it.
fn place(steps: &mut Vec<Step>, at: StepPath) -> (&mut Vec<Step>, usize) {
    let (parent, index) = at.split_last().expect("an edit is at a step, not at the macro as a whole");
    (parent.list_mut(steps), index)
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::*;
    use crate::input::keys::*;

    fn sample() -> Vec<Step> {
        vec![wait(1), repeat(2, vec![press(F), wait(2)]), wait(3), wait(4)]
    }

    /// Applies the edit, checks the result, and checks that the edit it gives back undoes it and can be undone.
    #[track_caller]
    fn check(edit: Edit, expected: Vec<Step>) {
        let mut steps = sample();
        let undo = edit.apply(&mut steps);
        assert_eq!(steps, expected);
        let redo = undo.apply(&mut steps);
        assert_eq!(steps, sample(), "after undo");
        redo.apply(&mut steps);
        assert_eq!(steps, expected, "after redo");
    }

    #[test]
    fn insert_and_remove() {
        check(
            Edit::Insert { at: path(&[1, 1]), steps: vec![wait(8), wait(9)] },
            vec![wait(1), repeat(2, vec![press(F), wait(8), wait(9), wait(2)]), wait(3), wait(4)],
        );
        check(Edit::Remove { at: path(&[0]), count: 2 }, vec![wait(3), wait(4)]);
    }

    #[test]
    fn move_into_and_out_of_a_block() {
        check(
            Edit::Move { from: path(&[2]), count: 2, to: path(&[1, 0]) },
            vec![wait(1), repeat(2, vec![wait(3), wait(4), press(F), wait(2)])],
        );
        check(
            Edit::Move { from: path(&[1, 0]), count: 1, to: path(&[0]) },
            vec![press(F), wait(1), repeat(2, vec![wait(2)]), wait(3), wait(4)],
        );
    }

    #[test]
    fn move_into_a_block_that_the_removal_shifts() {
        check(
            Edit::Move { from: path(&[0]), count: 1, to: path(&[0, 2]) },
            vec![repeat(2, vec![press(F), wait(2), wait(1)]), wait(3), wait(4)],
        );
    }

    #[test]
    fn wrap_and_unwrap() {
        let kind = BlockKind::Repeat(None);
        check(
            Edit::Wrap { at: path(&[1]), count: 2, kind, folded: View(false) },
            vec![wait(1), forever(vec![repeat(2, vec![press(F), wait(2)]), wait(3)]), wait(4)],
        );
        check(Edit::Unwrap { at: path(&[1]) }, vec![wait(1), press(F), wait(2), wait(3), wait(4)]);
    }

    #[test]
    fn set_changes_a_step_or_the_settings_of_a_block() {
        check(
            Edit::Set { at: path(&[1, 1]), step: wait(7) },
            vec![wait(1), repeat(2, vec![press(F), wait(7)]), wait(3), wait(4)],
        );
        check(
            Edit::Set { at: path(&[1]), step: forever(vec![]) },
            vec![wait(1), forever(vec![press(F), wait(2)]), wait(3), wait(4)],
        );
    }
}
