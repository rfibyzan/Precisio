using Precisio.Core.Input;

namespace Precisio.Core.Macros.Editing;

public enum EditorCommand
{
    AddStep,
    Delete,
    Duplicate,
    MoveUp,
    MoveDown,
    Undo,
    Redo,
    Save,
}

/// <summary>Which modifier keys are down with a key press.</summary>
public readonly record struct ShortcutModifiers(bool Ctrl, bool Shift, bool Alt);

/// <summary>The editor's keyboard shortcuts, from the spec's "Pintasan editor".</summary>
public static class EditorShortcuts
{
    private static readonly ShortcutModifiers None = new(false, false, false);
    private static readonly ShortcutModifiers Ctrl = new(true, false, false);
    private static readonly ShortcutModifiers Alt = new(false, false, true);

    /// <returns>The command, or <c>null</c> if the key with exactly these modifiers is not a shortcut.</returns>
    public static EditorCommand? Find(Key key, ShortcutModifiers modifiers) => (key.VirtualKey, modifiers) switch
    {
        (0x2D, var m) when m == None => EditorCommand.AddStep, // Insert
        (0x2E, var m) when m == None => EditorCommand.Delete,
        (0x44, var m) when m == Ctrl => EditorCommand.Duplicate, // D
        (0x26, var m) when m == Alt => EditorCommand.MoveUp,
        (0x28, var m) when m == Alt => EditorCommand.MoveDown,
        (0x5A, var m) when m == Ctrl => EditorCommand.Undo, // Z
        (0x59, var m) when m == Ctrl => EditorCommand.Redo, // Y
        (0x53, var m) when m == Ctrl => EditorCommand.Save, // S
        _ => null,
    };
}
