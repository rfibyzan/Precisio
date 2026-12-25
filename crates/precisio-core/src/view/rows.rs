/// Rows of different heights below each other, as a scrolled list lays them out. All of it in design pixels, whole
/// ones: hundreds of thousands of rows add up to more than a fraction keeps apart.
#[derive(Clone, Debug, Default)]
pub struct RowStack {
    /// The top of each row, and where one after the last would start.
    tops: Vec<i32>,
    gap: i32,
    /// Below the last row; it scrolls with the rows.
    below: i32,
}

impl RowStack {
    pub fn new(heights: impl IntoIterator<Item = i32>, gap: i32, above: i32, below: i32) -> RowStack {
        let mut next = above;
        let mut tops = vec![next];
        tops.extend(heights.into_iter().map(|height| {
            next += height + gap;
            next
        }));
        RowStack { tops, gap, below }
    }

    fn count(&self) -> usize {
        self.tops.len().saturating_sub(1)
    }

    /// How much there is to scroll through.
    pub fn height(&self) -> i32 {
        if self.count() == 0 { 0 } else { self.bottom(self.count() - 1) + self.below }
    }

    pub fn top(&self, row: usize) -> i32 {
        self.tops[row]
    }

    pub fn bottom(&self, row: usize) -> i32 {
        self.tops[row + 1] - self.gap
    }

    /// The row at `y`; none in the gap between two.
    pub fn row_at(&self, y: i32) -> Option<usize> {
        let row = self.first_below(y);
        (row < self.count() && y >= self.top(row)).then_some(row)
    }

    /// The first row that reaches below `y`: where painting starts. The number of rows when none does.
    pub fn first_below(&self, y: i32) -> usize {
        self.tops.get(1..).unwrap_or_default().partition_point(|next| next - self.gap <= y)
    }

    /// The line nearest to `y`, for what is dropped there: above the row given back, or below the last one.
    pub fn line_near(&self, y: i32) -> usize {
        (0..self.count()).find(|&row| y < (self.top(row) + self.bottom(row)) / 2).unwrap_or(self.count())
    }

    /// What to bring into view with a row: the gaps around it, or everything up to the end of the list.
    pub fn surroundings(&self, row: usize) -> (i32, i32) {
        let start = if row == 0 { 0 } else { self.top(row) - self.gap };
        (start, if row + 1 == self.count() { self.height() } else { self.tops[row + 1] })
    }
}

/// The handle of a scroll bar: where it starts on its track, and how long it is.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct ScrollHandle {
    pub start: f32,
    pub length: f32,
}

impl ScrollHandle {
    /// The handle for a view of `view` at `offset` in `content`, on a track of `track`; at least `least` long, so it
    /// can be grabbed. `None` when everything is in view.
    pub fn new(offset: i32, view: i32, content: i32, track: f32, least: f32) -> Option<ScrollHandle> {
        let hidden = content - view;
        if hidden <= 0 {
            return None;
        }

        let length = Self::length(view, content, track, least);
        let start = (track - length) * (offset as f32 / hidden as f32).clamp(0.0, 1.0);
        Some(ScrollHandle { start, length })
    }

    /// The offset that puts the start of the handle at `start`.
    pub fn offset_at(start: f32, view: i32, content: i32, track: f32, least: f32) -> i32 {
        let hidden = (content - view).max(0);
        let room = track - Self::length(view, content, track, least);
        if room <= 0.0 { 0 } else { (f64::from((start / room).clamp(0.0, 1.0)) * f64::from(hidden)).round() as i32 }
    }

    fn length(view: i32, content: i32, track: f32, least: f32) -> f32 {
        (track * view as f32 / content.max(1) as f32).max(least).min(track)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Rows at 4–44, 49–89, 94–114, 119–159, with 8 below the last.
    fn rows() -> RowStack {
        RowStack::new([40, 40, 20, 40], 5, 4, 8)
    }

    #[test]
    fn rows_stand_below_each_other_with_gaps() {
        let rows = rows();
        assert_eq!((0..4).map(|row| rows.top(row)).collect::<Vec<_>>(), [4, 49, 94, 119]);
        assert_eq!((rows.bottom(0), rows.bottom(2), rows.bottom(3)), (44, 114, 159));
        assert_eq!(rows.height(), 167);
        assert_eq!(RowStack::new([], 5, 4, 8).height(), 0);
    }

    #[test]
    fn a_point_is_on_a_row_or_on_none() {
        let rows = rows();
        for (y, row) in [(3, None), (4, Some(0)), (43, Some(0)), (44, None), (48, None), (49, Some(1)), (113, Some(2))]
        {
            assert_eq!(rows.row_at(y), row, "at {y}");
        }

        assert_eq!((rows.row_at(158), rows.row_at(159), rows.row_at(5000)), (Some(3), None, None));
        assert_eq!(RowStack::default().row_at(0), None);
    }

    #[test]
    fn painting_starts_at_the_first_row_in_view() {
        let rows = rows();
        for (offset, first) in [(0, 0), (43, 0), (44, 1), (60, 1), (114, 3), (9000, 4)] {
            assert_eq!(rows.first_below(offset), first, "from {offset}");
        }
    }

    #[test]
    fn a_dragged_row_drops_at_the_nearest_line() {
        let rows = rows();
        for (y, line) in [(-50, 0), (0, 0), (20, 0), (27, 1), (49, 1), (68, 1), (72, 2), (130, 3), (150, 4), (900, 4)] {
            assert_eq!(rows.line_near(y), line, "at {y}");
        }

        assert_eq!(RowStack::default().line_near(10), 0);
    }

    #[test]
    fn a_row_shows_with_the_gap_around_it_and_the_ends_whole() {
        let rows = rows();
        assert_eq!((rows.surroundings(0), rows.surroundings(1), rows.surroundings(3)), ((0, 49), (44, 94), (114, 167)));
    }

    #[test]
    fn a_scroll_handle_shows_the_part_in_view() {
        let handle = |offset| ScrollHandle::new(offset, 300, 1200, 288.0, 24.0).unwrap();
        assert_eq!(handle(0), ScrollHandle { start: 0.0, length: 72.0 });
        assert_eq!(handle(900), ScrollHandle { start: 216.0, length: 72.0 });
        assert_eq!(handle(450).start, 108.0);
        assert_eq!(ScrollHandle::new(0, 300, 300, 288.0, 24.0), None, "all of it is in view");
        assert_eq!(ScrollHandle::new(0, 300, 1_000_000, 288.0, 24.0).unwrap().length, 24.0, "it can still be grabbed");
    }

    #[test]
    fn dragging_a_scroll_handle_scrolls() {
        let offset = |start| ScrollHandle::offset_at(start, 300, 1200, 288.0, 24.0);
        assert_eq!((offset(0.0), offset(108.0), offset(216.0)), (0, 450, 900));
        assert_eq!((offset(-40.0), offset(900.0)), (0, 900), "it stops at the ends");
        assert_eq!(ScrollHandle::offset_at(50.0, 300, 200, 288.0, 24.0), 0);
    }
}
