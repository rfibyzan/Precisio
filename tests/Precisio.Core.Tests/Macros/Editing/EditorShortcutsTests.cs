using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros.Editing;

namespace Precisio.Core.Tests.Macros.Editing;

public class EditorShortcutsTests
{
    private const ushort Insert = 0x2D;
    private const ushort Delete = 0x2E;
    private const ushort Left = 0x25;
    private const ushort Up = 0x26;
    private const ushort Down = 0x28;

    [Theory]
    [InlineData(Insert, false, false, false, EditorCommand.AddStep)]
    [InlineData(Delete, false, false, false, EditorCommand.Delete)]
    [InlineData(0x44, true, false, false, EditorCommand.Duplicate)] // Ctrl+D
    [InlineData(Up, false, false, true, EditorCommand.MoveUp)]
    [InlineData(Down, false, false, true, EditorCommand.MoveDown)]
    [InlineData(0x5A, true, false, false, EditorCommand.Undo)] // Ctrl+Z
    [InlineData(0x59, true, false, false, EditorCommand.Redo)] // Ctrl+Y
    [InlineData(0x53, true, false, false, EditorCommand.Save)] // Ctrl+S
    [InlineData(0x47, true, false, false, EditorCommand.Wrap)] // Ctrl+G
    [InlineData(0x47, true, true, false, EditorCommand.Unwrap)] // Ctrl+Shift+G
    [InlineData(Left, false, false, true, EditorCommand.Back)] // Alt+Left
    public void Find_maps_the_spec_shortcuts(ushort key, bool ctrl, bool shift, bool alt, EditorCommand command)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt)).Should().Be(command);
    }

    [Theory]
    [InlineData(0x44, false, false, false)] // D
    [InlineData(0x44, true, true, false)] // Ctrl+Shift+D
    [InlineData(0x5A, true, false, true)] // Ctrl+Alt+Z
    [InlineData(Up, false, false, false)] // Up
    [InlineData(Left, false, false, false)] // Left folds a block
    [InlineData(Delete, false, true, false)] // Shift+Delete
    [InlineData(Insert, true, false, false)] // Ctrl+Insert
    public void Find_needs_exact_modifiers(ushort key, bool ctrl, bool shift, bool alt)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt)).Should().BeNull();
    }

    [Theory]
    [InlineData(Delete, false, false)]
    [InlineData(Insert, false, false)]
    [InlineData(0x5A, true, false)] // Ctrl+Z
    [InlineData(0x59, true, false)] // Ctrl+Y
    [InlineData(Up, false, true)] // Alt+Up
    [InlineData(Down, false, true)] // Alt+Down
    [InlineData(0x47, true, false)] // Ctrl+G
    public void Text_field_leaves_editing_keys_to_the_field(ushort key, bool ctrl, bool alt)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, false, alt), ShortcutFocus.TextField).Should().BeNull();
    }

    [Theory]
    [InlineData(0x53, true, false, EditorCommand.Save)] // Ctrl+S
    [InlineData(0x44, true, false, EditorCommand.Duplicate)] // Ctrl+D
    [InlineData(Left, false, true, EditorCommand.Back)] // Alt+Left
    public void Text_field_keeps_save_duplicate_and_back(ushort key, bool ctrl, bool alt, EditorCommand command)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, false, alt), ShortcutFocus.TextField).Should().Be(command);
    }

    [Theory]
    [MemberData(nameof(SpecShortcuts))]
    public void Key_capture_takes_every_key(ushort key, bool ctrl, bool shift, bool alt, EditorCommand _)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt), ShortcutFocus.KeyCapture).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(SpecShortcuts))]
    public void Other_focus_is_unchanged(ushort key, bool ctrl, bool shift, bool alt, EditorCommand command)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt), ShortcutFocus.Other).Should().Be(command);
    }

    public static TheoryData<ushort, bool, bool, bool, EditorCommand> SpecShortcuts => new()
    {
        { Insert, false, false, false, EditorCommand.AddStep },
        { Delete, false, false, false, EditorCommand.Delete },
        { 0x44, true, false, false, EditorCommand.Duplicate },
        { Up, false, false, true, EditorCommand.MoveUp },
        { Down, false, false, true, EditorCommand.MoveDown },
        { 0x5A, true, false, false, EditorCommand.Undo },
        { 0x59, true, false, false, EditorCommand.Redo },
        { 0x53, true, false, false, EditorCommand.Save },
        { Left, false, false, true, EditorCommand.Back },
    };
}
