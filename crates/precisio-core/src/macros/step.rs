use std::cmp::Ordering;
use std::fmt;
use std::hash::{Hash, Hasher};

use crate::input::{ClickType, Direction, KeyChord, MouseButton, ScreenPoint, ScrollDirection};

/// How deeply blocks may nest; a step outside any block is at depth 0. Files that go deeper are not opened, so
/// every [`StepPath`] fits its fixed size.
pub const MAX_DEPTH: usize = 8;

/// What is done to the keys of a key step.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum KeyAction {
    /// Down then up, as one quick press.
    Press,
    Down,
    Up,
}

/// One step of a macro. Durations are whole microseconds; `at` is a fixed position, or `None` for wherever the
/// cursor is. [`Step::is_valid`] says what the other values may be.
#[derive(Clone, Debug, PartialEq, Eq, Hash)]
pub enum Step {
    /// Lets time pass. The only step besides `HoldFor` that takes time.
    Wait {
        us: i64,
    },
    Click {
        button: MouseButton,
        click_type: ClickType,
        at: Option<ScreenPoint>,
    },
    /// A mouse button going down or up on its own, as recordings have it.
    Button {
        button: MouseButton,
        direction: Direction,
        at: Option<ScreenPoint>,
    },
    Scroll {
        direction: ScrollDirection,
        ticks: u32,
        at: Option<ScreenPoint>,
    },
    Move {
        to: ScreenPoint,
        /// Whether the run of moves this one belongs to is open in the editor.
        open: View,
    },
    Key {
        keys: KeyChord,
        action: KeyAction,
    },
    /// Holds keys or a mouse button for a time, then releases it.
    HoldFor {
        target: HoldTarget,
        us: i64,
    },
    /// Types text as Unicode characters, independent of the keyboard layout.
    Text(Box<str>),
    Block(Box<Block>),
}

/// A step that contains other steps.
#[derive(Clone, Debug, PartialEq, Eq, Hash)]
pub struct Block {
    pub kind: BlockKind,
    pub steps: Vec<Step>,
    /// Whether the editor shows only the block's first row.
    pub folded: View,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum BlockKind {
    /// How many times to run the steps, or `None` to run them until stopped.
    Repeat(Option<u32>),
    /// Holds keys or a mouse button while the steps run, and releases it afterwards.
    HoldWhile(HoldTarget),
}

/// What a hold step holds down.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum HoldTarget {
    Keys(KeyChord),
    Mouse { button: MouseButton, at: Option<ScreenPoint> },
}

/// Something about how the editor shows a step, kept in the step so that it moves, copies and comes back with it.
/// It is no part of the macro: it is not saved, and always compares equal.
#[derive(Clone, Copy, Debug, Default)]
pub struct View(pub bool);

impl PartialEq for View {
    fn eq(&self, _: &View) -> bool {
        true
    }
}

impl Eq for View {}

impl Hash for View {
    fn hash<H: Hasher>(&self, _: &mut H) {}
}

impl Step {
    /// Longest wait or hold: one day, like the auto clicker's longest interval.
    pub const MAX_US: i64 = 86_400_000_000;
    pub const MIN_HOLD_US: i64 = 1_000;
    pub const MAX_TICKS: u32 = 100;
    pub const MAX_REPEAT: u32 = 1_000_000;
    /// In UTF-16 units, as they are typed.
    pub const MAX_TEXT: usize = 10_000;

    pub fn repeat(count: Option<u32>, steps: Vec<Step>) -> Step {
        Step::block(BlockKind::Repeat(count), steps)
    }

    pub fn block(kind: BlockKind, steps: Vec<Step>) -> Step {
        Step::Block(Box::new(Block { kind, steps, folded: View(false) }))
    }

    pub fn move_to(to: ScreenPoint) -> Step {
        Step::Move { to, open: View(false) }
    }

    pub fn as_block(&self) -> Option<&Block> {
        match self {
            Step::Block(block) => Some(block),
            _ => None,
        }
    }

