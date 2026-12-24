using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class ListNavigationTests
{
    [Theory]
    [InlineData(ListKey.Down, 0)]
    [InlineData(ListKey.PageDown, 0)]
    [InlineData(ListKey.Home, 0)]
    [InlineData(ListKey.Up, 9)]
    [InlineData(ListKey.PageUp, 9)]
    [InlineData(ListKey.End, 9)]
    public void With_nothing_selected_a_key_starts_at_the_end_it_comes_from(ListKey key, int row)
    {
        ListNavigation.Target(key, -1, 10, 4).Should().Be(row);
    }

    [Theory]
    [InlineData(ListKey.Down, 6)]
    [InlineData(ListKey.Up, 4)]
    [InlineData(ListKey.PageDown, 9)]
    [InlineData(ListKey.PageUp, 1)]
    [InlineData(ListKey.Home, 0)]
    [InlineData(ListKey.End, 9)]
    public void Keys_move_from_the_selected_row(ListKey key, int row)
    {
        ListNavigation.Target(key, 5, 10, 4).Should().Be(row);
    }

    [Theory]
    [InlineData(ListKey.Up, 0)]
    [InlineData(ListKey.PageUp, 0)]
    [InlineData(ListKey.Home, 0)]
    [InlineData(ListKey.Down, 9)]
    [InlineData(ListKey.PageDown, 9)]
    [InlineData(ListKey.End, 9)]
    public void Keys_stop_at_the_ends(ListKey key, int row)
    {
        ListNavigation.Target(key, row, 10, 4).Should().Be(row);
    }

    [Fact]
    public void A_page_is_at_least_one_row()
    {
        ListNavigation.Target(ListKey.PageDown, 5, 10, 0).Should().Be(6);
        ListNavigation.Target(ListKey.PageUp, 5, 10, 0).Should().Be(4);
    }

    [Fact]
    public void An_empty_list_has_no_row()
    {
        foreach (ListKey key in Enum.GetValues<ListKey>())
        {
            ListNavigation.Target(key, -1, 0, 4).Should().Be(-1);
        }
    }
}
