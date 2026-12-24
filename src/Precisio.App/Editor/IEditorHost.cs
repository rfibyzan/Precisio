using Precisio.Core.Hotkeys;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Windows.Win32.Foundation;

namespace Precisio.App.Editor;

/// <summary>
/// What the editor page needs from the main window, which owns the document, the title bar, and the record and play
/// buttons and status row below the page.
/// </summary>
internal interface IEditorHost
{
    /// <summary>The macro being edited, with its history and selection.</summary>
    EditorSession Session { get; }

    /// <summary>Precisio's hotkeys as set now, for the key list and the help that names them.</summary>
    HotkeyBindings Hotkeys { get; }

    /// <summary>The window that menus and pickers belong to.</summary>
    HWND Window { get; }

    /// <summary>Saves like the Macro tab's Simpan.</summary>
    void Save();

    /// <summary>The document's macro or changed mark is different now: show it in the title bar and status row.</summary>
    void DocumentChanged();

    /// <summary>Runs a dialog or menu; counts as modal for the F6/F9 guard.</summary>
    T Modal<T>(Func<T> show);

    /// <summary><see cref="EditorPage.Error"/> is different now: show it in the status row.</summary>
    void ErrorChanged();

    /// <summary>Goes back to the Macro tab, as ← does.</summary>
    void Back();

    /// <summary>Whether the macro is playing.</summary>
    bool IsPlaying { get; }

    /// <summary>
    /// The step playing in the document's macro; <c>null</c> when idle, or when the macro changed since it started,
    /// so the path would point at the wrong step.
    /// </summary>
    PlaybackPosition? PlaybackPosition { get; }
}
