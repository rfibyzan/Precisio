namespace Precisio.Core.Recording;

/// <summary>What <see cref="MacroRecorder.Finish"/> leaves out at the end: the presses that stopped the recording.</summary>
public enum RecordingCut
{
    /// <summary>Keep everything: stopped by a hotkey, which never reaches the recording, or by the recording filling up.</summary>
    None,

    /// <summary>
    /// Stopped with Precisio's own button: leave out the press on it, the last left click, Space or Enter, and
    /// everything after.
    /// </summary>
    LastPress,

    /// <summary>
    /// Stopped from a context menu (the tray icon's): leave out the press that opened it, the last right click or
    /// Menu key, and everything after, the click on the item too. With no such press, as <see cref="LastPress"/>.
    /// </summary>
    MenuOpen,
}