    /// Whether the step still nests no deeper than [`MAX_DEPTH`] when it is put in a list at `level`.
    pub fn fits(&self, level: usize) -> bool {
        match self {
            Step::Block(block) => level <= MAX_DEPTH && block.steps.iter().all(|step| step.fits(level + 1)),
            _ => level <= MAX_DEPTH + 1,
        }
    }

    /// Whether every value is in its range. The steps inside a block are not looked at.
    pub fn is_valid(&self) -> bool {
        match self {
            Step::Wait { us } => (0..=Self::MAX_US).contains(us),
            Step::Scroll { ticks, .. } => (1..=Self::MAX_TICKS).contains(ticks),
            Step::HoldFor { us, .. } => (Self::MIN_HOLD_US..=Self::MAX_US).contains(us),
            Step::Text(text) => !text.is_empty() && text.encode_utf16().count() <= Self::MAX_TEXT,
            Step::Block(block) => match block.kind {
                BlockKind::Repeat(count) => count.is_none_or(|count| (1..=Self::MAX_REPEAT).contains(&count)),
                BlockKind::HoldWhile(_) => true,
            },
            Step::Click { .. } | Step::Button { .. } | Step::Move { .. } | Step::Key { .. } => true,
        }
    }
}

/// Where a step sits: its index in each enclosing list, from the top level down. Empty for the macro as a whole.
#[derive(Clone, Copy, Default, PartialEq, Eq)]
pub struct StepPath {
    len: u8,
    /// Unused places hold 0, so equal paths have equal bytes.
    indices: [u32; MAX_DEPTH + 1],
}

impl StepPath {
    /// The macro as a whole: the parent of every step outside a block.
    pub const ROOT: StepPath = StepPath { len: 0, indices: [0; MAX_DEPTH + 1] };

    pub fn new(indices: &[usize]) -> StepPath {
        indices.iter().fold(StepPath::ROOT, |path, &index| path.child(index))
    }

    pub fn indices(&self) -> &[u32] {
        &self.indices[..self.len as usize]
    }

    /// 1 for a step outside any block, one more for each block around it, and 0 for the root.
    pub fn level(&self) -> usize {
        self.len as usize
    }

    #[must_use]
    pub fn child(mut self, index: usize) -> StepPath {
        self.indices[self.len as usize] = index as u32;
        self.len += 1;
        self
    }

    /// The path of the enclosing block, and the index in it. `None` for the root.
    pub fn split_last(mut self) -> Option<(StepPath, usize)> {
        self.len = self.len.checked_sub(1)?;
        let last = std::mem::take(&mut self.indices[self.len as usize]);
        Some((self, last as usize))
    }

    /// The path of the step or block around this one at `level`.
    #[must_use]
    pub fn up_to(&self, level: usize) -> StepPath {
        let mut path = StepPath { len: level as u8, ..StepPath::ROOT };
        path.indices[..level].copy_from_slice(&self.indices()[..level]);
        path
    }

    /// Whether the step is somewhere inside the block at `parent`.
    pub fn is_under(&self, parent: &StepPath) -> bool {
        self.len > parent.len && self.indices().starts_with(parent.indices())
    }

    /// The list of the block at this path, or the top level for the root.
    pub fn list_in<'a>(&self, steps: &'a [Step]) -> Option<&'a [Step]> {
        self.indices().iter().try_fold(steps, |level, &index| Some(&level.get(index as usize)?.as_block()?.steps[..]))
    }

    /// The list of the block at this path, to change it. Panics if there is no block: only for a path taken from
    /// these same steps.
    pub(super) fn list_mut<'a>(&self, steps: &'a mut Vec<Step>) -> &'a mut Vec<Step> {
        self.indices().iter().fold(steps, |level, &index| match &mut level[index as usize] {
            Step::Block(block) => &mut block.steps,
            step => panic!("{step:?} in {self:?} is not a block"),
        })
    }

    /// The step at this path.
    pub fn step_in<'a>(&self, steps: &'a [Step]) -> Option<&'a Step> {
        let (parent, index) = self.split_last()?;
        parent.list_in(steps)?.get(index)
    }
}

/// The order of the rows: a block before its steps.
impl Ord for StepPath {
    fn cmp(&self, other: &StepPath) -> Ordering {
        self.indices().cmp(other.indices())
    }
}

