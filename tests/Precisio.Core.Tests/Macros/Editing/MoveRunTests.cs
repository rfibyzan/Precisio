using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>Cursor moves in a row, as a recording makes them, shown as one row ("Gerak kursor ×N").</summary>
public class MoveRunTests
{
    // Rows when the run is folded: 0 Wait(1) / 1 the run of steps 1-5 / 2 Click
    private static StepList Recorded() => StepList.Of(
        Wait(1), Move(At(1, 1)), Wait(2), Move(At(2, 2)), Wait(3), Move(At(3, 3)), Click(MouseButton.Left, 1, At(3, 3)));

    [Fact]
    public void Moves_with_waits_between_them_fold_into_one_row()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(Recorded());

        rows.Should().HaveCount(3);
        rows[1].Path.Should().Be(Path(1));
        rows[1].Number.Should().Be(2);
        rows[1].IsFolded.Should().BeTrue();
        rows[1].Run.Should().Be(new MoveRun(Length: 5, Moves: 3, DurationUs: Us(5)));
        rows[2].Number.Should().Be(7);
    }

    [Fact]
    public void Waits_at_either_end_stay_outside_the_run()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(StepList.Of(Wait(1), Move(At(1, 1)), Move(At(2, 2)), Wait(2)));

        rows.Select(r => r.Step).Should().Equal(Wait(1), Move(At(1, 1)), Wait(2));
        rows[1].Run!.Length.Should().Be(2);
    }

    [Fact]
    public void A_single_move_is_its_own_row()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(StepList.Of(Move(At(1, 1)), Wait(1), Click(MouseButton.Left, 1, null), Move(At(2, 2))));

        rows.Should().HaveCount(4);
        rows.Should().OnlyContain(r => r.Run == null);
    }

    [Fact]
    public void Runs_fold_inside_blocks_too()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(StepList.Of(Repeat(2, Move(At(1, 1)), Move(At(2, 2)))));

        rows.Should().HaveCount(3);
        rows[1].Run.Should().NotBeNull();
        rows[1].Depth.Should().Be(1);
    }

    [Fact]
    public void An_open_run_shows_every_step_and_marks_its_first_row()
    {
        IReadOnlyList<StepRow> rows = StepRows.Build(Recorded(), isRunOpen: _ => true);

        rows.Should().HaveCount(7);
        rows[1].Run.Should().NotBeNull();
        rows[1].IsFolded.Should().BeFalse();
        rows.Skip(2).Should().OnlyContain(r => r.Run == null);
    }

    [Fact]
    public void RunAt_finds_the_run_from_any_step_in_it()
    {
        StepList steps = Recorded();

        StepRows.RunAt(steps, 3).Should().Be((1, 5));
        StepRows.RunAt(steps, 0).Should().BeNull();
        StepRows.RunAt(steps, 6).Should().BeNull();
    }

    [Fact]
    public void Selecting_the_run_row_selects_all_its_steps()
    {
        var editor = new MacroEditor(Recorded());

        editor.Select(1);

        editor.SelectedCount.Should().Be(5);
        editor.Selected.Should().Be(1);
        editor.SelectionStart.Should().Be(1);
        editor.SelectionEnd.Should().Be(1);
    }

    [Fact]
    public void Deleting_the_run_row_removes_the_whole_run_and_undo_folds_it_again()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);

        editor.Delete();
        editor.Steps.Should().Equal(Wait(1), Click(MouseButton.Left, 1, At(3, 3)));

        editor.Undo();
        editor.Steps.Should().Equal(Recorded());
        editor.Rows.Should().HaveCount(3);
        editor.SelectedCount.Should().Be(5);
    }

    [Fact]
    public void Unfolding_the_run_shows_its_steps_and_keeps_them_selected()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);

        editor.SetFolded(false).Should().BeTrue();

        editor.Rows.Should().HaveCount(7);
        editor.SelectionStart.Should().Be(1);
        editor.SelectionEnd.Should().Be(5);
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Folding_from_a_step_in_an_open_run_folds_it_and_selects_its_row()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);
        editor.SetFolded(false);
        editor.Select(3);

        editor.SetFolded(true).Should().BeTrue();

        editor.Rows.Should().HaveCount(3);
        editor.Selected.Should().Be(1);
        editor.SelectedCount.Should().Be(5);
    }

    [Fact]
    public void Folding_a_step_outside_any_run_or_block_does_nothing()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(0);

        editor.SetFolded(true).Should().BeFalse();
    }

    [Fact]
    public void Shift_down_into_a_folded_run_takes_the_whole_run()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(0);

        editor.Extend(1).Should().BeTrue();

        editor.SelectedCount.Should().Be(6);
        editor.SelectionEnd.Should().Be(1);
        editor.Rows.Should().HaveCount(3);
    }

    [Fact]
    public void Shift_up_from_the_run_row_adds_the_step_before()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);

        editor.Extend(-1).Should().BeTrue();

        editor.SelectedCount.Should().Be(6);
        editor.Selected.Should().Be(0);
        editor.SelectionEnd.Should().Be(1);
    }

    [Fact]
    public void Shift_down_from_the_run_row_adds_the_step_after()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);

        editor.Extend(1).Should().BeTrue();

        editor.SelectedCount.Should().Be(6);
        editor.Selected.Should().Be(2);
    }

    [Fact]
    public void Shift_click_on_the_run_row_takes_the_whole_run()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(2);

        editor.ExtendTo(1);

        editor.SelectedCount.Should().Be(6);
        editor.SelectionStart.Should().Be(1);
        editor.Rows.Should().HaveCount(3);
    }

    [Fact]
    public void A_selection_that_ends_inside_a_folded_run_opens_it()
    {
        // The new move joins the run before it, but only the new move is selected.
        var editor = new MacroEditor(StepList.Of(Move(At(1, 1)), Move(At(2, 2)), Click(MouseButton.Left, 1, null)));
        editor.Select(0);

        editor.AddRange([Move(At(3, 3))]);

        editor.Rows.Should().HaveCount(4);
        editor.Selected.Should().Be(2);
        editor.SelectedCount.Should().Be(1);
    }

    [Fact]
    public void Dragging_the_run_row_moves_the_whole_run()
    {
        var editor = new MacroEditor(Recorded());
        editor.Select(1);

        editor.MoveTo(0).Should().BeTrue();

        editor.Steps.Should().Equal(
            Move(At(1, 1)), Wait(2), Move(At(2, 2)), Wait(3), Move(At(3, 3)), Wait(1), Click(MouseButton.Left, 1, At(3, 3)));
    }

    [Fact]
    public void A_selected_run_row_counts_as_one_row_not_several()
    {
        var editor = new MacroEditor(Recorded());

        editor.Select(1);
        editor.IsSeveral.Should().BeFalse();

        editor.Extend(1);
        editor.IsSeveral.Should().BeTrue();
    }

    [Fact]
    public void RowOf_finds_the_folded_run_that_hides_a_step()
    {
        var editor = new MacroEditor(StepList.Of(Repeat(2, Wait(1), Move(At(1, 1)), Move(At(2, 2)))));

        editor.RowOf(Path(0, 2)).Should().Be(2);
        editor.RowOf(Path(0, 0)).Should().Be(1);
        editor.RowOf(Path(0)).Should().Be(0);
    }
}