//! What the editor writes on a step's card, and says about it to a screen reader.

use super::{BlockKind, HoldTarget, KeyAction, Step, StepRow, count_steps, total_duration};
use crate::input::{ClickType, Direction, MouseButton, ScreenPoint, ScrollDirection};
use crate::text::{count, duration, group};

/// The longest text a "Type text" card copies; the card cuts it at its own width anyway.
const PREVIEW: usize = 200;

/// The words of a card. The keys, mouse button or icon in front of them are drawn, not written.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct CardText {
    /// What the step does: "Press", "Hold while". At the right edge of every card.
    pub action: &'static str,
    /// The rest, with the time or the amount first because a narrow card cuts the end: "2 s · at 120, 340".
    pub details: String,
}

impl CardText {
    pub fn new(row: &StepRow, step: &Step) -> CardText {
        CardText { action: action(row, step), details: details(row, step).join(" · ") }
    }
}

/// The keys or the mouse button that a row draws in place of an icon.
pub fn held_input(row: &StepRow, step: &Step) -> Option<HoldTarget> {
    match step {
        _ if row.is_block_end => None,
        Step::Click { button, at, .. } | Step::Button { button, at, .. } => {
            Some(HoldTarget::Mouse { button: *button, at: *at })
        }
        Step::Key { keys, .. } => Some(HoldTarget::Keys(*keys)),
        Step::HoldFor { target, .. } => Some(*target),
        Step::Block(block) => match block.kind {
            BlockKind::HoldWhile(target) => Some(target),
            BlockKind::Repeat(_) => None,
        },
        _ => None,
    }
}

/// The whole row as a sentence: "3. Hold left click, 2 s, at the cursor".
pub fn sentence(row: &StepRow, step: &Step) -> String {
    let mut parts = vec![format!("{}. {}", group(row.number as i64), title(row, step))];
    parts.extend(details(row, step));
    if row.is_folded {
        parts.push("folded".to_string());
    }

    parts.join(", ")
}

/// "14 steps · 13 s", "2 steps · until stopped", "0 steps"
pub fn summary(steps: &[Step]) -> String {
    let number = count_steps(steps);
    match total_duration(steps) {
        Some(0) => step_count(number),
        Some(us) => format!("{} · {}", step_count(number), duration(us)),
        None => format!("{} · until stopped", step_count(number)),
    }
}

/// How long a "Repeat" takes: "2.2 s per pass, 11 s in total". `None` when that says nothing: it takes no time, or
/// something inside never ends.
pub fn repeat_time(steps: &[Step], times: Option<u32>) -> Option<String> {
    let pass = total_duration(steps).filter(|&us| us > 0)?;
    let per_pass = format!("{} per pass", duration(pass));
    Some(match times {
        Some(times) => format!("{per_pass}, {} in total", duration(pass.saturating_mul(times.into()))),
        None => per_pass,
    })
}

/// "3 steps", "1 step"
pub fn step_count(steps: usize) -> String {
    count(steps as i64, "step", "steps")
}

/// "left", as it stands inside a sentence.
fn button_name(button: MouseButton) -> &'static str {
    match button {
        MouseButton::Left => "left",
        MouseButton::Right => "right",
        MouseButton::Middle => "middle",
        MouseButton::X1 => "X1",
        MouseButton::X2 => "X2",
    }
}

fn action(row: &StepRow, step: &Step) -> &'static str {
    match step {
        Step::Block(block) => match (&block.kind, row.is_block_end) {
            (BlockKind::Repeat(_), false) => "Repeat",
            (BlockKind::Repeat(_), true) => "End of repeat",
            (BlockKind::HoldWhile(_), false) => "Hold while",
            (BlockKind::HoldWhile(_), true) => "End of hold",
        },
        Step::Wait { .. } => "Wait",
        Step::Click { click_type: ClickType::Single, .. } => "Click",
        Step::Click { click_type: ClickType::Double, .. } => "Double click",
        Step::Button { direction: Direction::Down, .. } | Step::Key { action: KeyAction::Down, .. } => "Start holding",
        Step::Button { direction: Direction::Up, .. } | Step::Key { action: KeyAction::Up, .. } => "Release",
        Step::Scroll { .. } => "Scroll",
        Step::Move { .. } => "Move cursor",
        Step::Key { action: KeyAction::Press, .. } => "Press",
        Step::HoldFor { .. } => "Hold",
        Step::Text(_) => "Type",
    }
}

