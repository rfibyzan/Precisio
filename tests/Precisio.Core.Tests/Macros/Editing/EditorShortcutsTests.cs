using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros.Editing;

namespace Precisio.Core.Tests.Macros.Editing;

public class EditorShortcutsTests
{
    private const ushort Insert = 0x2D;
    private const ushort Delete = 0x2E;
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
    public void Find_maps_the_spec_shortcuts(ushort key, bool ctrl, bool shift, bool alt, EditorCommand command)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt)).Should().Be(command);
    }

    [Theory]
    [InlineData(0x44, false, false, false)] // D
    [InlineData(0x44, true, true, false)] // Ctrl+Shift+D
    [InlineData(0x5A, true, false, true)] // Ctrl+Alt+Z
    [InlineData(Up, false, false, false)] // Up
    [InlineData(Delete, false, true, false)] // Shift+Delete
    [InlineData(Insert, true, false, false)] // Ctrl+Insert
    public void Find_needs_exact_modifiers(ushort key, bool ctrl, bool shift, bool alt)
    {
        EditorShortcuts.Find(new Key(key), new ShortcutModifiers(ctrl, shift, alt)).Should().BeNull();
    }
}
