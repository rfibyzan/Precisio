using System.Globalization;

namespace Precisio.Core.Macros.Editing;

public enum DurationUnit
{
    Milliseconds,
    Seconds,
    Minutes,
}

public enum DurationParseError
{
    None,
    NotANumber,
    WrongDecimalSeparator,
    TooLarge,
}

/// <summary>
/// Turns a duration in microseconds into a number plus a unit for the duration field, and back.
/// The unit shown is the largest one that keeps the number whole; otherwise milliseconds with
/// up to three decimals, so a recorded wait never loses precision just by being shown.
/// </summary>
public static class DurationText
{
    private const long PerMillisecond = 1_000;
    private const long PerSecond = 1_000_000;
    private const long PerMinute = 60_000_000;

    public static (string Number, DurationUnit Unit) Format(long microseconds, char decimalSeparator)
    {
        if (microseconds != 0 && microseconds % PerMinute == 0)
        {
            return (Whole(microseconds / PerMinute), DurationUnit.Minutes);
        }

        if (microseconds != 0 && microseconds % PerSecond == 0)
        {
            return (Whole(microseconds / PerSecond), DurationUnit.Seconds);
        }

        if (microseconds % PerMillisecond == 0)
        {
            return (Whole(microseconds / PerMillisecond), DurationUnit.Milliseconds);
        }

        var milliseconds = microseconds / (decimal)PerMillisecond;
        var text = milliseconds.ToString("0.###", CultureInfo.InvariantCulture);
        return (text.Replace('.', decimalSeparator), DurationUnit.Milliseconds);
    }

    public static DurationParseError TryParse(string number, DurationUnit unit, char decimalSeparator, out long microseconds)
    {
        microseconds = 0;
        var text = number.Trim();
        foreach (var character in text)
        {
            if (character is '.' or ',' && character != decimalSeparator)
            {
                return DurationParseError.WrongDecimalSeparator;
            }
        }

        var format = new NumberFormatInfo { NumberDecimalSeparator = decimalSeparator.ToString() };

        try
        {
            var value = decimal.Parse(text, NumberStyles.AllowDecimalPoint, format);
            var scaled = Math.Round(value * Factor(unit), MidpointRounding.AwayFromZero);
            if (scaled > long.MaxValue)
            {
                return DurationParseError.TooLarge;
            }

            microseconds = (long)scaled;
            return DurationParseError.None;
        }
        catch (FormatException)
        {
            return DurationParseError.NotANumber;
        }
        catch (OverflowException)
        {
            return DurationParseError.TooLarge;
        }
    }

    private static long Factor(DurationUnit unit) => unit switch
    {
        DurationUnit.Milliseconds => PerMillisecond,
        DurationUnit.Seconds => PerSecond,
        DurationUnit.Minutes => PerMinute,
        _ => throw new ArgumentOutOfRangeException(nameof(unit)),
    };

    private static string Whole(long value) => value.ToString(CultureInfo.InvariantCulture);
}
