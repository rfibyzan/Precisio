using FluentAssertions;
using Precisio.Core.Macros;

namespace Precisio.Core.Tests.Macros;

public class MacroPlaybackFormTests
{
    [Fact]
    public void Defaults_play_once_at_1x()
    {
        PlaybackFormResult result = new MacroPlaybackForm().Parse();

        result.Options.Should().Be(PlaybackOptions.Once);
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Count_mode_repeats_that_many_times()
    {
        PlaybackFormResult result = new MacroPlaybackForm { RepeatCount = " 7 " }.Parse();

        result.Options!.Repeat.Should().Be(new PlaybackRepeat.Times(7));
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Until_stopped_ignores_the_count_field()
    {
        PlaybackFormResult result = new MacroPlaybackForm
        {
            RepeatMode = PlaybackRepeatMode.UntilStopped,
            RepeatCount = "abc",
        }.Parse();

        result.Options!.Repeat.Should().Be(PlaybackRepeat.Endless);
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Duration_mode_plays_for_minutes()
    {
        PlaybackFormResult result = new MacroPlaybackForm
        {
            RepeatMode = PlaybackRepeatMode.ForDuration,
            DurationMinutes = "90",
            RepeatCount = "abc",
        }.Parse();

        result.Options!.Repeat.Should().Be(new PlaybackRepeat.For(TimeSpan.FromMinutes(90)));
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Speed_is_passed_through()
    {
        new MacroPlaybackForm { Speed = 0.25 }.Parse().Options!.Speed.Should().Be(0.25);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("-3")]
    public void Count_must_be_a_whole_number(string text)
    {
        PlaybackFormResult result = new MacroPlaybackForm { RepeatCount = text }.Parse();

        result.Options.Should().BeNull();
        result.Errors.Should().Equal(new PlaybackFieldError(PlaybackField.RepeatCount, PlaybackFormError.NotAWholeNumber));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1000001")]
    [InlineData("99999999999")]
    public void Count_must_be_1_to_1_000_000(string text)
    {
        PlaybackFormResult result = new MacroPlaybackForm { RepeatCount = text }.Parse();

        result.Options.Should().BeNull();
        result.Errors.Should().Equal(new PlaybackFieldError(PlaybackField.RepeatCount, PlaybackFormError.RepeatCountOutOfRange));
        new MacroPlaybackForm { RepeatCount = "1000000" }.Parse().Options!.Repeat
            .Should().Be(new PlaybackRepeat.Times(MacroPlaybackForm.MaxRepeatCount));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10081")]
    public void Duration_must_be_1_to_10_080_minutes(string text)
    {
        PlaybackFormResult result = new MacroPlaybackForm { RepeatMode = PlaybackRepeatMode.ForDuration, DurationMinutes = text }.Parse();

        result.Options.Should().BeNull();
        result.Errors.Should().Equal(new PlaybackFieldError(PlaybackField.DurationMinutes, PlaybackFormError.DurationOutOfRange));
        new MacroPlaybackForm { RepeatMode = PlaybackRepeatMode.ForDuration, DurationMinutes = "10080" }.Parse().Options!.Repeat
            .Should().Be(new PlaybackRepeat.For(TimeSpan.FromMinutes(MacroPlaybackForm.MaxDurationMinutes)));
    }

    [Fact]
    public void Speed_presets_match_the_design()
    {
        MacroPlaybackForm.SpeedPresets.Should().Equal(0.25, 0.5, 1, 2, 10, 100);
    }
}