impl PartialOrd for StepPath {
    fn partial_cmp(&self, other: &StepPath) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

/// "1.0.2"
impl fmt::Display for StepPath {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        for (i, index) in self.indices().iter().enumerate() {
            write!(f, "{}{index}", if i > 0 { "." } else { "" })?;
        }

        Ok(())
    }
}

impl fmt::Debug for StepPath {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(f, "[{self}]")
    }
}

#[cfg(test)]
mod tests {
    use super::super::builders::*;
    use super::*;
    use crate::input::keys::*;

    #[test]
    fn a_step_is_small_because_a_recording_holds_hundreds_of_thousands() {
        assert!(size_of::<Step>() <= 32, "{} bytes", size_of::<Step>());
    }

    #[test]
    fn steps_compare_by_content_and_ignore_the_view() {
        let block = |steps| repeat(3, steps);
        assert_eq!(block(vec![wait(5)]), block(vec![wait(5)]));
        assert_ne!(block(vec![press(A)]), block(vec![press(B)]));

        let mut folded = block(vec![wait(5)]);
        if let Step::Block(b) = &mut folded {
            b.folded = View(true);
        }

        assert_eq!(folded, block(vec![wait(5)]));
    }

    #[test]
    fn values_out_of_range_are_not_valid() {
        let valid = [
            Step::Wait { us: 0 },
            Step::Wait { us: Step::MAX_US },
            hold_for(W, 1),
            scroll(ScrollDirection::Down, 100, None),
            repeat(1_000_000, vec![]),
            forever(vec![]),
            text(&"a".repeat(10_000)),
        ];
        assert_eq!(valid.iter().find(|step| !step.is_valid()), None);

        let invalid = [
            Step::Wait { us: -1 },
            Step::Wait { us: Step::MAX_US + 1 },
            Step::HoldFor { target: HoldTarget::Keys(W.into()), us: 999 },
            Step::HoldFor { target: HoldTarget::Keys(W.into()), us: Step::MAX_US + 1 },
            scroll(ScrollDirection::Down, 0, None),
            scroll(ScrollDirection::Down, 101, None),
            repeat(0, vec![]),
            repeat(1_000_001, vec![]),
            text(""),
            text(&"a".repeat(10_001)),
            text(&"😀".repeat(5_001)),
        ];
        assert_eq!(invalid.iter().find(|step| step.is_valid()), None);
    }

    #[test]
    fn blocks_fit_eight_levels_deep() {
        assert!(wait(1).fits(9) && repeat(2, vec![wait(1)]).fits(8));
        assert!(!repeat(2, vec![]).fits(9) && !repeat(2, vec![wait(1), repeat(2, vec![])]).fits(8));
    }

    #[test]
    fn paths_lead_to_steps() {
        let steps = [wait(1), repeat(2, vec![press(A), press(B)])];
        assert_eq!(path(&[1, 1]).step_in(&steps), Some(&press(B)));
        assert_eq!(path(&[1]).list_in(&steps).map(<[Step]>::len), Some(2));
        assert_eq!(StepPath::ROOT.list_in(&steps).map(<[Step]>::len), Some(2));
        for missing in [path(&[2]), path(&[0, 0]), path(&[1, 2]), StepPath::ROOT] {
            assert_eq!(missing.step_in(&steps), None, "{missing:?}");
        }
    }

    #[test]
    fn paths_print_compare_and_split() {
        let deep = path(&[1, 0, 2]);
        assert_eq!(deep.to_string(), "1.0.2");
        assert_eq!(deep.split_last(), Some((path(&[1, 0]), 2)));
        assert_eq!(StepPath::ROOT.split_last(), None);
        assert_eq!(deep.up_to(1), path(&[1]));
        assert!(deep.is_under(&path(&[1])) && deep.is_under(&StepPath::ROOT));
        assert!(!deep.is_under(&deep) && !deep.is_under(&path(&[0])));

        let mut paths = [path(&[2]), path(&[1, 0]), path(&[1]), path(&[0, 9])];
        paths.sort();
        assert_eq!(paths, [path(&[0, 9]), path(&[1]), path(&[1, 0]), path(&[2])]);
    }
}
