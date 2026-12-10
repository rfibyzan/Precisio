using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Clicking;

public class AutoClickerSettingsTests
{
    private static TimeSpan Ms(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static readonly AutoClickerSettings Valid = new() { Interval = Ms(10) };

    [Fact]
    public void Default_settings_with_an_interval_are_valid()
    {
        var act = () => Valid.Validate();

        act.Should().NotThrow();
    }

    [Fact]
    public void Interval_below_one_millisecond_is_rejected()
    {
        var act = () => (Valid with { Interval = Ms(0.5) }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.Interval));
    }

    [Fact]
    public void Repeat_count_of_zero_is_rejected()
    {
        var act = () => (Valid with { RepeatCount = 0 }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.RepeatCount));
    }

    [Fact]
    public void Negative_interval_jitter_is_rejected()
    {
        var act = () => (Valid with { IntervalJitter = Ms(-1) }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.IntervalJitter));
    }

    [Fact]
    public void Interval_jitter_of_half_the_interval_or_more_is_rejected_because_clicks_could_reorder()
    {
        var act = () => (Valid with { IntervalJitter = Ms(5) }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.IntervalJitter));
    }

    [Fact]
    public void Negative_position_jitter_is_rejected()
    {
        var act = () => (Valid with { FixedPosition = new ScreenPoint(1, 1), PositionJitter = -1 }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.PositionJitter));
    }

    [Fact]
    public void Position_jitter_without_a_fixed_position_is_rejected()
    {
        var act = () => (Valid with { PositionJitter = 3 }).Validate();

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(AutoClickerSettings.PositionJitter));
    }

    [Theory]
    [InlineData(9.9, true)]
    [InlineData(10, false)]
    public void Intervals_under_ten_milliseconds_are_flagged_for_a_warning(double intervalMs, bool expected)
    {
        (Valid with { Interval = Ms(intervalMs) }).IsBelowRecommendedInterval.Should().Be(expected);
    }
}
