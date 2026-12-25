use super::{Block, BlockKind, HoldTarget, KeyAction, Repeat, Step, StepPath};
use crate::input::{Direction, Key, MouseButton};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum IssueKind {
    /// A block with no steps.
    EmptyBlock,
    /// A key or mouse button pressed down here is still down when the macro ends.
    InputStillHeld,
    /// The first step after a "repeat forever" in the same list: it never runs.
    UnreachableAfterForever,
    /// Something that repeats without end and takes no time, so it would flood input as fast as the CPU allows. At
    /// the root, it is the macro itself.
    ZeroDurationLoop,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Issue {
    pub kind: IssueKind,
    pub path: StepPath,
}

/// A key or a mouse button, as something that can be held down.
#[derive(Clone, Copy, PartialEq, Eq)]
pub(super) enum Held {
    Key(Key),
    Button(MouseButton),
}

/// Checks a macro for mistakes worth a warning before it plays with `repeat`, in the order of the rows.
pub fn analyze(steps: &[Step], repeat: Repeat) -> Vec<Issue> {
    let mut walk = Walk { issues: Vec::new(), held: Vec::new() };
    walk.list(steps, StepPath::ROOT);
    let Walk { mut issues, held } = walk;

    issues.extend(held.iter().map(|&(_, path)| Issue { kind: IssueKind::InputStillHeld, path }));
    let endless = matches!(repeat, Repeat::UntilStopped | Repeat::For(_));
    if endless && !steps.is_empty() && total_duration(steps) == Some(0) {
        issues.push(Issue { kind: IssueKind::ZeroDurationLoop, path: StepPath::ROOT });
    }

    issues.sort_by_key(|issue| issue.path);
    issues.dedup(); // The keys of one chord are one mistake.
    issues
}

/// How long `steps` take at 1x, in microseconds: `None` if they contain a "repeat forever", `i64::MAX` if the sum
/// does not fit.
pub fn total_duration(steps: &[Step]) -> Option<i64> {
    steps.iter().try_fold(0i64, |total, step| {
        let duration = match step {
            Step::Wait { us } | Step::HoldFor { us, .. } => *us,
            Step::Block(block) => match block.kind {
                BlockKind::Repeat(count) => total_duration(&block.steps)?.saturating_mul(count?.into()),
                BlockKind::HoldWhile(_) => total_duration(&block.steps)?,
            },
            _ => 0,
        };
        Some(total.saturating_add(duration))
    })
}

/// Every step in the tree, blocks included, as the editor numbers its rows.
pub fn count_steps(steps: &[Step]) -> usize {
    steps.iter().map(|step| 1 + step.as_block().map_or(0, |block| count_steps(&block.steps))).sum()
}

/// The 1-based number of the step at `path`: a block, then its steps, in order. `None` if there is no step.
pub fn display_number(steps: &[Step], path: StepPath) -> Option<usize> {
    path.step_in(steps)?;
    let mut level = steps;
    let mut number = 0;
    for &index in path.indices() {
        let (before, rest) = level.split_at(index as usize);
        number += count_steps(before) + 1;
        level = rest[0].as_block().map_or(&[], |block| &block.steps);
    }

    Some(number)
}

struct Walk {
    issues: Vec<Issue>,
    /// What is down, with the step that pressed it last.
    held: Vec<(Held, StepPath)>,
}

impl Walk {
    // One walk per block body is enough for held inputs: a sequence of "press down" and "release" changes what is
    // held to the same result however many times it repeats, because only the last change to each input counts.
    fn list(&mut self, steps: &[Step], parent: StepPath) {
        for (i, step) in steps.iter().enumerate() {
            let path = parent.child(i);
            match step {
                Step::Key { keys, action: KeyAction::Down } => {
                    keys.keys().iter().for_each(|&key| self.press(Held::Key(key), path));
                }
                Step::Key { keys, action: KeyAction::Up } => self.release(&HoldTarget::Keys(*keys)),
                Step::Button { button, direction: Direction::Down, .. } => self.press(Held::Button(*button), path),
                Step::Button { button, direction: Direction::Up, at } => {
                    self.release(&HoldTarget::Mouse { button: *button, at: *at });
                }
                Step::HoldFor { target, .. } => self.release(target),
                Step::Block(block) => {
                    self.block(block, path);
                    if block.kind == BlockKind::Repeat(None) && i + 1 < steps.len() {
                        self.issue(IssueKind::UnreachableAfterForever, parent.child(i + 1));
                        return;
                    }
                }
                _ => {}
            }
        }
    }

    fn block(&mut self, block: &Block, path: StepPath) {
        if block.steps.is_empty() {
            self.issue(IssueKind::EmptyBlock, path);
        } else if block.kind == BlockKind::Repeat(None) && total_duration(&block.steps) == Some(0) {
            self.issue(IssueKind::ZeroDurationLoop, path);
        }

        self.list(&block.steps, path);
        if let BlockKind::HoldWhile(target) = &block.kind {
            self.release(target);
        }
    }

    fn issue(&mut self, kind: IssueKind, path: StepPath) {
        self.issues.push(Issue { kind, path });
    }

    fn press(&mut self, input: Held, path: StepPath) {
        self.held.retain(|(held, _)| *held != input);
        self.held.push((input, path));
    }

    fn release(&mut self, target: &HoldTarget) {
        self.held.retain(|(held, _)| match (target, held) {
            (HoldTarget::Keys(keys), Held::Key(key)) => !keys.keys().contains(key),
            (HoldTarget::Mouse { button, .. }, Held::Button(down)) => button != down,
            _ => true,
        });
    }
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::IssueKind::*;
    use super::*;
    use crate::input::ClickType;
    use crate::input::keys::*;
    use crate::time::Time;

    fn issues(steps: &[Step]) -> Vec<(IssueKind, StepPath)> {
        issues_with(steps, Repeat::Times(1))
    }

    fn issues_with(steps: &[Step], repeat: Repeat) -> Vec<(IssueKind, StepPath)> {
        analyze(steps, repeat).iter().map(|issue| (issue.kind, issue.path)).collect()
    }

    #[test]
    fn total_duration_multiplies_repeats() {
        let steps = [wait(1000), repeat(3, vec![press(F), wait(200), hold_for(W, 2000)])];
        assert_eq!(total_duration(&steps), Some(1_000_000 + 3 * 2_200_000));
    }

    #[test]
    fn total_duration_counts_hold_while_bodies() {
        assert_eq!(total_duration(&[hold_while(SHIFT, vec![wait(5), press(A), wait(7)])]), Some(12_000));
    }

    #[test]
    fn total_duration_is_none_with_forever() {
        assert_eq!(total_duration(&[repeat(2, vec![forever(vec![wait(1)])])]), None);
    }

    #[test]
    fn total_duration_saturates_instead_of_overflowing() {
        let steps = [repeat(1_000_000, vec![repeat(1_000_000, vec![wait(3_600_000)])]), wait(5)];
        assert_eq!(total_duration(&steps), Some(i64::MAX));
    }

    #[test]
    fn a_clean_macro_has_no_issues() {
        let steps =
            [wait(1000), repeat(5, vec![press(F), wait(200), hold_for(W, 2000)]), hold_while(SHIFT, vec![press(A)])];
        assert_eq!(issues(&steps), []);
    }

    #[test]
    fn down_without_up_is_reported_once_at_the_down_step() {
        assert_eq!(issues(&[press(A), down(SHIFT)]), [(InputStillHeld, path(&[1]))]);
        assert_eq!(issues(&[key_step(&[CTRL, S], KeyAction::Down)]), [(InputStillHeld, path(&[0]))]);
    }

    #[test]
    fn mouse_down_without_up_is_reported_inside_blocks() {
        let steps = [repeat(2, vec![wait(1), mouse_down(MouseButton::Left, None)])];
        assert_eq!(issues(&steps), [(InputStillHeld, path(&[0, 1]))]);
    }

    #[test]
    fn down_released_later_or_inside_a_repeat_is_fine() {
        let steps = [
            down(SHIFT),
            repeat(5, vec![press(A)]),
            up(SHIFT),
            repeat(2, vec![down(W), wait(10), up(W)]),
            mouse_down(MouseButton::Left, None),
            mouse_up(MouseButton::Left, None),
        ];
        assert_eq!(issues(&steps), []);
    }

    #[test]
    fn forever_without_waits_is_flagged() {
        assert_eq!(issues(&[forever(vec![press(A)])]), [(ZeroDurationLoop, path(&[0]))]);
    }

    #[test]
    fn a_zero_duration_macro_played_without_end_is_flagged_at_the_root() {
        for repeat in [Repeat::UntilStopped, Repeat::For(Time::from_secs(60))] {
            assert_eq!(issues_with(&[press(A)], repeat), [(ZeroDurationLoop, StepPath::ROOT)]);
        }
    }

    #[test]
    fn finite_or_timed_playback_of_such_a_macro_is_fine() {
        assert_eq!(issues_with(&[press(A)], Repeat::Times(1000)), []);
        assert_eq!(issues_with(&[press(A), wait(1)], Repeat::UntilStopped), []);
        assert_eq!(issues_with(&[], Repeat::UntilStopped), []);
    }

    #[test]
    fn steps_after_forever_are_unreachable() {
        assert_eq!(issues(&[forever(vec![wait(10)]), press(A)]), [(UnreachableAfterForever, path(&[1]))]);
    }

    #[test]
    fn empty_blocks_are_reported() {
        assert_eq!(
            issues(&[repeat(2, vec![]), hold_while(SHIFT, vec![])]),
            [(EmptyBlock, path(&[0])), (EmptyBlock, path(&[1]))]
        );
    }

    // 1 Wait / 2 Repeat / 3 Press F / 4 Wait / 5 HoldWhile / 6 Click
    fn sample() -> Vec<Step> {
        vec![
            wait(1000),
            repeat(5, vec![press(F), wait(200)]),
            hold_while(SHIFT, vec![click(MouseButton::Left, ClickType::Single, Some(at(412, 318)))]),
        ]
    }

    #[test]
    fn counts_blocks_and_their_steps() {
        assert_eq!(count_steps(&sample()), 6);
        assert_eq!(count_steps(&[]), 0);
    }

    #[test]
    fn display_numbers_follow_the_rows() {
        for (indices, number) in [(&[0][..], 1), (&[1], 2), (&[1, 1], 4), (&[2], 5), (&[2, 0], 6)] {
            assert_eq!(display_number(&sample(), path(indices)), Some(number), "{indices:?}");
        }

        for missing in [&[][..], &[3], &[0, 0]] {
            assert_eq!(display_number(&sample(), path(missing)), None, "{missing:?}");
        }
    }
}
