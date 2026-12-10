using Precisio.Core.Macros;
using Windows.Win32.Foundation;

namespace Precisio.App.Editor;

/// <summary>What the editor needs from the main window, whose Macro tab owns the document.</summary>
internal interface IEditorHost
{
    MacroDocument Document { get; }

    /// <summary>Saves like the Macro tab's Simpan, with dialogs owned by <paramref name="owner"/>.</summary>
    /// <returns><c>false</c> if the user cancelled or the save failed.</returns>
    bool Save(HWND owner);

    /// <summary>The document's macro or dirty flag changed: refresh the Macro tab.</summary>
    void DocumentChanged();

    /// <summary>Runs a dialog or menu; counts as modal for the F6/F9 guard.</summary>
    T Modal<T>(Func<T> show);

    void EditorClosed();
}
