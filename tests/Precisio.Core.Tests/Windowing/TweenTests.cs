using FluentAssertions;
using Precisio.Core.Windowing;

namespace Precisio.Core.Tests.Windowing;

public class TweenTests
{
    [Fact]
    public void A_value_at_rest_never_moves()
    {
        Tween tween = Tween.At(3);

        tween.IsMovingAt(0).Should().BeFalse();
        tween.ValueAt(0).Should().Be(3);
        tween.ValueAt(1_000_000).Should().Be(3);
    }

    [Fact]
    public void It_starts_where_it_was_and_ends_exactly_on_the_target()
    {
        Tween tween = Tween.At(1).To(4, nowUs: 1_000, durationUs: 250_000);

        tween.ValueAt(1_000).Should().Be(1);
        tween.IsMovingAt(250_999).Should().BeTrue();
        tween.IsMovingAt(251_000).Should().BeFalse();
        tween.ValueAt(251_000).Should().Be(4);
        tween.ValueAt(9_000_000).Should().Be(4);
    }

    [Fact]
    public void Turning_back_midway_continues_from_the_value_shown()
    {
        Tween there = Tween.At(0).To(1, nowUs: 0, durationUs: 150_000);
        double shown = there.ValueAt(40_000);

        Tween back = there.To(0, nowUs: 40_000, durationUs: 150_000);

        shown.Should().BeInRange(0.1, 0.9);
        back.ValueAt(40_000).Should().Be(shown);
        back.ValueAt(80_000).Should().BeLessThan(shown);
        back.ValueAt(190_000).Should().Be(0);
    }

    [Fact]
    public void A_duration_of_zero_is_there_at_once()
    {
        Tween tween = Tween.At(0).To(1, nowUs: 5, durationUs: 0);

        tween.IsMovingAt(5).Should().BeFalse();
        tween.ValueAt(5).Should().Be(1);
    }

    /// <summary>Expected values: the same curve sampled at two million points, outside this code.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(0.1, 0.401097)]
    [InlineData(0.25, 0.764865)]
    [InlineData(0.5, 0.961383)]
    [InlineData(0.75, 0.996894)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    public void Smooth_out_is_the_cubic_bezier(double time, double expected) =>
        Tween.SmoothOut(time).Should().BeApproximately(expected, 0.00001);
}
