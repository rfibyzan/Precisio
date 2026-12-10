using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroAnalyzerTests
{
    private static IReadOnlyList<MacroIssue> Issues(params MacroStep[] steps) => MacroAnalyzer.Analyze(Macro(steps));

    [Fact]
    public void Total_duration_multiplies_repeats() =>
        MacroAnalyzer.TotalDurationUs(StepList.Of(Wait(1000), Repeat(3, Press(Keys.F), Wait(200), HoldFor(KeyChord.Of(Keys.W), 2000))))
            .Should().Be(1_000_000 + 3 * 2_200_000);

    [Fact]
    public void Total_duration_counts_hold_while_bodies() =>
        MacroAnalyzer.TotalDurationUs(StepList.Of(HoldWhile(Keys.Shift, Wait(5), Press(Keys.A), Wait(7))))
            .Should().Be(12_000);

    [Fact]
    public void Total_duration_is_null_with_forever() =>
        MacroAnalyzer.TotalDurationUs(StepList.Of(Repeat(2, Forever(Wait(1))))).Should().BeNull();

    [Fact]
    public void Total_duration_saturates_instead_of_overflowing() =>
        MacroAnalyzer.TotalDurationUs(StepList.Of(Repeat(1_000_000, Repeat(1_000_000, Wait(3_600_000))), Wait(5)))
            .Should().Be(long.MaxValue);

    [Fact]
    public void A_clean_macro_has_no_issues() =>
        Issues(Wait(1000), Repeat(5, Press(Keys.F), Wait(200), HoldFor(KeyChord.Of(Keys.W), 2000)), HoldWhile(Keys.Shift, Press(Keys.A)))
            .Should().BeEmpty();

    [Fact]
    public void Down_without_up_is_reported_at_the_down_step() =>
        Issues(Press(Keys.A), Down(Keys.Shift)).Should().Equal(new MacroIssue(MacroIssueKind.InputStillHeld, Path(1)));

    [Fact]
    public void Mouse_down_without_up_is_reported_inside_blocks() =>
        Issues(Repeat(2, Wait(1), MouseDown(MouseButton.Left, null)))
            .Should().Equal(new MacroIssue(MacroIssueKind.InputStillHeld, Path(0, 1)));

    [Fact]
    public void Down_released_later_or_inside_a_repeat_is_fine() =>
        Issues(Down(Keys.Shift), Repeat(5, Press(Keys.A)), Up(Keys.Shift), Repeat(2, Down(Keys.W), Wait(10), Up(Keys.W)))
            .Should().BeEmpty();

    [Fact]
    public void Forever_without_waits_is_flagged() =>
        Issues(Forever(Press(Keys.A))).Should().Equal(new MacroIssue(MacroIssueKind.ZeroDurationLoop, Path(0)));

    [Fact]
    public void A_zero_duration_macro_played_endlessly_is_flagged_at_the_root()
    {
        MacroAnalyzer.Analyze(Macro(Press(Keys.A)), PlaybackRepeat.Endless)
            .Should().Equal(new MacroIssue(MacroIssueKind.ZeroDurationLoop, Path()));
        MacroAnalyzer.Analyze(Macro(Press(Keys.A)), new PlaybackRepeat.For(TimeSpan.FromMinutes(1)))
            .Should().Equal(new MacroIssue(MacroIssueKind.ZeroDurationLoop, Path()));
    }

    [Fact]
    public void Finite_or_timed_playback_of_such_a_macro_is_fine()
    {
        MacroAnalyzer.Analyze(Macro(Press(Keys.A)), new PlaybackRepeat.Times(1000)).Should().BeEmpty();
        MacroAnalyzer.Analyze(Macro(Press(Keys.A), Wait(1)), PlaybackRepeat.Endless).Should().BeEmpty();
        MacroAnalyzer.Analyze(Macro(), PlaybackRepeat.Endless).Should().BeEmpty();
    }

    [Fact]
    public void Steps_after_forever_are_unreachable() =>
        Issues(Forever(Wait(10)), Press(Keys.A)).Should().Equal(new MacroIssue(MacroIssueKind.UnreachableAfterForever, Path(1)));

    [Fact]
    public void Empty_blocks_are_reported() =>
        Issues(Repeat(2), HoldWhile(Keys.Shift)).Should().Equal(
            new MacroIssue(MacroIssueKind.EmptyBlock, Path(0)),
            new MacroIssue(MacroIssueKind.EmptyBlock, Path(1)));

    [Fact]
    public void Blocks_nested_deeper_than_eight_are_reported()
    {
        MacroStep nested = Wait(1);
        for (int i = 0; i < 9; i++)
        {
            nested = Repeat(2, nested);
        }

        Issues(nested).Should().Equal(new MacroIssue(MacroIssueKind.TooDeep, Path(0, 0, 0, 0, 0, 0, 0, 0, 0)));
    }

    [Fact]
    public void Eight_levels_are_allowed()
    {
        MacroStep nested = Wait(1);
        for (int i = 0; i < 8; i++)
        {
            nested = Repeat(2, nested);
        }

        Issues(nested).Should().BeEmpty();
    }

    [Fact]
    public void Paths_print_as_dotted_indices() => Path(1, 0, 2).ToString().Should().Be("1.0.2");
}
