using FluentAssertions;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Input;

public class ClickSequenceTests
{
    [Fact]
    public void Single_click_at_cursor_is_press_then_release()
    {
        ClickSequence.Build(MouseButton.Left, clickCount: 1, at: null)
            .Should().Equal(new Press(MouseButton.Left), new Release(MouseButton.Left));
    }

    [Fact]
    public void Double_click_presses_and_releases_twice()
    {
        ClickSequence.Build(MouseButton.Middle, clickCount: 2, at: null)
            .Should().Equal(
                new Press(MouseButton.Middle), new Release(MouseButton.Middle),
                new Press(MouseButton.Middle), new Release(MouseButton.Middle));
    }

    [Fact]
    public void Click_at_a_position_moves_there_before_pressing()
    {
        var target = new NormalizedPoint(100, 200);

        ClickSequence.Build(MouseButton.Right, clickCount: 1, at: target)
            .Should().Equal(new MoveTo(target), new Press(MouseButton.Right), new Release(MouseButton.Right));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Click_count_below_one_is_rejected(int clickCount)
    {
        var act = () => ClickSequence.Build(MouseButton.Left, clickCount, at: null);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
