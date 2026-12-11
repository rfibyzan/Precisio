using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>Folding blocks: a view of the list only, never a change to the macro.</summary>
public class MacroEditorFoldTests
{
    // Rows: 0 Wait(1) / 1 Repeat / 2 Press F / 3 Wait(2) / 4 end of Repeat / 5 Wait(3)
    private static StepList Sample() => StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3));

    private static MacroEditor EditorAt(StepList steps, int row)
    {
        var editor = new MacroEditor(steps);
        editor.Select(row);
        return editor;
    }

    private static string[] Shown(MacroEditor editor) =>
        [.. editor.Rows.Select(r => r.Path + (r.IsBlockEnd ? " end" : "") + (r.IsFolded ? " folded" : ""))];

    [Fact]
    public void Fold_hides_a_blocks_steps_and_its_end_row()
    {
        MacroEditor editor = EditorAt(Sample(), 1);

        editor.SetFolded(true).Should().BeTrue();

        Shown(editor).Should().Equal("0", "1 folded", "2");
        editor.Selected.Should().Be(1);
        editor.Rows.Select(r => r.Number).Should().Equal([1, 2, 5], "numbers still count the hidden steps");
    }

    [Fact]
    public void Folding_changes_neither_the_macro_nor_the_history()
    {
        MacroEditor editor = EditorAt(Sample(), 1);

        editor.SetFolded(true);

        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Unfold_shows_the_steps_again()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);

        editor.SetFolded(false).Should().BeTrue();

        editor.Rows.Should().HaveCount(6);
        editor.Rows[1].IsFolded.Should().BeFalse();
    }

    [Fact]
    public void Folding_from_the_block_end_row_selects_the_header()
    {
        MacroEditor editor = EditorAt(Sample(), 4);

        editor.SetFolded(true).Should().BeTrue();

        editor.Selected.Should().Be(1);
    }

    [Fact]
    public void Fold_of_an_action_or_to_the_state_it_has_is_refused()
    {
        EditorAt(Sample(), 0).SetFolded(true).Should().BeFalse();
        EditorAt(Sample(), 1).SetFolded(false).Should().BeFalse();
    }

    [Fact]
    public void A_folded_block_stays_folded_through_edits_around_it()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);

        editor.Select(2);
        editor.Add(Wait(9));
        editor.Select(0);
        editor.Delete();

        Shown(editor).Should().Equal("0 folded", "1", "2");
    }

    [Fact]
    public void A_folded_block_stays_folded_when_moved()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);

        editor.MoveUp().Should().BeTrue();

        Shown(editor).Should().Equal("0 folded", "1", "2");
        editor.Selected.Should().Be(0);
    }

    [Fact]
    public void A_folded_block_stays_folded_when_its_settings_change()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);

        editor.Replace(Repeat(7, Press(Keys.F), Wait(2))).Should().BeTrue();

        Shown(editor).Should().Equal("0", "1 folded", "2");
    }

    [Fact]
    public void A_selection_ending_with_a_folded_block_ends_at_its_header()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);
        editor.Select(0);

        editor.ExtendTo(1);

        (editor.SelectionStart, editor.SelectionEnd).Should().Be((0, 1));
    }

    [Fact]
    public void Wrapping_a_folded_block_keeps_it_folded_inside_the_new_block()
    {
        MacroEditor editor = EditorAt(Sample(), 1);
        editor.SetFolded(true);

        editor.Wrap(steps => new RepeatStep(3, steps));

        Shown(editor).Should().Equal("0", "1", "1.0 folded", "1 end", "2");
    }

    [Fact]
    public void Undo_that_selects_a_hidden_step_unfolds_its_block()
    {
        MacroEditor editor = EditorAt(Sample(), 2);
        editor.MoveUp(); // Press F leaves the block: Wait(1), Press F, Repeat(Wait(2)), Wait(3)
        editor.Select(2);
        editor.SetFolded(true);

        editor.Undo().Should().BeTrue();

        editor.Selected.Should().BeGreaterThanOrEqualTo(0);
        editor.Rows[editor.Selected].Path.ToString().Should().Be("1.0");
    }
}
