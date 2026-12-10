using FluentAssertions;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Input;

public class KeyChordTests
{
    [Fact]
    public void Modifiers_come_first_in_fixed_order() =>
        KeyChord.Of(Keys.S, Keys.Alt, Keys.Ctrl).ToString().Should().Be("Ctrl+Alt+S");

    [Fact]
    public void Parse_and_print_round_trip() =>
        (KeyChord.TryParse("shift + ctrl + f", out KeyChord? chord) ? chord!.ToString() : null).Should().Be("Ctrl+Shift+F");

    [Fact]
    public void Chords_compare_by_keys()
    {
        KeyChord.Of(Keys.Ctrl, Keys.S).Should().Be(KeyChord.Of(Keys.S, Keys.Ctrl));
        KeyChord.Of(Keys.Ctrl, Keys.S).GetHashCode().Should().Be(KeyChord.Of(Keys.S, Keys.Ctrl).GetHashCode());
    }

    [Fact]
    public void Duplicate_empty_or_oversized_chords_are_rejected()
    {
        FluentActions.Invoking(() => KeyChord.Of()).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => KeyChord.Of(Keys.A, Keys.A)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => KeyChord.Of(Keys.Ctrl, Keys.Shift, Keys.Alt, Keys.Win, Keys.A, Keys.F))
            .Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Hyper")]
    [InlineData("A+a")]
    public void Invalid_text_does_not_parse(string text) => KeyChord.TryParse(text, out _).Should().BeFalse();
}
