using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>Selecting several steps, and Bungkus / Buka bungkus.</summary>
public class MacroEditorSelectionTests
{
    // Rows: 0 Wait(1) / 1 Repeat / 2 Press F / 3 Wait(2) / 4 end of Repeat / 5 Wait(3) / 6 Wait(4)
    private static StepList Sample() => StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3), Wait(4));

    private static MacroEditor EditorAt(StepList steps, int row)
    {
        var editor = new MacroEditor(steps);
        editor.Select(row);
        return editor;
    }

    private static (int First, int Last) Range(MacroEditor editor) => (editor.SelectionStart, editor.SelectionEnd);

    private static RepeatStep RepeatTwice(StepList steps) => new(2, steps);

    [Fact]
    public void A_single_selection_covers_its_row_or_its_whole_block()
    {
        EditorAt(Sample(), 0).Should().Match<MacroEditor>(e => e.SelectionStart == 0 && e.SelectionEnd == 0 && e.SelectedCount == 1);

        MacroEditor block = EditorAt(Sample(), 1);
        Range(block).Should().Be((1, 4));
        block.SelectedCount.Should().Be(1);

        Range(EditorAt(Sample(), 4)).Should().Be((1, 4), "a block end selects its block");
    }

    [Fact]
    public void Nothing_selected_has_an_empty_range()
    {
        var editor = new MacroEditor(StepList.Empty);

        Range(editor).Should().Be((-1, -1));
        editor.SelectedCount.Should().Be(0);
    }

    [Fact]
    public void ExtendTo_selects_the_steps_between_the_anchor_and_the_row()
    {
        MacroEditor editor = EditorAt(Sample(), 0);

        editor.ExtendTo(5);

        Range(editor).Should().Be((0, 5));
        editor.SelectedCount.Should().Be(3);
        editor.Selected.Should().Be(5, "the row clicked last is the active row");
    }

    [Fact]
    public void ExtendTo_upwards_keeps_the_anchor()
    {
        MacroEditor editor = EditorAt(Sample(), 6);

        editor.ExtendTo(1);

        Range(editor).Should().Be((1, 6));
        editor.Selected.Should().Be(1);
    }

    [Fact]
    public void ExtendTo_a_row_inside_a_sibling_block_takes_the_whole_block()
    {
        MacroEditor editor = EditorAt(Sample(), 6);

        editor.ExtendTo(3);

        Range(editor).Should().Be((1, 6));
        editor.SelectedCount.Should().Be(3);
    }

    [Fact]
    public void ExtendTo_a_row_outside_the_anchors_level_selects_that_row_alone()
    {
        MacroEditor editor = EditorAt(Sample(), 2);

        editor.ExtendTo(6);

        Range(editor).Should().Be((6, 6));
        editor.SelectedCount.Should().Be(1);
    }

    [Fact]
    public void Extend_moves_the_active_end_one_step_at_its_level()
    {
        MacroEditor editor = EditorAt(Sample(), 0);

        editor.Extend(1).Should().BeTrue();
        Range(editor).Should().Be((0, 4));
        editor.Extend(1).Should().BeTrue();
        Range(editor).Should().Be((0, 5));
        editor.Extend(-1).Should().BeTrue();
        Range(editor).Should().Be((0, 4));
    }

    [Fact]
    public void Extend_past_the_ends_of_its_level_is_refused()
    {
        MacroEditor editor = EditorAt(Sample(), 2);

        editor.Extend(-1).Should().BeFalse();
        editor.Extend(1).Should().BeTrue();
        editor.Extend(1).Should().BeFalse();
        Range(editor).Should().Be((2, 3));
    }

    [Fact]
    public void Select_after_a_range_selects_one_row_again()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ExtendTo(6);

        editor.Select(5);

        Range(editor).Should().Be((5, 5));
    }

    [Fact]
    public void Delete_removes_every_selected_step_as_one_undo_entry()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ExtendTo(5);

        editor.Delete().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(4)));
        Range(editor).Should().Be((0, 0));
        editor.Undo().Should().BeTrue();
        editor.Steps.Should().Equal(Sample());
        Range(editor).Should().Be((0, 5));
    }

    [Fact]
    public void Delete_of_the_last_steps_selects_the_step_before()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.Delete();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2))));
        Range(editor).Should().Be((1, 4));
    }

    [Fact]
    public void Duplicate_copies_the_range_after_it_and_selects_the_copies()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.Duplicate().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3), Wait(4), Wait(3), Wait(4)));
        Range(editor).Should().Be((7, 8));
    }

    [Fact]
    public void MoveUp_moves_the_range_past_the_previous_action()
    {
        StepList steps = StepList.Of(Wait(1), Wait(2), Wait(3), Wait(4));
        MacroEditor editor = EditorAt(steps, 1);
        editor.ExtendTo(2);

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(2), Wait(3), Wait(1), Wait(4)));
        Range(editor).Should().Be((0, 1));
    }

    [Fact]
    public void MoveUp_moves_the_range_into_the_block_above_as_its_last_steps()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2), Wait(3), Wait(4))));
        Range(editor).Should().Be((4, 5));
    }

    [Fact]
    public void MoveUp_of_the_first_steps_of_a_block_leaves_it()
    {
        MacroEditor editor = EditorAt(Sample(), 2);
        editor.ExtendTo(3);

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Press(Keys.F), Wait(2), Repeat(2), Wait(3), Wait(4)));
        Range(editor).Should().Be((1, 2));
    }

    [Fact]
    public void MoveDown_moves_the_range_into_the_block_below_as_its_first_steps()
    {
        StepList steps = StepList.Of(Wait(1), Wait(2), Repeat(2, Wait(3)));
        MacroEditor editor = EditorAt(steps, 0);
        editor.ExtendTo(1);

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Repeat(2, Wait(1), Wait(2), Wait(3))));
        Range(editor).Should().Be((1, 2));
    }

    [Fact]
    public void MoveDown_of_the_last_steps_of_a_block_leaves_it()
    {
        MacroEditor editor = EditorAt(Sample(), 2);
        editor.ExtendTo(3);

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2), Press(Keys.F), Wait(2), Wait(3), Wait(4)));
        Range(editor).Should().Be((3, 4));
    }

    [Fact]
    public void MoveDown_of_a_range_ending_at_the_bottom_is_refused()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.MoveDown().Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Add_goes_after_the_whole_range()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ExtendTo(1);

        editor.Add(Wait(9));

        editor.Steps[2].Should().Be(Wait(9));
        Range(editor).Should().Be((5, 5));
    }

    [Fact]
    public void Replace_with_several_steps_selected_is_refused()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.Replace(Wait(9)).Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Wrap_puts_the_range_in_a_new_block_and_selects_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.ExtendTo(6);

        editor.Wrap(RepeatTwice).Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Repeat(2, Wait(3), Wait(4))));
        Range(editor).Should().Be((5, 8));
        editor.Selected.Should().Be(5);
    }

    [Fact]
    public void Wrap_is_one_undo_entry()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ExtendTo(6);
        editor.Wrap(RepeatTwice);

        editor.Undo().Should().BeTrue();

        editor.Steps.Should().Equal(Sample());
        Range(editor).Should().Be((0, 6));
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Wrap_of_one_step_inside_a_block()
    {
        MacroEditor editor = EditorAt(Sample(), 2);

        editor.Wrap(steps => new HoldWhileStep(new HeldKeys(KeyChord.Of(Keys.Shift)), steps)).Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Repeat(2, HoldWhile(Keys.Shift, Press(Keys.F)), Wait(2)), Wait(3), Wait(4)));
    }

    [Fact]
    public void Wrap_that_would_nest_too_deep_is_refused()
    {
        MacroStep innermost = Repeat(2, Wait(1));
        for (int i = 0; i < 7; i++)
        {
            innermost = Repeat(2, innermost);
        }

        var editor = new MacroEditor(StepList.Of(innermost));
        editor.Select(7); // the eighth Repeat, at path length 8

        editor.Wrap(RepeatTwice).Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Wrap_with_nothing_selected_is_refused()
    {
        new MacroEditor(StepList.Empty).Wrap(RepeatTwice).Should().BeFalse();
    }

    [Fact]
    public void Unwrap_puts_a_blocks_steps_in_its_place_and_selects_them()
    {
        MacroEditor editor = EditorAt(Sample(), 1);

        editor.CanUnwrap.Should().BeTrue();
        editor.Unwrap().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Press(Keys.F), Wait(2), Wait(3), Wait(4)));
        Range(editor).Should().Be((1, 2));
    }

    [Fact]
    public void Unwrap_from_the_block_end_row()
    {
        MacroEditor editor = EditorAt(Sample(), 4);

        editor.Unwrap().Should().BeTrue();

        editor.Steps.Should().HaveCount(5);
    }

    [Fact]
    public void Unwrap_of_an_empty_block_removes_it()
    {
        MacroEditor editor = EditorAt(StepList.Of(Wait(1), Repeat(2), Wait(2)), 1);

        editor.Unwrap().Should().BeTrue();

        editor.Steps.Should().Equal(StepList.Of(Wait(1), Wait(2)));
        Range(editor).Should().Be((1, 1));
    }

    [Fact]
    public void Unwrap_undoes_in_one_step()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.Unwrap();

        editor.Undo();

        editor.Steps.Should().Equal(Sample());
        Range(editor).Should().Be((1, 4));
    }

    [Fact]
    public void Unwrap_of_an_action_or_of_several_steps_is_refused()
    {
        MacroEditor action = EditorAt(Sample(), 0);
        action.CanUnwrap.Should().BeFalse();
        action.Unwrap().Should().BeFalse();

        MacroEditor several = EditorAt(Sample(), 1);
        several.ExtendTo(5);
        several.CanUnwrap.Should().BeFalse();
        several.Unwrap().Should().BeFalse();
    }

    [Fact]
    public void ClearSelection_selects_nothing_and_is_not_an_edit()
    {
        MacroEditor editor = EditorAt(Sample(), 1);

        editor.ClearSelection();

        editor.Selected.Should().Be(-1);
        Range(editor).Should().Be((-1, -1));
        editor.SelectedCount.Should().Be(0);
        editor.IsSeveral.Should().BeFalse();
        editor.CanUndo.Should().BeFalse();
        editor.Steps.Should().Equal(Sample());
    }

    [Fact]
    public void Commands_on_steps_do_nothing_without_a_selection()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.ClearSelection();

        editor.Delete().Should().BeFalse();
        editor.Duplicate().Should().BeFalse();
        editor.MoveUp().Should().BeFalse();
        editor.MoveDown().Should().BeFalse();
        editor.MoveTo(0).Should().BeFalse();
        editor.Extend(1).Should().BeFalse();
        editor.SetFolded(true).Should().BeFalse();
        editor.Wrap(RepeatTwice).Should().BeFalse();
        editor.Unwrap().Should().BeFalse();
        editor.Replace(Wait(9)).Should().BeFalse();

        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Add_without_a_selection_goes_to_the_end()
    {
        MacroEditor editor = EditorAt(Sample(), 2);
        editor.ClearSelection();

        editor.Add(Wait(5)).Should().BeTrue();

        editor.Steps.Should().Equal([.. Sample(), Wait(5)]);
        editor.Selected.Should().Be(7, "the new step is selected");
    }

    [Fact]
    public void A_recording_without_a_selection_goes_to_the_end()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ClearSelection();

        editor.AddRange([Wait(5), Press(Keys.A)]).Should().BeTrue();

        editor.Steps.Should().Equal([.. Sample(), Wait(5), Press(Keys.A)]);
        Range(editor).Should().Be((7, 8));
    }

    [Fact]
    public void Undoing_an_add_made_without_a_selection_selects_nothing_again()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ClearSelection();
        editor.Add(Wait(5));

        editor.Undo().Should().BeTrue();

        editor.Selected.Should().Be(-1);
        editor.Steps.Should().Equal(Sample());
    }

    [Fact]
    public void Rows_are_built_once_per_change()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        IReadOnlyList<StepRow> rows = editor.Rows;

        editor.Select(2);
        editor.ClearSelection();
        editor.Rows.Should().BeSameAs(rows, "selecting changes no row");

        editor.Add(Wait(5));
        editor.Rows.Should().NotBeSameAs(rows);
        editor.Rows.Should().BeSameAs(editor.Rows);
    }

    [Fact]
    public void ReleaseRows_keeps_the_selection_and_the_folds()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);
        IReadOnlyList<StepRow> rows = editor.Rows;

        editor.ReleaseRows();

        editor.Selected.Should().Be(1);
        editor.Rows.Should().NotBeSameAs(rows, "they were let go");
        editor.Rows.Should().Equal(rows);
        editor.Rows[1].IsFolded.Should().BeTrue();
    }
}
