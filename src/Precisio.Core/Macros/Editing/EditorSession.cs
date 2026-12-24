namespace Precisio.Core.Macros.Editing;

/// <summary>
/// One macro open in the editor: its steps with their history, selection and folds. It outlives the editor page, so
/// going back to the Macro tab and opening the editor again continues where the user was.
/// </summary>
public sealed class EditorSession
{
    /// <summary>The macro when the session began or was last saved, and whether it was already changed then.</summary>
    private Macro _original;
    private bool _originalDirty;

    public EditorSession(MacroDocument document)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        _original = document.Macro;
        _originalDirty = document.IsDirty;
        Editor = new MacroEditor(document.Macro.Steps);
        Editor.ClearSelection();
    }

    public MacroDocument Document { get; }

    public MacroEditor Editor { get; }

    /// <summary>
    /// Hands the editor's steps to the document after an edit. Steps that are back to how they began, through undo or
    /// by hand, put its changed mark back too.
    /// </summary>
    public void Apply()
    {
        var macro = new Macro(Editor.Steps);
        if (macro.Equals(_original))
        {
            Document.Restore(_original, _originalDirty);
        }
        else
        {
            Document.Change(macro);
        }
    }

    /// <summary>The document was saved: undoing past this point is a change again.</summary>
    public void Saved()
    {
        _original = Document.Macro;
        _originalDirty = false;
    }

    /// <summary>The editor closes; everything but the drawn rows stays.</summary>
    public void Leave() => Editor.ReleaseRows();
}
