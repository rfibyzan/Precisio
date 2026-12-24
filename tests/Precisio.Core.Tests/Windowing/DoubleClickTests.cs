using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class DoubleClickTests
{
    private const uint MaxMs = 500;

    private static bool Completes(ClickPoint first, ClickPoint second) => DoubleClick.Completes(first, second, MaxMs, 4, 4);

    [Theory]
    [InlineData(0, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void The_second_click_must_come_in_time(uint later, bool completes)
    {
        Completes(new ClickPoint(100, 100, 1000), new ClickPoint(100, 100, 1000 + later)).Should().Be(completes);
    }

    [Theory]
    [InlineData(102, 98, true)]
    [InlineData(103, 100, false)]
    [InlineData(100, 97, false)]
    public void The_second_click_must_stay_in_the_box_around_the_first(int x, int y, bool completes)
    {
        Completes(new ClickPoint(100, 100, 1000), new ClickPoint(x, y, 1100)).Should().Be(completes);
    }

    [Fact]
    public void The_clock_may_wrap_between_the_clicks()
    {
        Completes(new ClickPoint(0, 0, uint.MaxValue - 99), new ClickPoint(0, 0, 100)).Should().BeTrue();
        Completes(new ClickPoint(0, 0, uint.MaxValue - 99), new ClickPoint(0, 0, 500)).Should().BeFalse();
    }
}
