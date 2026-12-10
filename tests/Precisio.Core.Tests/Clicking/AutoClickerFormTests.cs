using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Input;

namespace Precisio.Core.Tests.Clicking;

public class AutoClickerFormTests
{
    [Fact]
    public void Default_form_clicks_left_every_100_ms_at_the_cursor_until_stopped()
    {
        AutoClickerFormResult result = new AutoClickerForm().Parse();

        result.Errors.Should().BeEmpty();
        result.Settings.Should().Be(new AutoClickerSettings { Interval = TimeSpan.FromMilliseconds(100) });
    }

    [Fact]
    public void Interval_adds_up_hours_minutes_seconds_and_milliseconds()
    {
        var form = new AutoClickerForm { Hours = "1", Minutes = "2", Seconds = "3", Milliseconds = "4" };

        form.Parse().Settings!.Interval.Should().Be(new TimeSpan(0, 1, 2, 3, 4));
    }

    [Fact]
    public void Empty_or_blank_interval_parts_count_as_zero()
    {
        var form = new AutoClickerForm { Hours = "", Minutes = "  ", Seconds = " 2 ", Milliseconds = "" };

        form.Parse().Settings!.Interval.Should().Be(TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    public void Interval_part_that_is_not_a_whole_number_is_rejected(string text)
    {
        var form = new AutoClickerForm { Seconds = text };

        AutoClickerFormResult result = form.Parse();

        result.Settings.Should().BeNull();
        result.Errors.Should().Equal(new FieldError(AutoClickerField.Seconds, FormError.NotAWholeNumber));
    }

    [Fact]
    public void Interval_of_zero_is_reported_on_the_milliseconds_field()
    {
        var form = new AutoClickerForm { Milliseconds = "0" };

        form.Parse().Errors.Should().Equal(new FieldError(AutoClickerField.Milliseconds, FormError.IntervalTooShort));
    }

    [Fact]
    public void Interval_of_one_millisecond_is_allowed()
    {
        var form = new AutoClickerForm { Milliseconds = "1" };

        form.Parse().Settings!.Interval.Should().Be(TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public void Interval_longer_than_a_day_is_reported_on_the_hours_field()
    {
        var form = new AutoClickerForm { Hours = "24", Milliseconds = "1" };

        form.Parse().Errors.Should().Equal(new FieldError(AutoClickerField.Hours, FormError.IntervalTooLong));
    }

    [Fact]
    public void Interval_of_exactly_one_day_is_allowed()
    {
        var form = new AutoClickerForm { Hours = "24", Milliseconds = "0" };

        form.Parse().Settings!.Interval.Should().Be(TimeSpan.FromDays(1));
    }

    [Fact]
    public void Interval_jitter_is_read_in_milliseconds()
    {
        var form = new AutoClickerForm { IntervalJitter = "20" };

        form.Parse().Settings!.IntervalJitter.Should().Be(TimeSpan.FromMilliseconds(20));
    }

    [Fact]
    public void Interval_jitter_of_half_the_interval_or_more_is_rejected()
    {
        var form = new AutoClickerForm { Milliseconds = "100", IntervalJitter = "50" };

        form.Parse().Errors.Should().Equal(new FieldError(AutoClickerField.IntervalJitter, FormError.JitterTooLarge));
    }

    [Fact]
    public void Repeat_count_is_used_when_repeating_a_fixed_number_of_times()
    {
        var form = new AutoClickerForm { RepeatMode = RepeatMode.Count, RepeatCount = "25" };

        form.Parse().Settings!.RepeatCount.Should().Be(25);
    }

    [Theory]
    [InlineData("0", FormError.RepeatCountTooSmall)]
    [InlineData("", FormError.NotAWholeNumber)]
    [InlineData("x", FormError.NotAWholeNumber)]
    public void Invalid_repeat_count_is_rejected_when_repeating_a_fixed_number_of_times(string text, FormError error)
    {
        var form = new AutoClickerForm { RepeatMode = RepeatMode.Count, RepeatCount = text };

        form.Parse().Errors.Should().Equal(new FieldError(AutoClickerField.RepeatCount, error));
    }

    [Fact]
    public void Repeat_count_text_is_ignored_when_clicking_until_stopped()
    {
        var form = new AutoClickerForm { RepeatMode = RepeatMode.UntilStopped, RepeatCount = "x" };

        AutoClickerFormResult result = form.Parse();

        result.Errors.Should().BeEmpty();
        result.Settings!.RepeatCount.Should().BeNull();
    }

    [Fact]
    public void Fixed_position_accepts_negative_coordinates_for_monitors_left_of_or_above_the_primary()
    {
        var form = new AutoClickerForm { PositionMode = PositionMode.Fixed, X = "-1920", Y = "-40" };

        form.Parse().Settings!.FixedPosition.Should().Be(new ScreenPoint(-1920, -40));
    }

    [Fact]
    public void Fixed_position_needs_both_coordinates()
    {
        var form = new AutoClickerForm { PositionMode = PositionMode.Fixed, X = "", Y = "1.5" };

        form.Parse().Errors.Should().Equal(
            new FieldError(AutoClickerField.X, FormError.NotAWholeNumber),
            new FieldError(AutoClickerField.Y, FormError.NotAWholeNumber));
    }

    [Fact]
    public void Position_jitter_is_used_with_a_fixed_position()
    {
        var form = new AutoClickerForm { PositionMode = PositionMode.Fixed, X = "10", Y = "20", PositionJitter = "3" };

        form.Parse().Settings!.PositionJitter.Should().Be(3);
    }

    [Fact]
    public void Coordinates_and_position_jitter_are_ignored_when_clicking_at_the_cursor()
    {
        var form = new AutoClickerForm { PositionMode = PositionMode.Cursor, X = "x", Y = "", PositionJitter = "5" };

        AutoClickerFormResult result = form.Parse();

        result.Errors.Should().BeEmpty();
        result.Settings!.FixedPosition.Should().BeNull();
        result.Settings.PositionJitter.Should().Be(0);
    }

    [Fact]
    public void Button_and_click_type_are_passed_through()
    {
        var form = new AutoClickerForm { Button = MouseButton.Middle, ClickType = ClickType.Double };

        AutoClickerSettings settings = form.Parse().Settings!;

        settings.Button.Should().Be(MouseButton.Middle);
        settings.ClickType.Should().Be(ClickType.Double);
    }

    [Fact]
    public void Every_invalid_field_is_reported_in_form_order()
    {
        var form = new AutoClickerForm
        {
            Minutes = "a",
            IntervalJitter = "b",
            RepeatMode = RepeatMode.Count,
            RepeatCount = "0",
            PositionMode = PositionMode.Fixed,
            X = "c",
            Y = "1",
            PositionJitter = "-1",
        };

        form.Parse().Errors.Select(e => e.Field).Should().Equal(
            AutoClickerField.Minutes,
            AutoClickerField.IntervalJitter,
            AutoClickerField.RepeatCount,
            AutoClickerField.X,
            AutoClickerField.PositionJitter);
    }

    [Fact]
    public void Valid_form_always_produces_settings_that_pass_validation()
    {
        var form = new AutoClickerForm
        {
            Milliseconds = "3",
            IntervalJitter = "1",
            RepeatMode = RepeatMode.Count,
            RepeatCount = "1",
            PositionMode = PositionMode.Fixed,
            X = "0",
            Y = "0",
            PositionJitter = "100",
        };

        AutoClickerSettings settings = form.Parse().Settings!;

        settings.Invoking(s => s.Validate()).Should().NotThrow();
    }
}
