using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>Inserting a recording after the selection (Rekam di sini).</summary>
public class MacroEditorAddRangeTests
{
    private static readonly MacroStep[] Recorded = [Move(At(1, 1)), Wait(5), Down(Keys.A)];

    [Fact]
    public void Steps_go_after_the_selected_step_and_are_selected()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1), Wait(2)));
        editor.Select(0);

        editor.AddRange(Recorded).Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Move(At(1, 1)), Wait(5), Down(Keys.A), Wait(2));
        editor.SelectionStart.Should().Be(1);
        editor.SelectionEnd.Should().Be(3);
        editor.SelectedCount.Should().Be(3);
    }

    [Fact]
    public void Steps_go_after_a_run_of_selected_steps()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1), Wait(2), Wait(3)));
        editor.Select(0);
        editor.ExtendTo(1);

        editor.AddRange(Recorded);

        editor.Steps.Should().Equal(Wait(1), Wait(2), Move(At(1, 1)), Wait(5), Down(Keys.A), Wait(3));
    }

    [Fact]
    public void Steps_go_first_in_a_selected_block()
    {
        var editor = new MacroEditor(StepList.Of(Repeat(2, Wait(1))));
        editor.Select(0);

        editor.AddRange(Recorded);

        editor.Steps.Should().Equal(Repeat(2, Move(At(1, 1)), Wait(5), Down(Keys.A), Wait(1)));
        editor.SelectionStart.Should().Be(1);
        editor.SelectionEnd.Should().Be(3);
    }

    [Fact]
    public void An_empty_macro_takes_the_steps()
    {
        var editor = new MacroEditor(StepList.Empty);

        editor.AddRange(Recorded);

        editor.Steps.Should().Equal(Recorded);
        editor.SelectedCount.Should().Be(3);
    }

    [Fact]
    public void One_undo_takes_the_whole_recording_out()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1), Wait(2)));
        editor.Select(1);
        editor.AddRange(Recorded);

        editor.Undo().Should().BeTrue();

        editor.Steps.Should().Equal(Wait(1), Wait(2));
        editor.Selected.Should().Be(1);
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Nothing_to_add_changes_nothing()
    {
        var editor = new MacroEditor(StepList.Of(Wait(1)));

        editor.AddRange([]).Should().BeFalse();

        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void A_full_recording_goes_in_and_out_at_once()
    {
        // One copy of the list per edit: a step-by-step insert of this many would take minutes.
        MacroStep[] recording = Enumerable.Range(0, Precisio.Core.Recording.MacroRecorder.MaxSteps)
            .Select(i => (MacroStep)Move(At(i, 0))).ToArray();
        var editor = new MacroEditor(StepList.Of(Wait(1)));

        editor.AddRange(recording);
        editor.Delete();
        editor.Undo();

        editor.Steps.Count.Should().Be(recording.Length + 1);
        editor.SelectedCount.Should().Be(recording.Length);
    }
}