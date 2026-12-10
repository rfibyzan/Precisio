using System.Globalization;
using Precisio.Core.Input;

namespace Precisio.Core.Clicking;

public enum RepeatMode
{
    UntilStopped,
    Count,
}

public enum PositionMode
{
    Cursor,
    Fixed,
}

public enum AutoClickerField
{
    Hours,
    Minutes,
    Seconds,
    Milliseconds,
    IntervalJitter,
    RepeatCount,
    X,
    Y,
    PositionJitter,
}

public enum FormError
{
    NotAWholeNumber,
    IntervalTooShort,
    IntervalTooLong,
    JitterTooLarge,
    RepeatCountTooSmall,
}

public readonly record struct FieldError(AutoClickerField Field, FormError Error);

public sealed record AutoClickerFormResult(AutoClickerSettings? Settings, IReadOnlyList<FieldError> Errors);

/// <summary>The auto clicker settings as the user typed them.</summary>
public sealed record AutoClickerForm
{
    public string Hours { get; init; } = "0";

    public string Minutes { get; init; } = "0";

    public string Seconds { get; init; } = "0";

    public string Milliseconds { get; init; } = "100";

    public string IntervalJitter { get; init; } = "0";

    public MouseButton Button { get; init; } = MouseButton.Left;

    public ClickType ClickType { get; init; } = ClickType.Single;

    public RepeatMode RepeatMode { get; init; } = RepeatMode.UntilStopped;

    public string RepeatCount { get; init; } = "10";

    public PositionMode PositionMode { get; init; } = PositionMode.Cursor;

    public string X { get; init; } = "0";

    public string Y { get; init; } = "0";

    public string PositionJitter { get; init; } = "0";

    public static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// Turns the typed values into settings, or lists every field that is wrong, in form order.
    /// Fields the chosen modes do not use are not checked.
    /// </summary>
    public AutoClickerFormResult Parse()
    {
        var errors = new List<FieldError>();

        int? hours = ReadCount(Hours, AutoClickerField.Hours, errors, blankIsZero: true);
        int? minutes = ReadCount(Minutes, AutoClickerField.Minutes, errors, blankIsZero: true);
        int? seconds = ReadCount(Seconds, AutoClickerField.Seconds, errors, blankIsZero: true);
        int? milliseconds = ReadCount(Milliseconds, AutoClickerField.Milliseconds, errors, blankIsZero: true);
        int? jitter = ReadCount(IntervalJitter, AutoClickerField.IntervalJitter, errors, blankIsZero: true);

        TimeSpan? interval = null;
        if (hours is { } h && minutes is { } m && seconds is { } s && milliseconds is { } ms)
        {
            // Whole milliseconds in a long: four int parts cannot overflow it.
            long total = h * 3_600_000L + m * 60_000L + s * 1_000L + ms;
            if (total < (long)AutoClickerSettings.MinimumInterval.TotalMilliseconds)
            {
                errors.Add(new FieldError(AutoClickerField.Milliseconds, FormError.IntervalTooShort));
            }
            else if (total > (long)MaximumInterval.TotalMilliseconds)
            {
                errors.Add(new FieldError(AutoClickerField.Hours, FormError.IntervalTooLong));
            }
            else
            {
                interval = TimeSpan.FromMilliseconds(total);
            }
        }

        if (interval is { } i && jitter is { } j && TimeSpan.FromMilliseconds(j) * 2 >= i)
        {
            errors.Add(new FieldError(AutoClickerField.IntervalJitter, FormError.JitterTooLarge));
        }

        int? repeatCount = null;
        if (RepeatMode == RepeatMode.Count)
        {
            repeatCount = ReadCount(RepeatCount, AutoClickerField.RepeatCount, errors, blankIsZero: false);
            if (repeatCount is < 1)
            {
                errors.Add(new FieldError(AutoClickerField.RepeatCount, FormError.RepeatCountTooSmall));
            }
        }

        ScreenPoint? position = null;
        int positionJitter = 0;
        if (PositionMode == PositionMode.Fixed)
        {
            int? x = ReadCoordinate(X, AutoClickerField.X, errors);
            int? y = ReadCoordinate(Y, AutoClickerField.Y, errors);
            positionJitter = ReadCount(PositionJitter, AutoClickerField.PositionJitter, errors, blankIsZero: true) ?? 0;
            if (x is { } px && y is { } py)
            {
                position = new ScreenPoint(px, py);
            }
        }

        if (errors.Count > 0)
        {
            return new AutoClickerFormResult(null, errors);
        }

        var settings = new AutoClickerSettings
        {
            Interval = interval!.Value,
            IntervalJitter = TimeSpan.FromMilliseconds(jitter!.Value),
            Button = Button,
            ClickType = ClickType,
            RepeatCount = repeatCount,
            FixedPosition = position,
            PositionJitter = positionJitter,
        };
        return new AutoClickerFormResult(settings, errors);
    }

    /// <summary>A non-negative whole number: digits only, no sign, separators or decimals.</summary>
    private static int? ReadCount(string text, AutoClickerField field, List<FieldError> errors, bool blankIsZero)
    {
        string trimmed = text.Trim();
        if (trimmed.Length == 0 && blankIsZero)
        {
            return 0;
        }

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
        {
            return value;
        }

        errors.Add(new FieldError(field, FormError.NotAWholeNumber));
        return null;
    }

    /// <summary>A whole number that may be negative: monitors left of or above the primary have negative coordinates.</summary>
    private static int? ReadCoordinate(string text, AutoClickerField field, List<FieldError> errors)
    {
        if (int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
        {
            return value;
        }

        errors.Add(new FieldError(field, FormError.NotAWholeNumber));
        return null;
    }
}
