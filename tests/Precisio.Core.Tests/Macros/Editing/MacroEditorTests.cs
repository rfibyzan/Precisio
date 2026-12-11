using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

public class MacroEditorTests
{
    // Rows: 0 Wait(1) / 1 Repeat / 2 Press F / 3 Wait(2) / 4 end of Repeat / 5 Wait(3)
    private static StepList Sample() => StepList.Of(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(3));

    private static MacroEditor EditorAt(StepList steps, string path, bool end = false)
    {
        var editor = new MacroEditor(steps);
        editor.Select(Row(editor, path, end));
        return editor;
    }

    private static int Row(MacroEditor editor, string path, bool end = false) =>
        editor.Rows.ToList().FindIndex(r => r.Path.ToString() == path && r.IsBlockEnd == end);

    private static (string Path, bool End) Selection(MacroEditor editor) =>
        editor.Selected < 0 ? ("none", false) : (editor.Rows[editor.Selected].Path.ToString(), editor.Rows[editor.Selected].IsBlockEnd);

    /// <summary>Eight Repeat blocks, each holding the next; the innermost is at path 0.0.0.0.0.0.0.0 (length 8).</summary>
    private static StepList EightDeep()
    {
        MacroStep step = Repeat(2);
        for (int i = 0; i < 7; i++)
        {
            step = Repeat(2, step);
        }

        return StepList.Of(step);
    }

    [Fact]
    public void New_editor_selects_the_first_row()
    {
        var editor = new MacroEditor(Sample());

        editor.Selected.Should().Be(0);
        editor.Steps.Should().Equal(Sample());
        editor.Rows.Should().HaveCount(6);
        editor.CanUndo.Should().BeFalse();
        editor.CanRedo.Should().BeFalse();
    }

    [Fact]
    public void New_editor_on_empty_macro_selects_nothing()
    {
        new MacroEditor(StepList.Empty).Selected.Should().Be(-1);
    }

    [Fact]
    public void Select_outside_the_rows_throws()
    {
        var editor = new MacroEditor(Sample());

        FluentActions.Invoking(() => editor.Select(6)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => editor.Select(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Add_with_nothing_selected_appends_at_top_level()
    {
        var editor = new MacroEditor(StepList.Empty);

        editor.Add(Wait(5)).Should().BeTrue();
        editor.Add(Wait(6)).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(5), Wait(6));
        Selection(editor).Should().Be(("1", false));
    }

    [Fact]
    public void Add_goes_after_the_selected_action_at_its_level()
    {
        MacroEditor editor = EditorAt(Sample(), "1.0");

        editor.Add(Wait(5)).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(5), Wait(2)), Wait(3));
        Selection(editor).Should().Be(("1.1", false));
    }