fn details(row: &StepRow, step: &Step) -> Vec<String> {
    if row.is_block_end {
        return Vec::new();
    }

    if let (true, Some(run)) = (row.is_folded, &row.run) {
        let mut details = vec![format!("×{}", group(run.moves as i64))];
        details.extend((run.us > 0).then(|| duration(run.us)));
        return details;
    }

    match step {
        Step::Wait { us } => vec![duration(*us)],
        Step::Click { at, .. } | Step::Button { at, .. } => vec![position(*at)],
        Step::Scroll { ticks, at, .. } => vec![count((*ticks).into(), "tick", "ticks"), position(*at)],
        Step::Move { to, .. } => vec![format!("to {}, {}", to.x, to.y)],
        Step::Key { .. } => Vec::new(),
        Step::HoldFor { target, us } => {
            let mut details = vec![duration(*us)];
            if let HoldTarget::Mouse { at, .. } = target {
                details.push(position(*at));
            }

            details
        }
        Step::Text(text) => vec![format!("“{}”", preview(text))],
        Step::Block(block) => {
            let mut details = Vec::new();
            match block.kind {
                BlockKind::Repeat(None) => details.push("until stopped".to_string()),
                BlockKind::Repeat(Some(times)) => {
                    details.push(count(times.into(), "time", "times"));
                    details.extend(block_time(step));
                }
                BlockKind::HoldWhile(_) => details.extend(block_time(step)),
            }

            if row.is_folded {
                details.push(step_count(count_steps(&block.steps)));
            }

            // The button is held wherever the steps take the cursor, so only a fixed place tells something.
            if let BlockKind::HoldWhile(HoldTarget::Mouse { at: at @ Some(_), .. }) = block.kind {
                details.push(position(at));
            }

            details
        }
    }
}

fn block_time(step: &Step) -> Option<String> {
    match total_duration(std::slice::from_ref(step)) {
        Some(0) => None,
        Some(us) => Some(duration(us)),
        None => Some("never ends".to_string()),
    }
}

fn title(row: &StepRow, step: &Step) -> String {
    let action = action(row, step);
    match held_input(row, step) {
        Some(HoldTarget::Keys(keys)) if matches!(step, Step::Block(_)) => format!("{action}: {keys}"),
        Some(HoldTarget::Mouse { button, .. }) if matches!(step, Step::Block(_)) => {
            format!("{action}: {} click", button_name(button))
        }
        Some(HoldTarget::Keys(keys)) => format!("{action} {keys}"),
        Some(HoldTarget::Mouse { button, .. }) if matches!(step, Step::Click { .. }) => {
            let name = button_name(button);
            let capital = name[..1].to_uppercase() + &name[1..];
            format!("{capital} {}", action.to_lowercase())
        }
        Some(HoldTarget::Mouse { button, .. }) => format!("{action} {} click", button_name(button)),
        None => match step {
            Step::Scroll { direction, .. } => format!("{action} {}", direction_name(*direction)),
            Step::Text(_) => "Type text".to_string(),
            _ => action.to_string(),
        },
    }
}

fn direction_name(direction: ScrollDirection) -> &'static str {
    match direction {
        ScrollDirection::Up => "up",
        ScrollDirection::Down => "down",
        ScrollDirection::Left => "left",
        ScrollDirection::Right => "right",
    }
}

/// Coordinates are places, not amounts: no thousands separator.
fn position(at: Option<ScreenPoint>) -> String {
    match at {
        Some(at) => format!("at {}, {}", at.x, at.y),
        None => "at the cursor".to_string(),
    }
}

fn preview(text: &str) -> String {
    text.chars().take(PREVIEW).map(|c| if c.is_control() { ' ' } else { c }).collect()
}

