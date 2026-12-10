using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;

namespace Precisio.Core.Tests.Macros;

public class MacroInputSequenceTests
{
    private static readonly NormalizedPoint P = new(100, 200);
    private static readonly Key Enter = new(0x0D);
    private static readonly Key Tab = new(0x09);

    [Fact]
    public void Move_is_one_absolute_move()
    {
        MacroInputSequence.Move(P).Should().Equal(new MoveTo(P));
    }

    [Fact]
    public void Button_with_position_moves_first()
    {
        MacroInputSequence.Button(MouseButton.X1, down: true, at: P)
            .Should().Equal(new MoveTo(P), new Press(MouseButton.X1));
    }

    [Fact]
    public void Button_without_position_only_presses_or_releases()
    {
        MacroInputSequence.Button(MouseButton.X2, down: false, at: null)
            .Should().Equal(new Release(MouseButton.X2));
    }

    [Theory]
    [InlineData(ScrollDirection.Up, false, 120)]
    [InlineData(ScrollDirection.Down, false, -120)]
    [InlineData(ScrollDirection.Right, true, 120)]
    [InlineData(ScrollDirection.Left, true, -120)]
    public void Scroll_sends_one_notch_per_tick(ScrollDirection direction, bool horizontal, int delta)
    {
        MacroInputSequence.Scroll(direction, ticks: 3, at: null)
            .Should().Equal(new Wheel(horizontal, delta), new Wheel(horizontal, delta), new Wheel(horizontal, delta));
    }

    [Fact]
    public void Scroll_with_position_moves_first()
    {
        MacroInputSequence.Scroll(ScrollDirection.Down, ticks: 1, at: P)
            .Should().Equal(new MoveTo(P), new Wheel(false, -MacroInputSequence.WheelDelta));
    }

    [Fact]
    public void Keys_down_and_up_keep_the_given_order()
    {
        MacroInputSequence.KeysDown([Keys.Ctrl, Keys.W])
            .Should().Equal(new KeyDown(Keys.Ctrl), new KeyDown(Keys.W));
        MacroInputSequence.KeysUp([Keys.W, Keys.Ctrl])
            .Should().Equal(new KeyUp(Keys.W), new KeyUp(Keys.Ctrl));
    }

    [Fact]
    public void Press_releases_in_reverse()
    {
        MacroInputSequence.Press(KeyChord.Of(Keys.Ctrl, Keys.S))
            .Should().Equal(new KeyDown(Keys.Ctrl), new KeyDown(Keys.S), new KeyUp(Keys.S), new KeyUp(Keys.Ctrl));
    }

    [Fact]
    public void Text_sends_each_utf16_unit_down_then_up()
    {
        MacroInputSequence.Text("Hi😀").Should().Equal(
            new CharDown('H'), new CharUp('H'),
            new CharDown('i'), new CharUp('i'),
            new CharDown('\uD83D'), new CharUp('\uD83D'),
            new CharDown('\uDE00'), new CharUp('\uDE00'));
    }

    [Fact]
    public void Line_breaks_and_tabs_become_keys()
    {
        MacroInputSequence.Text("a\r\nb\nc\rd\te").Should().Equal(
            new CharDown('a'), new CharUp('a'),
            new KeyDown(Enter), new KeyUp(Enter),
            new CharDown('b'), new CharUp('b'),
            new KeyDown(Enter), new KeyUp(Enter),
            new CharDown('c'), new CharUp('c'),
            new KeyDown(Enter), new KeyUp(Enter),
            new CharDown('d'), new CharUp('d'),
            new KeyDown(Tab), new KeyUp(Tab),
            new CharDown('e'), new CharUp('e'));
    }
}