    [Fact]
    public void Add_on_a_block_header_becomes_its_first_step()
    {
        MacroEditor editor = EditorAt(Sample(), "1");

        editor.Add(Wait(5));

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Wait(5), Press(Keys.F), Wait(2)), Wait(3));
        Selection(editor).Should().Be(("1.0", false));
    }

    [Fact]
    public void Add_on_a_block_end_goes_after_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), "1", end: true);

        editor.Add(Wait(5));

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Wait(5), Wait(3));
        Selection(editor).Should().Be(("2", false));
    }

    [Fact]
    public void Add_of_a_block_too_deep_is_refused()
    {
        MacroEditor editor = EditorAt(EightDeep(), "0.0.0.0.0.0.0.0");

        editor.Add(Repeat(2)).Should().BeFalse();
        editor.Steps.Should().Equal(EightDeep());
        editor.CanUndo.Should().BeFalse();

        editor.Add(Wait(1)).Should().BeTrue();
        StepTree.Get(editor.Steps, Path(0, 0, 0, 0, 0, 0, 0, 0, 0)).Should().Be(Wait(1));
    }

    [Fact]
    public void Delete_of_a_block_removes_its_steps()
    {
        MacroEditor editor = EditorAt(Sample(), "1");

        editor.Delete().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Wait(3));
    }

    [Fact]
    public void Delete_on_a_block_end_deletes_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), "1", end: true);

        editor.Delete().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Wait(3));
    }

    [Theory]
    [InlineData("0", "0")]       // the next sibling takes its place
    [InlineData("2", "1")]       // last at its level: the previous sibling's header
    [InlineData("1.1", "1.0")]   // last in a block: the previous sibling
    public void Delete_selects_what_takes_its_place(string deleted, string selected)
    {
        MacroEditor editor = EditorAt(Sample(), deleted);

        editor.Delete();

        Selection(editor).Should().Be((selected, false));
    }

    [Fact]
    public void Delete_of_an_only_child_selects_the_parent_block()
    {
        MacroEditor editor = EditorAt(StepList.Of(Wait(1), Repeat(2, Wait(2))), "1.0");

        editor.Delete();

        Selection(editor).Should().Be(("1", false));
    }

    [Fact]
    public void Delete_of_the_last_step_selects_nothing()
    {
        MacroEditor editor = EditorAt(StepList.Of(Wait(1)), "0");

        editor.Delete().Should().BeTrue();

        editor.Steps.Should().BeEmpty();
        editor.Selected.Should().Be(-1);
        editor.Delete().Should().BeFalse();
    }

    [Fact]
    public void Duplicate_inserts_a_copy_after_and_selects_it()
    {
        MacroEditor editor = EditorAt(Sample(), "1.0");

        editor.Duplicate().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Press(Keys.F), Wait(2)), Wait(3));
        Selection(editor).Should().Be(("1.1", false));
    }

    [Fact]
    public void Duplicate_on_a_block_end_copies_the_block()
    {
        MacroEditor editor = EditorAt(Sample(), "1", end: true);

        editor.Duplicate().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(2)), Repeat(2, Press(Keys.F), Wait(2)), Wait(3));
        Selection(editor).Should().Be(("2", true));
    }

    [Fact]
    public void Duplicate_works_at_the_deepest_level()
    {
        // The copy sits at the same depth as the original, so it always fits.
        MacroEditor editor = EditorAt(EightDeep(), "0.0.0.0.0.0.0.0");

        editor.Duplicate().Should().BeTrue();
    }

    [Fact]
    public void MoveUp_swaps_with_the_previous_action()
    {
        MacroEditor editor = EditorAt(Sample(), "1.1");

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Wait(2), Press(Keys.F)), Wait(3));
        Selection(editor).Should().Be(("1.0", false));
    }

    [Fact]
    public void MoveUp_enters_the_previous_block_as_its_last_step()
    {
        MacroEditor editor = EditorAt(Sample(), "2");

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F), Wait(2), Wait(3)));
        Selection(editor).Should().Be(("1.2", false));
    }

    [Fact]
    public void MoveUp_from_a_first_step_leaves_the_block_before_it()
    {
        MacroEditor editor = EditorAt(Sample(), "1.0");

        editor.MoveUp().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Press(Keys.F), Repeat(2, Wait(2)), Wait(3));
        Selection(editor).Should().Be(("1", false));
    }

    [Fact]
    public void MoveUp_at_the_very_top_is_refused()
    {
        MacroEditor editor = EditorAt(Sample(), "0");

        editor.MoveUp().Should().BeFalse();
        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void MoveDown_swaps_with_the_next_action()
    {
        MacroEditor editor = EditorAt(Sample(), "1.0");

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Wait(2), Press(Keys.F)), Wait(3));
        Selection(editor).Should().Be(("1.1", false));
    }

    [Fact]
    public void MoveDown_enters_the_next_block_as_its_first_step()
    {
        MacroEditor editor = EditorAt(Sample(), "0");

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(Repeat(2, Wait(1), Press(Keys.F), Wait(2)), Wait(3));
        Selection(editor).Should().Be(("0.0", false));
    }

    [Fact]
    public void MoveDown_from_a_last_step_leaves_the_block_after_it()
    {
        MacroEditor editor = EditorAt(Sample(), "1.1");

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Repeat(2, Press(Keys.F)), Wait(2), Wait(3));
        Selection(editor).Should().Be(("2", false));
    }

    [Fact]
    public void MoveDown_at_the_very_bottom_is_refused()
    {
        MacroEditor editor = EditorAt(Sample(), "2");

        editor.MoveDown().Should().BeFalse();
        editor.Steps.Should().Equal(Sample());
    }

    [Fact]
    public void Move_into_a_block_too_deep_is_refused()
    {
        // Six nested blocks; the innermost (path length 6) holds an empty block P and a block B of height 2, both at
        // path length 7. B fits there (its inner block is at 8), but moving it up into P puts its inner block at 9.
        MacroStep chain = Repeat(2, Repeat(9), Repeat(3, Repeat(4)));
        for (int i = 0; i < 5; i++)
        {
            chain = Repeat(2, chain);
        }

        StepList steps = StepList.Of(chain);
        MacroEditor editor = EditorAt(steps, "0.0.0.0.0.0.1");

        editor.MoveUp().Should().BeFalse();
        editor.Steps.Should().Equal(steps);
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Move_keeps_a_selected_end_row_on_the_moved_blocks_end_row()
    {
        MacroEditor editor = EditorAt(Sample(), "1", end: true);

        editor.MoveDown().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Wait(3), Repeat(2, Press(Keys.F), Wait(2)));
        Selection(editor).Should().Be(("2", true));
    }

    public static TheoryData<string, bool, string> Commands => new()
    {
        { "1.0", false, "add" },
        { "1", false, "delete" },
        { "1", true, "duplicate" },
        { "2", false, "up" },
        { "0", false, "down" },
    };

    private static bool Run(MacroEditor editor, string command) => command switch
    {
        "add" => editor.Add(Wait(9)),
        "delete" => editor.Delete(),
        "duplicate" => editor.Duplicate(),
        "up" => editor.MoveUp(),
        _ => editor.MoveDown(),
    };

    [Theory]
    [MemberData(nameof(Commands))]
    public void Undo_restores_steps_and_selection(string path, bool end, string command)
    {
        MacroEditor editor = EditorAt(Sample(), path, end);
        (string, bool) before = Selection(editor);

        Run(editor, command).Should().BeTrue();
        editor.CanUndo.Should().BeTrue();
        editor.Undo().Should().BeTrue();

        editor.Steps.Should().Equal(Sample());
        Selection(editor).Should().Be(before);
        editor.CanUndo.Should().BeFalse();
        editor.CanRedo.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void Redo_reapplies_with_the_selection_after(string path, bool end, string command)
    {
        MacroEditor editor = EditorAt(Sample(), path, end);
        Run(editor, command);
        StepList after = editor.Steps;
        (string, bool) selectedAfter = Selection(editor);

        editor.Undo();
        editor.Redo().Should().BeTrue();

        editor.Steps.Should().Equal(after);
        Selection(editor).Should().Be(selectedAfter);
        editor.CanRedo.Should().BeFalse();
    }

    [Fact]
    public void A_new_edit_clears_redo()
    {
        var editor = new MacroEditor(Sample());
        editor.Add(Wait(9));
        editor.Undo();

        editor.Add(Wait(8));

        editor.CanRedo.Should().BeFalse();
        editor.Redo().Should().BeFalse();
    }

    [Fact]
    public void Undo_keeps_at_most_UndoLimit_edits()
    {
        var editor = new MacroEditor(StepList.Empty);
        for (int i = 0; i <= MacroEditor.UndoLimit; i++)
        {
            editor.Add(Wait(i));
        }

        int undone = 0;
        while (editor.Undo())
        {
            undone++;
        }

        undone.Should().Be(MacroEditor.UndoLimit);
        editor.Steps.Should().Equal(Wait(0));
    }

    [Fact]
    public void Refused_commands_leave_no_undo_entry()
    {
        MacroEditor editor = EditorAt(Sample(), "0");

        editor.MoveUp().Should().BeFalse();
        new MacroEditor(StepList.Empty).Delete().Should().BeFalse();
        new MacroEditor(StepList.Empty).Duplicate().Should().BeFalse();
        new MacroEditor(StepList.Empty).MoveDown().Should().BeFalse();

        editor.CanUndo.Should().BeFalse();
        editor.Undo().Should().BeFalse();
    }

    [Fact]
    public void Replace_changes_the_selected_step()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1000), Click(MouseButton.Left, 1, null)));

        editor.Replace(Wait(2000)).Should().BeTrue();

        editor.Steps[0].Should().Be(Wait(2000));
        editor.Selected.Should().Be(0);
        editor.CanUndo.Should().BeTrue();
    }

    [Fact]
    public void Replace_is_one_undo_step()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1000), Click(MouseButton.Left, 1, null)));
        editor.Replace(Wait(2000));

        editor.Undo().Should().BeTrue();
        editor.Steps[0].Should().Be(Wait(1000));
        editor.Selected.Should().Be(0);
        editor.CanUndo.Should().BeFalse();

        editor.Redo().Should().BeTrue();
        editor.Steps[0].Should().Be(Wait(2000));
    }

    [Fact]
    public void Replace_with_the_same_step_leaves_no_history()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1000)));

        editor.Replace(Wait(1000)).Should().BeFalse();

        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Replace_of_a_block_header_keeps_its_children()
    {
        var repeat = Repeat(5, Wait(1), Click(MouseButton.Left, 1, null));
        var editor = new MacroEditor(StepList.Of(repeat));

        editor.Replace(new RepeatStep(3, repeat.Steps)).Should().BeTrue();

        ((RepeatStep)editor.Steps[0]).Count.Should().Be(3);
        ((RepeatStep)editor.Steps[0]).Steps.Should().Equal(repeat.Steps);
        editor.Rows.Should().HaveCount(4);
        editor.Undo();
        ((RepeatStep)editor.Steps[0]).Count.Should().Be(5);
    }

    [Fact]
    public void Replace_of_a_block_with_other_children_throws()
    {
        var editor = new MacroEditor(StepList.Of(Repeat(5, Wait(1))));

        editor.Invoking(e => e.Replace(new RepeatStep(5, StepList.Empty))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Replace_of_a_block_with_an_action_throws()
    {
        var editor = new MacroEditor(StepList.Of(Repeat(5, Wait(1))));

        editor.Invoking(e => e.Replace(Wait(1))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Replace_of_an_action_with_a_block_throws()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1)));

        editor.Invoking(e => e.Replace(Repeat(2))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Replace_on_a_block_end_is_refused()
    {
        var editor = EditorAt(Sample(), "1", end: true);

        editor.Replace(Repeat(3, Press(Keys.F), Wait(2))).Should().BeFalse();

        editor.Steps.Should().Equal(Sample());
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Undo_of_a_nested_replace_selects_that_step_again()
    {
        var editor = EditorAt(Sample(), "1.1");
        editor.Replace(Wait(5));
        editor.Select(Row(editor, "2"));

        editor.Undo();

        Selection(editor).Should().Be(("1.1", false));
        ((RepeatStep)editor.Steps[1]).Steps[1].Should().Be(Wait(2));
    }

    [Fact]
    public void Replace_clears_redo()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1)));
        editor.Add(Wait(2));
        editor.Undo();

        editor.Replace(Wait(3));

        editor.CanRedo.Should().BeFalse();
    }

    [Fact]
    public void Replace_with_nothing_selected_is_refused()
    {
        new MacroEditor(StepList.Empty).Replace(Wait(1)).Should().BeFalse();
    }
}