#[cfg(test)]
mod tests {
    use super::super::MacroEditor;
    use super::super::builders::*;
    use super::*;
    use crate::input::keys::*;

    /// "details | action" of every row.
    fn cards(editor: &MacroEditor) -> Vec<String> {
        let card = |row| CardText::new(row, editor.step(row));
        editor.rows().iter().map(card).map(|card| format!("{} | {}", card.details, card.action)).collect()
    }

    fn card(step: Step) -> String {
        cards(&MacroEditor::new(vec![step])).remove(0)
    }

    fn said(step: Step) -> String {
        let editor = MacroEditor::new(vec![step]);
        sentence(&editor.rows()[0], editor.step(&editor.rows()[0]))
    }

    fn folded(steps: Vec<Step>, row: usize) -> MacroEditor {
        let mut editor = MacroEditor::new(steps);
        editor.select(row);
        editor.set_folded(true);
        editor
    }

    #[test]
    fn a_card_says_what_the_step_does_and_starts_the_details_with_the_time_or_amount() {
        use MouseButton::*;
        let here = Some(at(1200, -340));
        for (step, text) in [
            (wait(1500), "1.5 s | Wait"),
            (click(Left, ClickType::Single, None), "at the cursor | Click"),
            (click(X1, ClickType::Double, here), "at 1200, -340 | Double click"),
            (mouse_down(Right, here), "at 1200, -340 | Start holding"),
            (mouse_up(Right, None), "at the cursor | Release"),
            (scroll(ScrollDirection::Down, 1, None), "1 tick · at the cursor | Scroll"),
            (scroll(ScrollDirection::Left, 12, here), "12 ticks · at 1200, -340 | Scroll"),
            (move_to(5000, 7), "to 5000, 7 | Move cursor"),
            (press(F), " | Press"),
            (down(F), " | Start holding"),
            (up(F), " | Release"),
            (hold_for(W, 2000), "2 s | Hold"),
            (hold_mouse_for(Left, here, 200), "200 ms · at 1200, -340 | Hold"),
            (hold_mouse_for(Left, None, 200), "200 ms · at the cursor | Hold"),
        ] {
            assert_eq!(card(step.clone()), text, "{step:?}");
        }
    }

    #[test]
    fn typed_text_is_one_line_of_at_most_200_characters() {
        assert_eq!(card(text("a\r\nb\tc")), "“a  b c” | Type");
        assert_eq!(card(text(&"é".repeat(300))), format!("“{}” | Type", "é".repeat(200)));
    }

    #[test]
    fn a_block_adds_up_its_steps() {
        let inside = || vec![wait(1000), hold_for(W, 1200)];
        for (step, text) in [
            (repeat(5, inside()), "5 times · 11 s | Repeat"),
            (repeat(1, vec![]), "1 time | Repeat"),
            (repeat(1000, vec![press(A)]), "1,000 times | Repeat"),
            (forever(inside()), "until stopped | Repeat"),
            (repeat(5, vec![forever(inside())]), "5 times · never ends | Repeat"),
            (hold_while(SHIFT, inside()), "2.2 s | Hold while"),
            (hold_while(SHIFT, vec![]), " | Hold while"),
            (hold_mouse_while(MouseButton::Left, None, inside()), "2.2 s | Hold while"),
            (hold_mouse_while(MouseButton::Left, Some(at(3, 4)), inside()), "2.2 s · at 3, 4 | Hold while"),
        ] {
            assert_eq!(card(step.clone()), text, "{step:?}");
        }
    }

    #[test]
    fn a_folded_row_says_how_much_it_hides() {
        let block = repeat(5, vec![wait(1000), repeat(2, vec![press(A)])]);
        assert_eq!(cards(&folded(vec![block], 0)), ["5 times · 5 s · 3 steps | Repeat"]);

        let moves = vec![move_to(1, 1), wait(1200), move_to(2, 2), wait(1200), move_to(3, 3)];
        assert_eq!(cards(&MacroEditor::new(moves)), ["×3 · 2.4 s | Move cursor"]);
        assert_eq!(cards(&MacroEditor::new(vec![move_to(1, 1), move_to(2, 2)])), ["×2 | Move cursor"]);
    }

