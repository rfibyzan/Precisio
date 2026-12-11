using Precisio.Core.Hotkeys;
using Precisio.Core.Macros;
using Windows.Win32.Foundation;

namespace Precisio.App.Editor;

/// <summary>What the editor needs from the main window, whose Macro tab owns the document.</summary>
internal interface IEditorHost
{
    MacroDocument Document { get; }

    /// <summary>Precisio's hotkeys as set now, for the button hints and the key list.</summary>
    HotkeyBindings Hotkeys { get; }

    /// <summary>Saves like the Macro tab's Simpan, with dialogs owned by <paramref name="owner"/>.</summary>
    /// <returns><c>false</c> if the user cancelled or the save failed.</returns>
    bool Save(HWND owner);

    /// <summary>The document's macro or dirty flag changed: refresh the Macro tab.</summary>
    void DocumentChanged();

    /// <summary>Runs a dialog or menu; counts as modal for the F6/F9 guard.</summary>
    T Modal<T>(Func<T> show);

    void EditorClosed();

    /// <summary>Starts the macro as the Macro tab's Putar does, with its speed and repeat, or stops it.</summary>
    void TogglePlay();

    /// <summary>Whether the macro is playing.</summary>
    bool IsPlaying { get; }

    /// <summary>
    /// Starts recording, to come back through <see cref="EditorWindow.InsertRecording"/> after the selection, or
    /// stops it. Pressed with the editor's own button.
    /// </summary>
    void ToggleRecord();

    bool IsRecording { get; }

    /// <summary>
    /// The step playing in the document's macro; <c>null</c> when idle, or when the macro changed since it started,
    /// so the path would point at the wrong step.
    /// </summary>
    PlaybackPosition? PlaybackPosition { get; }
}
