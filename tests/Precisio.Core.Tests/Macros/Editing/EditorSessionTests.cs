using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

/// <summary>One macro open in the editor: how its edits reach the document, and what stays when the editor closes.</summary>
public class EditorSessionTests
{
    private const string FilePath = @"C:\m\isi-formulir.precisio";

    private static EditorSession Open(params MacroStep[] steps) => new(MacroDocument.Opened(FilePath, Macro(steps)));

    private static void AddStep(EditorSession session, MacroStep step)
    {
        session.Editor.Add(step);
        session.Apply();
    }

    private static void Undo(EditorSession session)
    {
        session.Editor.Undo();
        session.Apply();
    }

    [Fact]
    public void A_new_session_selects_nothing()
    {
        EditorSession session = Open(Wait(1), Wait(2));

        session.Editor.Steps.Should().Equal(Wait(1), Wait(2));
        session.Editor.Selected.Should().Be(-1);
        session.Document.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void Apply_marks_the_document_changed()
    {
        EditorSession session = Open(Wait(1));

        AddStep(session, Wait(2));

        session.Document.Macro.Steps.Should().Equal(Wait(1), Wait(2));
        session.Document.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void Undoing_everything_makes_the_document_clean_again()
    {
        EditorSession session = Open(Wait(1));
        AddStep(session, Wait(2));

        Undo(session);

        session.Document.Macro.Steps.Should().Equal(Wait(1));
        session.Document.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void Undoing_everything_keeps_an_unsaved_recording_unsaved()
    {
        MacroDocument document = MacroDocument.New();
        document.Change(Macro(Press(Keys.F)));
        var session = new EditorSession(document);
        AddStep(session, Wait(2));

        Undo(session);

        document.Macro.Steps.Should().Equal(Press(Keys.F));
        document.IsDirty.Should().BeTrue("the recording itself was never saved");
    }

    [Fact]
    public void Undoing_past_a_save_marks_the_document_changed()
    {
        EditorSession session = Open(Wait(1));
        AddStep(session, Wait(2));
        session.Document.SavedAs(FilePath);
        session.Saved();

        Undo(session);

        session.Document.Macro.Steps.Should().Equal(Wait(1));
        session.Document.IsDirty.Should().BeTrue("the file holds the step that was undone");
    }

    [Fact]
    public void Redoing_back_to_the_saved_steps_makes_it_clean()
    {
        EditorSession session = Open(Wait(1));
        AddStep(session, Wait(2));
        session.Document.SavedAs(FilePath);
        session.Saved();
        Undo(session);

        session.Editor.Redo();
        session.Apply();

        session.Document.Macro.Steps.Should().Equal(Wait(1), Wait(2));
        session.Document.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void Leave_keeps_history_selection_and_folds()
    {
        EditorSession session = Open(Wait(1), Repeat(2, Wait(2)), Wait(3));
        AddStep(session, Wait(4));
        session.Editor.Select(1);
        session.Editor.SetFolded(true);
        IReadOnlyList<StepRow> rows = session.Editor.Rows;

        session.Leave();

        session.Editor.Rows.Should().NotBeSameAs(rows, "a long recording's rows are let go while the editor is closed");
        session.Editor.Rows.Should().Equal(rows);
        session.Editor.Selected.Should().Be(1);
        session.Editor.CanUndo.Should().BeTrue();
        session.Document.IsDirty.Should().BeTrue();
    }
}
