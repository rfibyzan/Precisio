using System.Globalization;

namespace Precisio.Core.Macros;

/// <summary>What the Macro tab and the editor say about a macro at a glance.</summary>
public static class MacroSummary
{
    /// <summary>Every step in the tree, blocks included, as the editor numbers its rows.</summary>
    public static int CountSteps(StepList steps)
    {
        int count = 0;
        foreach (MacroStep step in steps)
        {
            count++;
            if (step is BlockStep block)
            {
                count += CountSteps(block.Steps);
            }
        }

        return count;
    }

    /// <summary>The 1-based row number of the step at <paramref name="path"/>: a block, then its steps, in order.</summary>
    /// <exception cref="ArgumentException">The path is empty or leads to no step.</exception>
    public static int DisplayNumber(StepList steps, StepPath path)
    {
        if (path.Indices.IsEmpty)
        {
            throw new ArgumentException("The path names no step.", nameof(path));
        }

        int number = 0;
        StepList level = steps;
        for (int depth = 0; depth < path.Indices.Length; depth++)
        {
            int index = path.Indices[depth];
            if (index < 0 || index >= level.Count)
            {
                throw new ArgumentException($"No step at {path}.", nameof(path));
            }

            for (int i = 0; i < index; i++)
            {
                number += 1 + (level[i] is BlockStep earlier ? CountSteps(earlier.Steps) : 0);
            }

            number++;
            if (depth < path.Indices.Length - 1)
            {
                level = level[index] is BlockStep block
                    ? block.Steps
                    : throw new ArgumentException($"No step at {path}.", nameof(path));
            }
        }

        return number;
    }

    /// <summary>
    /// A step's duration as people read it: "200 ms", "1,5 dtk", "2 mnt 5 dtk", "1 jam 30 mnt". Each unit rounds half
    /// away from zero at its own precision (0,1 ms, 0,1 s, 1 s, 1 min); a value that rounds up to the next unit uses it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="microseconds"/> is negative.</exception>
    public static string FormatDuration(long microseconds, DurationUnits units)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(microseconds);
        ArgumentNullException.ThrowIfNull(units);

        // Only division, remainder and +1: nothing here can overflow, even at long.MaxValue.
        long tenthsOfMs = Round(microseconds, 100);
        if (tenthsOfMs < 10_000)
        {
            return Tenths(tenthsOfMs, units) + " " + units.Milliseconds;
        }

        long tenthsOfSeconds = Round(microseconds, 100_000);
        if (tenthsOfSeconds < 600)
        {
            return Tenths(tenthsOfSeconds, units) + " " + units.Seconds;
        }

        long seconds = Round(microseconds, 1_000_000);
        if (seconds < 3600)
        {
            return Pair(seconds / 60, units.Minutes, seconds % 60, units.Seconds, units);
        }

        long minutes = Round(microseconds, 60_000_000);
        return Pair(minutes / 60, units.Hours, minutes % 60, units.Minutes, units);
    }

    private static long Round(long value, long unit) => value / unit + (value % unit >= (unit + 1) / 2 ? 1 : 0);

    private static string Tenths(long tenths, DurationUnits units) => tenths % 10 == 0
        ? Group(tenths / 10, units)
        : Group(tenths / 10, units) + units.DecimalSeparator + (tenths % 10).ToString(CultureInfo.InvariantCulture);

    private static string Pair(long major, string majorUnit, long minor, string minorUnit, DurationUnits units) => minor == 0
        ? $"{Group(major, units)} {majorUnit}"
        : $"{Group(major, units)} {majorUnit} {minor.ToString(CultureInfo.InvariantCulture)} {minorUnit}";

    private static string Group(long value, DurationUnits units) =>
        value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', units.GroupSeparator);

    /// <summary>"mm:ss", or "h:mm:ss" from one hour, rounded up to whole seconds.</summary>
    public static string FormatClock(long microseconds)
    {
        long seconds = microseconds / 1_000_000 + (microseconds % 1_000_000 > 0 ? 1 : 0);
        long hours = seconds / 3600;
        long minutes = seconds / 60 % 60;
        long rest = seconds % 60;
        return hours > 0 ? $"{hours}:{minutes:00}:{rest:00}" : $"{minutes:00}:{rest:00}";
    }
}

/// <summary>The words and separators <see cref="MacroSummary.FormatDuration"/> uses, from the UI language.</summary>
public sealed record DurationUnits(string Milliseconds, string Seconds, string Minutes, string Hours,
    char DecimalSeparator, char GroupSeparator);
