using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>Dropping the selection on the line above a row (seret).</summary>
public class MacroEditorDragTests
{
    // Rows: 0 Wait(1) / 1 Repeat / 2 Press F / 3 Wait(2) / 4 end of Repeat / 5 Wait(3)
    private static StepList Sample() => StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3));

    private static MacroEditor EditorAt(StepList steps, int row)
    {
        var editor = new MacroEditor(steps);
        editor.Select(row);
        return editor;
    }

    [Fact]
    public void Drop_above_an_earlier_row()
    {
        MacroEditor editor = EditorAt(StepList.Of(Wait(1), Wait(2), Wait(3)), 2);

        editor.MoveTo(0).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(3), Wait(1), Wait(2));
        editor.Selected.Should().Be(0);
    }

    [Fact]
    public void Drop_below_the_last_row()
    {
        MacroEditor editor = EditorAt(StepList.Of(Wait(1), Wait(2), Wait(3)), 0);

        editor.MoveTo(3).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(2), Wait(3), Wait(1));
        editor.Selected.Should().Be(2);
    }

    [Fact]
    public void Drop_above_a_block_end_makes_the_last_step_of_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), 5);

        editor.MoveTo(4).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(2), Wait(3)));
    }

    [Fact]
    public void Drop_above_a_first_step_enters_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), 0);

        editor.MoveTo(2).Should().BeTrue();

        editor.Steps.Should().Equal(Repeat(2, Wait(1), Press(Keys.F), Wait(2)), Wait(3));
        editor.Rows[editor.Selected].Path.ToString().Should().Be("0.0");
    }

    [Fact]
    public void Drop_outside_the_block_takes_the_step_out()
    {
        MacroEditor editor = EditorAt(Sample(), 2);

        editor.MoveTo(5).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Wait(2)), Press(Keys.F), Wait(3));
    }

    [Fact]
    public void Drop_into_a_block_after_the_selection_follows_its_new_place()
    {
        // Rows: 0 Wait(1) / 1 Wait(2) / 2 Repeat / 3 Wait(3) / 4 end of Repeat
        MacroEditor editor = EditorAt(StepList.Of(Wait(1), Wait(2), Repeat(2, Wait(3))), 0);

        editor.MoveTo(4).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(2), Repeat(2, Wait(3), Wait(1)));
    }

    [Fact]
    public void A_range_moves_together()
    {
        MacroEditor editor = EditorAt(Sample(), 0);
        editor.ExtendTo(1);

        editor.MoveTo(6).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(3), Wait(1), Repeat(2, Press(Keys.F), Wait(2)));
        (editor.SelectionStart, editor.SelectionEnd).Should().Be((1, 5));
    }

    [Fact]
    public void Drop_is_one_undo_entry()
    {
        MacroEditor editor = EditorAt(Sample(), 5);
        editor.MoveTo(0);

        editor.Undo().Should().BeTrue();

        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 2)] // a block into its own steps
    [InlineData(1, 4)] // a block above its own end
    [InlineData(1, 1)] // where it already is
    [InlineData(1, 5)] // right below itself
    [InlineData(5, 5)]
    [InlineData(5, 6)]
    public void Drop_into_itself_or_onto_its_own_place_is_refused(int selected, int row)
    {
        MacroEditor editor = EditorAt(Sample(), selected);

        editor.MoveTo(row).Should().BeFalse();

        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Drop_that_nests_too_deep_is_refused()
    {
        MacroStep innermost = Repeat(2);
        for (int i = 0; i < 7; i++)
        {
            innermost = Repeat(2, innermost);
        }

        // Rows 0..7 are the eight headers, 8..15 their ends; row 16 is the Repeat to drop.
        var editor = new MacroEditor(StepList.Of(innermost, Repeat(2)));
        editor.Select(16);

        editor.MoveTo(8).Should().BeFalse();
    }

    [Fact]
    public void Drop_outside_the_rows_throws()
    {
        MacroEditor editor = EditorAt(Sample(), 0);

        FluentActions.Invoking(() => editor.MoveTo(7)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => editor.MoveTo(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
