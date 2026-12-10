using System.Globalization;

namespace Precisio.Core.Macros;

public enum PlaybackRepeatMode
{
    Count,
    UntilStopped,
    ForDuration,
}

public enum PlaybackField
{
    RepeatCount,
    DurationMinutes,
}

public enum PlaybackFormError
{
    NotAWholeNumber,
    RepeatCountOutOfRange,
    DurationOutOfRange,
}

public readonly record struct PlaybackFieldError(PlaybackField Field, PlaybackFormError Error);

public sealed record PlaybackFormResult(PlaybackOptions? Options, IReadOnlyList<PlaybackFieldError> Errors);

/// <summary>The Macro tab's speed and repetition, as the user set them.</summary>
public sealed record MacroPlaybackForm
{
    public const int MaxRepeatCount = 1_000_000;

    /// <summary>Seven days.</summary>
    public const int MaxDurationMinutes = 10_080;

    public static readonly IReadOnlyList<double> SpeedPresets = [0.25, 0.5, 1, 2, 10, 100];

    public double Speed { get; init; } = 1;

    public PlaybackRepeatMode RepeatMode { get; init; } = PlaybackRepeatMode.Count;

    public string RepeatCount { get; init; } = "1";

    public string DurationMinutes { get; init; } = "5";

    /// <summary>Only the field of the chosen <see cref="RepeatMode"/> is read.</summary>
    public PlaybackFormResult Parse()
    {
        PlaybackRepeat repeat;
        switch (RepeatMode)
        {
            case PlaybackRepeatMode.Count:
                if (Read(RepeatCount, MaxRepeatCount) is not { } count)
                {
                    return Failed(PlaybackField.RepeatCount, RepeatCount, PlaybackFormError.RepeatCountOutOfRange);
                }

                repeat = new PlaybackRepeat.Times(count);
                break;

            case PlaybackRepeatMode.ForDuration:
                if (Read(DurationMinutes, MaxDurationMinutes) is not { } minutes)
                {
                    return Failed(PlaybackField.DurationMinutes, DurationMinutes, PlaybackFormError.DurationOutOfRange);
                }

                repeat = new PlaybackRepeat.For(TimeSpan.FromMinutes(minutes));
                break;

            default:
                repeat = PlaybackRepeat.Endless;
                break;
        }

        return new PlaybackFormResult(new PlaybackOptions(Speed, repeat), []);
    }

    private static int? Read(string text, int max) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= 1 && value <= max
            ? value
            : null;

    private static PlaybackFormResult Failed(PlaybackField field, string text, PlaybackFormError outOfRange)
    {
        string trimmed = text.Trim();

        // All digits but unusable: too small, too large, or too large even for int.
        PlaybackFormError error = trimmed.Length > 0 && trimmed.All(char.IsAsciiDigit) ? outOfRange : PlaybackFormError.NotAWholeNumber;
        return new PlaybackFormResult(null, [new PlaybackFieldError(field, error)]);
    }
}
