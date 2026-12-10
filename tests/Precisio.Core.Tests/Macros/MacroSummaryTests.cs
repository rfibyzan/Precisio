using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroSummaryTests
{
    // 1 Wait / 2 Repeat / 3 Press F / 4 Wait / 5 HoldWhile / 6 Click
    private static readonly StepList Sample = StepList.Of(
        Wait(1000),
        new RepeatStep(5, StepList.Of(Press(Keys.F), Wait(200))),
        new HoldWhileStep(new HeldKeys(KeyChord.Of(Keys.Shift)), StepList.Of(Click(MouseButton.Left, 1, At(412, 318)))));

    [Fact]
    public void Counts_blocks_and_their_steps()
    {
        MacroSummary.CountSteps(Sample).Should().Be(6);
        MacroSummary.CountSteps(StepList.Empty).Should().Be(0);
    }

    [Theory]
    [InlineData(new[] { 0 }, 1)]
    [InlineData(new[] { 1 }, 2)]
    [InlineData(new[] { 1, 1 }, 4)]
    [InlineData(new[] { 2 }, 5)]
    [InlineData(new[] { 2, 0 }, 6)]
    public void Display_numbers_follow_the_rows(int[] path, int expected)
    {
        MacroSummary.DisplayNumber(Sample, Path(path)).Should().Be(expected);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 3 })]
    [InlineData(new[] { 0, 0 })]
    [InlineData(new[] { -1 })]
    public void Display_number_rejects_bad_paths(int[] path)
    {
        FluentActions.Invoking(() => MacroSummary.DisplayNumber(Sample, Path(path))).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0L, "00:00")]
    [InlineData(1L, "00:01")]
    [InlineData(48_000_000L, "00:48")]
    [InlineData(59_999_999L, "01:00")]
    [InlineData(3_600_000_000L, "1:00:00")]
    [InlineData(90_061_000_000L, "25:01:01")]
    public void Clock_text(long microseconds, string expected)
    {
        MacroSummary.FormatClock(microseconds).Should().Be(expected);
    }

    [Fact]
    public void Clock_text_survives_the_overflow_marker()
    {
        FluentActions.Invoking(() => MacroSummary.FormatClock(long.MaxValue)).Should().NotThrow();
    }

    private static readonly DurationUnits Indonesian = new("ms", "dtk", "mnt", "jam", ',', '.');

    [Theory]
    [InlineData(0L, "0 ms")]
    [InlineData(500L, "0,5 ms")]
    [InlineData(1_000L, "1 ms")]
    [InlineData(200_000L, "200 ms")]
    [InlineData(999_400L, "999,4 ms")]
    [InlineData(999_960L, "1 dtk")]
    [InlineData(1_000_000L, "1 dtk")]
    [InlineData(1_250_000L, "1,3 dtk")]
    [InlineData(1_500_000L, "1,5 dtk")]
    [InlineData(59_960_000L, "1 mnt")]
    [InlineData(125_400_000L, "2 mnt 5 dtk")]
    [InlineData(3_599_600_000L, "1 jam")]
    [InlineData(5_400_000_000L, "1 jam 30 mnt")]
    [InlineData(86_400_000_000L, "24 jam")]
    [InlineData(3_600_000_000_000_000L, "1.000.000 jam")]
    [InlineData(long.MaxValue, "2.562.047.788 jam 1 mnt")]
    public void Duration_text(long microseconds, string expected)
    {
        MacroSummary.FormatDuration(microseconds, Indonesian).Should().Be(expected);
    }

    [Fact]
    public void Duration_text_rejects_negative()
    {
        FluentActions.Invoking(() => MacroSummary.FormatDuration(-1, Indonesian)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
