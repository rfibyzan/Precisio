using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class MenuNavigationTests
{
    private static readonly bool[] AllEnabled = [true, true, true, true];

    // 0 and 3 can be chosen; 1 and 2 are greyed out.
    private static readonly bool[] Gap = [true, false, false, true];

    [Fact]
    public void First_and_last_skip_disabled_entries()
    {
        bool[] enabled = [false, true, true, false];
        MenuNavigation.First(enabled).Should().Be(1);
        MenuNavigation.Last(enabled).Should().Be(2);
    }

    [Fact]
    public void Nothing_to_choose_gives_minus_one()
    {
        bool[] none = [false, false];
        MenuNavigation.First(none).Should().Be(-1);
        MenuNavigation.Last(none).Should().Be(-1);
        MenuNavigation.Step(none, -1, 1).Should().Be(-1);
        MenuNavigation.Page(none, -1, 1, 5).Should().Be(-1);
        MenuNavigation.ByLetter(["a", "b"], none, -1, 'a').Should().Be(-1);
        MenuNavigation.First([]).Should().Be(-1);
    }

    [Fact]
    public void Down_and_up_move_one_entry()
    {
        MenuNavigation.Step(AllEnabled, 1, 1).Should().Be(2);
        MenuNavigation.Step(AllEnabled, 2, -1).Should().Be(1);
    }

    [Fact]
    public void Down_and_up_wrap_around_like_windows_menus()
    {
        MenuNavigation.Step(AllEnabled, 3, 1).Should().Be(0);
        MenuNavigation.Step(AllEnabled, 0, -1).Should().Be(3);
    }

    [Fact]
    public void Step_skips_disabled_entries()
    {
        MenuNavigation.Step(Gap, 0, 1).Should().Be(3);
        MenuNavigation.Step(Gap, 3, -1).Should().Be(0);
    }

    [Fact]
    public void Step_with_nothing_selected_starts_at_the_end_it_moves_from()
    {
        MenuNavigation.Step(Gap, -1, 1).Should().Be(0);
        MenuNavigation.Step(Gap, -1, -1).Should().Be(3);
    }

    [Fact]
    public void Step_stays_on_the_only_enabled_entry()
    {
        bool[] one = [false, true, false];
        MenuNavigation.Step(one, 1, 1).Should().Be(1);
        MenuNavigation.Step(one, 1, -1).Should().Be(1);
    }

    [Fact]
    public void Page_moves_by_the_page_and_stops_at_the_ends()
    {
        bool[] ten = [.. Enumerable.Repeat(true, 10)];
        MenuNavigation.Page(ten, 2, 1, 4).Should().Be(6);
        MenuNavigation.Page(ten, 8, 1, 4).Should().Be(9);
        MenuNavigation.Page(ten, 6, -1, 4).Should().Be(2);
        MenuNavigation.Page(ten, 1, -1, 4).Should().Be(0);
    }

    [Fact]
    public void Page_landing_on_a_disabled_entry_goes_on_then_back()
    {
        bool[] enabled = [true, true, false, false, true, false];
        MenuNavigation.Page(enabled, 0, 1, 2).Should().Be(4);
        MenuNavigation.Page(enabled, 4, 1, 2).Should().Be(4);
        MenuNavigation.Page(enabled, 4, -1, 2).Should().Be(1);
    }

    [Fact]
    public void Page_with_nothing_selected_starts_at_the_end_it_moves_from()
    {
        MenuNavigation.Page(Gap, -1, 1, 2).Should().Be(0);
        MenuNavigation.Page(Gap, -1, -1, 2).Should().Be(3);
    }

    [Fact]
    public void Letter_finds_the_next_entry_starting_with_it_and_wraps()
    {
        string[] texts = ["Klik", "Scroll", "Ketik teks", "Tunggu"];
        MenuNavigation.ByLetter(texts, AllEnabled, -1, 'k').Should().Be(0);
        MenuNavigation.ByLetter(texts, AllEnabled, 0, 'K').Should().Be(2);
        MenuNavigation.ByLetter(texts, AllEnabled, 2, 'k').Should().Be(0);
        MenuNavigation.ByLetter(texts, AllEnabled, 1, 'x').Should().Be(-1);
    }

    [Fact]
    public void Letter_skips_disabled_entries()
    {
        string[] texts = ["Alpha", "Alt", "Beta", "Also"];
        MenuNavigation.ByLetter(texts, Gap, 0, 'a').Should().Be(3);
    }
}
