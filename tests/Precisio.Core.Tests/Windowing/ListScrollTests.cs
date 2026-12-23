using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class ListScrollTests
{
    [Theory]
    [InlineData(0, 0, 300)] // Exactly the view.
    [InlineData(50, 60, 200)]
    [InlineData(50, 50, 350)]
    public void What_is_in_view_does_not_move_the_list(int offset, int start, int end)
    {
        ListScroll.Reveal(offset, view: 300, start, end).Should().Be(offset);
    }

    [Fact]
    public void Something_past_the_end_moves_the_list_only_until_its_end_shows()
    {
        ListScroll.Reveal(offset: 0, view: 300, start: 96, end: 344).Should().Be(44);
    }

    [Fact]
    public void Something_before_the_start_moves_the_list_back_only_until_its_start_shows()
    {
        ListScroll.Reveal(offset: 120, view: 300, start: 32, end: 280).Should().Be(32);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(400)]
    public void Something_larger_than_the_view_shows_its_start(int offset)
    {
        ListScroll.Reveal(offset, view: 200, start: 100, end: 348).Should().Be(100);
    }
}
