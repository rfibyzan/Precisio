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
    Wrap,
    Unwrap,

    /// <summary>Back to the Macro tab.</summary>
    Back,
}

/// <summary>Which modifier keys are down with a key press.</summary>
public readonly record struct ShortcutModifiers(bool Ctrl, bool Shift, bool Alt);

/// <summary>What kind of control has the keyboard focus when a key is pressed.</summary>
public enum ShortcutFocus
{
    /// <summary>The step list, a button, or a choice.</summary>
    Other,

    /// <summary>A text field: editing keys belong to the field.</summary>
    TextField,

    /// <summary>The key capture field: every key is captured.</summary>
    KeyCapture,
}

/// <summary>The editor's keyboard shortcuts, from the spec's "Pintasan editor".</summary>
public static class EditorShortcuts
{
    /// <summary>
    /// Like <see cref="Find(Key, ShortcutModifiers)"/>, except that a text field keeps every shortcut but Save,
    /// Duplicate and Back for itself, and the key capture field keeps them all.
    /// </summary>
    public static EditorCommand? Find(Key key, ShortcutModifiers modifiers, ShortcutFocus focus) => focus switch
    {
        ShortcutFocus.KeyCapture => null,
        ShortcutFocus.TextField => Find(key, modifiers) is
            (EditorCommand.Save or EditorCommand.Duplicate or EditorCommand.Back) and var command
            ? command
            : null,
        _ => Find(key, modifiers),
    };

    private static readonly ShortcutModifiers None = new(false, false, false);
    private static readonly ShortcutModifiers Ctrl = new(true, false, false);
    private static readonly ShortcutModifiers Alt = new(false, false, true);
    private static readonly ShortcutModifiers CtrlShift = new(true, true, false);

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
        (0x47, var m) when m == Ctrl => EditorCommand.Wrap, // G
        (0x47, var m) when m == CtrlShift => EditorCommand.Unwrap,
        (0x25, var m) when m == Alt => EditorCommand.Back, // Left
        _ => null,
    };
}
