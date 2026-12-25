#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum NavigationKey {
    Up,
    Down,
    PageUp,
    PageDown,
    Home,
    End,
}

impl NavigationKey {
    /// Whether it leads towards the end. With nothing selected, such a key starts at the first entry.
    fn is_forward(self) -> bool {
        matches!(self, NavigationKey::Down | NavigationKey::PageDown | NavigationKey::Home)
    }
}

/// The row a key selects in a list of `count` rows, of which `page` fit in view. It stops at the ends.
pub fn list_target(key: NavigationKey, selected: Option<usize>, count: usize, page: usize) -> Option<usize> {
    let last = count.checked_sub(1)?;
    let Some(selected) = selected else { return Some(if key.is_forward() { 0 } else { last }) };
    let page = page.max(1);
    let target = match key {
        NavigationKey::Up => selected.saturating_sub(1),
        NavigationKey::Down => selected + 1,
        NavigationKey::PageUp => selected.saturating_sub(page),
        NavigationKey::PageDown => selected + page,
        NavigationKey::Home => 0,
        NavigationKey::End => last,
    };
    Some(target.min(last))
}

/// The entry a key highlights in a menu, as the menus of Windows do it: Up and Down go round, and entries that
/// cannot be chosen are skipped. `None` when none can be chosen.
pub fn menu_target(key: NavigationKey, current: Option<usize>, enabled: &[bool], page: usize) -> Option<usize> {
    use NavigationKey::*;
    let count = enabled.len();
    let onward = |start: usize| (start..count).find(|&index| enabled[index]);
    let back = |start: usize| (0..=start.min(count.checked_sub(1)?)).rev().find(|&index| enabled[index]);
    let target = list_target(key, current, count, page)?;
    match (key, current) {
        (Up, Some(current)) => current.checked_sub(1).and_then(back).or_else(|| back(count)),
        (Down, Some(current)) => onward(current + 1).or_else(|| onward(0)),
        (Up | PageUp | End, _) => back(target).or_else(|| onward(target)),
        (Down | PageDown | Home, _) => onward(target).or_else(|| back(target)),
    }
}

/// The next entry after the current one whose text starts with the typed letter, going round.
pub fn letter_target(letter: char, current: Option<usize>, texts: &[&str], enabled: &[bool]) -> Option<usize> {
    let starts = |text: &str| text.chars().next().is_some_and(|first| first.to_lowercase().eq(letter.to_lowercase()));
    let first = current.map_or(0, |current| current + 1);
    let count = texts.len();
    (0..count).map(|moved| (first + moved) % count).find(|&index| enabled[index] && starts(texts[index]))
}

/// The scroll offset nearest to the current one that shows everything from `start` to `end`, or its start when the
/// view is shorter than that.
pub fn reveal(offset: i32, view: i32, start: i32, end: i32) -> i32 {
    offset.max(end - view).min(start)
}

#[cfg(test)]
mod tests {
    use super::NavigationKey::*;
    use super::*;

    const KEYS: [NavigationKey; 6] = [Up, Down, PageUp, PageDown, Home, End];

    fn in_list(selected: Option<usize>, count: usize, page: usize) -> [Option<usize>; 6] {
        KEYS.map(|key| list_target(key, selected, count, page))
    }

    #[test]
    fn list_keys_move_from_the_selected_row_and_stop_at_the_ends() {
        assert_eq!(in_list(Some(5), 10, 4), [4, 6, 1, 9, 0, 9].map(Some));
        assert_eq!(in_list(Some(0), 10, 4), [0, 1, 0, 4, 0, 9].map(Some));
        assert_eq!(in_list(Some(9), 10, 4), [8, 9, 5, 9, 0, 9].map(Some));
    }

    #[test]
    fn with_nothing_selected_a_list_key_starts_at_the_end_it_comes_from() {
        assert_eq!(in_list(None, 10, 4), [9, 0, 9, 0, 0, 9].map(Some));
        assert_eq!(in_list(None, 0, 4), [None; 6]);
    }

    #[test]
    fn a_page_is_at_least_one_row() {
        assert_eq!(in_list(Some(5), 10, 0)[2..4], [Some(4), Some(6)]);
    }

    fn in_menu(current: Option<usize>, enabled: &[bool], page: usize) -> [Option<usize>; 6] {
        KEYS.map(|key| menu_target(key, current, enabled, page))
    }

    #[test]
    fn menu_keys_go_round_but_pages_stop() {
        let enabled = [true; 10];
        assert_eq!(in_menu(Some(0), &enabled, 4), [9, 1, 0, 4, 0, 9].map(Some));
        assert_eq!(in_menu(Some(9), &enabled, 4), [8, 0, 5, 9, 0, 9].map(Some));
        assert_eq!(in_menu(None, &enabled, 4), [9, 0, 9, 0, 0, 9].map(Some));
    }

    #[test]
    fn menu_keys_skip_entries_that_cannot_be_chosen() {
        let gap = [false, true, false, false, true, false];
        assert_eq!(in_menu(Some(1), &gap, 2), [4, 4, 1, 4, 1, 4].map(Some));
        assert_eq!(in_menu(Some(4), &gap, 2), [1, 1, 1, 4, 1, 4].map(Some));
        assert_eq!(in_menu(None, &gap, 2), [4, 1, 4, 1, 1, 4].map(Some));
        assert_eq!(in_menu(Some(1), &[false, true], 2), [Some(1); 6], "the only one");
    }

    #[test]
    fn a_menu_without_a_choice_has_no_target() {
        assert_eq!(in_menu(None, &[false, false], 2), [None; 6]);
        assert_eq!(in_menu(None, &[], 2), [None; 6]);
    }

    #[test]
    fn a_letter_finds_the_next_entry_that_starts_with_it() {
        let texts = ["Hold", "Scroll", "Hold while", "Wait"];
        let find = |letter, current| letter_target(letter, current, &texts, &[true, true, true, false]);
        assert_eq!((find('h', None), find('H', Some(0)), find('h', Some(2))), (Some(0), Some(2), Some(0)));
        assert_eq!((find('s', Some(1)), find('x', Some(1)), find('w', None)), (Some(1), None, None));
        assert_eq!(letter_target('a', None, &[], &[]), None);
    }

    #[test]
    fn revealing_scrolls_only_as_far_as_needed() {
        for (offset, start, end, expected) in [
            (0, 0, 300, 0),
            (50, 60, 200, 50),
            (0, 96, 344, 44),
            (120, 32, 280, 32),
            (0, 100, 448, 100),
            (400, 100, 448, 100),
        ] {
            assert_eq!(reveal(offset, 300, start, end), expected, "{start}..{end} from {offset}");
        }
    }
}
