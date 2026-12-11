using FluentAssertions;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Input;

public class ChordBuilderTests
{
    private static Key K(string name) => Key.TryParse(name, out var key) ? key : throw new ArgumentException(name);

    private static KeyChord Chord(string text) => KeyChord.TryParse(text, out var chord) ? chord! : throw new ArgumentException(text);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ctrl_then_S_gives_Ctrl_S_whichever_is_released_first(bool sFirst)
    {
        var builder = new ChordBuilder();
        builder.KeyDown(Keys.Ctrl);
        builder.KeyDown(Keys.S);

        var first = builder.KeyUp(sFirst ? Keys.S : Keys.Ctrl);
        var last = builder.KeyUp(sFirst ? Keys.Ctrl : Keys.S);

        first.Should().BeNull();
        last!.ToString().Should().Be("Ctrl+S");
        builder.IsCapturing.Should().BeFalse();
    }

    [Fact]
    public void Shift_alone_gives_Shift()
    {
        var builder = new ChordBuilder();
        builder.KeyDown(Keys.Shift);

        builder.IsCapturing.Should().BeTrue();
        builder.KeyUp(Keys.Shift)!.ToString().Should().Be("Shift");
    }

    [Fact]
    public void Modifiers_come_first()
    {
        var builder = new ChordBuilder();
        builder.KeyDown(Keys.S);
        builder.KeyDown(Keys.Shift);
        builder.KeyDown(Keys.Ctrl);

        builder.KeyUp(Keys.S);
        builder.KeyUp(Keys.Shift);
        builder.KeyUp(Keys.Ctrl)!.ToString().Should().Be("Ctrl+Shift+S");
    }

    [Fact]
    public void Auto_repeat_is_ignored()
    {
        var builder = new ChordBuilder();
        builder.KeyDown(Keys.A);
        builder.KeyDown(Keys.A);
        builder.KeyDown(Keys.A);

        builder.KeyUp(Keys.A)!.ToString().Should().Be("A");
    }

    [Fact]
    public void A_sixth_key_is_ignored()
    {
        var builder = new ChordBuilder();
        string[] names = ["A", "B", "C", "D", "E", "F"];
        foreach (var name in names)
        {
            builder.KeyDown(K(name));
        }

        KeyChord? chord = null;
        foreach (var name in names)
        {
            chord = builder.KeyUp(K(name));
        }

        chord!.ToString().Should().Be("A+B+C+D+E");
    }

    [Fact]
    public void Key_up_without_key_down_gives_nothing()
    {
        var builder = new ChordBuilder();

        builder.KeyUp(Keys.A).Should().BeNull();
        builder.IsCapturing.Should().BeFalse();
    }

    [Fact]
    public void Reset_drops_the_capture()
    {
        var builder = new ChordBuilder();
        builder.KeyDown(Keys.Ctrl);

        builder.Reset();

        builder.IsCapturing.Should().BeFalse();
        builder.KeyUp(Keys.Ctrl).Should().BeNull();
    }

    [Theory]
    [InlineData("Tab", false)]
    [InlineData("Esc", false)]
    [InlineData("A", true)]
    [InlineData("Ctrl", true)]
    [InlineData("F1", true)]
    public void IsCapturable_leaves_out_Tab_and_Esc(string key, bool capturable)
    {
        ChordBuilder.IsCapturable(K(key)).Should().Be(capturable);
    }

    [Theory]
    [InlineData("Ctrl+A", "F6", "Ctrl+F6")]
    [InlineData("A", "F6", "F6")]
    [InlineData("Shift", "Tab", "Shift+Tab")]
    [InlineData("D", "Win", "Win+D")]
    [InlineData("Shift+S", "Win", "Shift+Win+S")]
    [InlineData("Win+D", "Win", "D")]
    [InlineData("Shift", "Shift", "Shift")]
    [InlineData("Ctrl+Shift+Alt+Win+A", "RightCtrl", "Ctrl+Shift+Alt+Win+A")]
    [InlineData("Ctrl+A+B", "F6", "Ctrl+A+F6")]
    public void Pick_follows_the_list_rules(string current, string picked, string expected)
    {
        ChordBuilder.Pick(Chord(current), K(picked)).ToString().Should().Be(expected);
    }

    [Fact]
    public void The_list_offers_the_keys_that_cannot_be_captured()
    {
        string[][] expected =
        [
            ["F6", "F8", "F9", "Esc", "Tab"],
            ["Ctrl", "Shift", "Alt", "Win"],
            ["LeftCtrl", "RightCtrl", "LeftShift", "RightShift", "LeftAlt", "RightAlt", "RightWin"],
            ["F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24"],
            ["Pause", "PrintScreen", "Menu"],
        ];

        IReadOnlyList<IReadOnlyList<Key>> groups = ChordBuilder.ListKeyGroups([Keys.F6, Keys.F8, Keys.F9, Keys.Escape]);

        groups.Select(g => g.Select(k => k.Name).ToArray()).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
    }

    [Fact]
    public void The_first_group_follows_the_hotkeys_in_use()
    {
        // The hook takes the main key of each hotkey before the field sees it; F6 is free once it is not one.
        Key f10 = new(0x79);
        Key leftCtrl = new(0xA2);

        ChordBuilder.ListKeyGroups([f10, Keys.F9, leftCtrl, Keys.Escape])[0].Select(k => k.Name)
            .Should().Equal("F10", "F9", "Esc", "Tab");
    }
}