    #[test]
    fn a_closing_row_only_says_what_ends() {
        let blocks = vec![repeat(2, vec![]), hold_while(SHIFT, vec![])];
        assert_eq!(
            cards(&MacroEditor::new(blocks)),
            ["2 times | Repeat", " | End of repeat", " | Hold while", " | End of hold"]
        );
    }

    #[test]
    fn a_row_draws_the_keys_or_button_it_uses() {
        let held = |step: Step| {
            let editor = MacroEditor::new(vec![step]);
            editor.rows().iter().map(|row| held_input(row, editor.step(row))).collect::<Vec<_>>()
        };
        let keys = Some(HoldTarget::Keys(chord(&[CTRL, S])));
        let left = Some(HoldTarget::Mouse { button: MouseButton::Left, at: None });
        assert_eq!(held(key_step(&[CTRL, S], KeyAction::Press)), [keys]);
        assert_eq!(held(click(MouseButton::Left, ClickType::Single, None)), [left]);
        assert_eq!(held(mouse_up(MouseButton::Left, None)), [left]);
        assert_eq!(held(hold_mouse_for(MouseButton::Left, None, 5)), [left]);
        assert_eq!(held(hold_mouse_while(MouseButton::Left, None, vec![])), [left, None]);
        for step in [wait(1), scroll(ScrollDirection::Up, 1, None), move_to(1, 1), text("a")] {
            assert_eq!(held(step), [None]);
        }
    }

    #[test]
    fn a_screen_reader_gets_a_sentence() {
        use MouseButton::*;
        for (step, text) in [
            (wait(1500), "1. Wait, 1.5 s"),
            (click(Left, ClickType::Single, None), "1. Left click, at the cursor"),
            (click(X1, ClickType::Double, Some(at(1, 2))), "1. X1 double click, at 1, 2"),
            (mouse_down(Right, None), "1. Start holding right click, at the cursor"),
            (hold_mouse_for(Middle, None, 2000), "1. Hold middle click, 2 s, at the cursor"),
            (scroll(ScrollDirection::Down, 3, None), "1. Scroll down, 3 ticks, at the cursor"),
            (move_to(1, 2), "1. Move cursor, to 1, 2"),
            (key_step(&[CTRL, S], KeyAction::Press), "1. Press Ctrl+S"),
            (down(F), "1. Start holding F"),
            (hold_for(F, 2000), "1. Hold F, 2 s"),
            (text("hi"), "1. Type text, “hi”"),
            (repeat(5, vec![wait(200)]), "1. Repeat, 5 times, 1 s"),
            (hold_while(SHIFT, vec![]), "1. Hold while: Shift"),
            (hold_mouse_while(Left, None, vec![]), "1. Hold while: left click"),
        ] {
            assert_eq!(said(step.clone()), text, "{step:?}");
        }

        let editor = folded(vec![wait(1), hold_while(SHIFT, vec![press(A)])], 1);
        let row = &editor.rows()[1];
        assert_eq!(sentence(row, editor.step(row)), "2. Hold while: Shift, 1 step, folded");
    }

    #[test]
    fn a_macro_is_summed_up_in_one_line() {
        for (steps, text) in [
            (vec![], "0 steps"),
            (vec![press(A)], "1 step"),
            (vec![repeat(5, vec![wait(1000), press(A)]), wait(500)], "4 steps · 5.5 s"),
            (vec![forever(vec![wait(1)])], "2 steps · until stopped"),
        ] {
            assert_eq!(summary(&steps), text);
        }
    }

    #[test]
    fn the_time_of_a_repeat() {
        let steps = [wait(1000), hold_for(W, 1200)];
        assert_eq!(repeat_time(&steps, Some(5)).as_deref(), Some("2.2 s per pass, 11 s in total"));
        assert_eq!(repeat_time(&steps, None).as_deref(), Some("2.2 s per pass"));
        assert_eq!(repeat_time(&[press(A)], Some(5)), None);
        assert_eq!(repeat_time(&[forever(vec![wait(1)])], Some(5)), None);
    }
}
