using Precisio.Core.Clicking;
using Precisio.Core.Macros.Editing;

namespace Precisio.Core.Windowing;

/// <summary>One row of the editor's settings panel, top to bottom.</summary>
public enum InspectorRow
{
    /// <summary>"LANGKAH n" and the kind name.</summary>
    Header,

    /// <summary>A label above a select or segmented choice.</summary>
    Choice,

    /// <summary>Two choices side by side: mouse button and action.</summary>
    Pair,

    /// <summary>Label, key capture field, help, and "pick from the list".</summary>
    KeyCapture,

    /// <summary>Label and help on the left, a number field (with a unit) on the right.</summary>
    Number,

    /// <summary>X and Y fields and "Pilih di layar".</summary>
    Coordinates,

    /// <summary>Label, a multi-line field, and help.</summary>
    Text,

    /// <summary>One line describing a repeat block.</summary>
    Summary,

    /// <summary>The message of a field that is not valid.</summary>
    Error,

    Separator,

    /// <summary>Duplicate and Delete.</summary>
    Actions,
}

/// <summary>
/// Which rows the settings panel shows for a step, and how tall they are. The panel does not scroll, so every
/// combination must fit in <see cref="Available"/> at the editor's minimum size.
/// </summary>
public static class InspectorLayout
{
    /// <summary>Space between rows, in 96-DPI pixels.</summary>
    public const int Gap = 16;

    /// <summary>Height of the panel at the editor's minimum size, in 96-DPI pixels.</summary>
    public const int Available = 481;

    public static int Height(InspectorRow row) => row switch
    {
        InspectorRow.Header => 42,
        InspectorRow.Choice or InspectorRow.Pair => 60,
        InspectorRow.KeyCapture => 152,
        InspectorRow.Number => 38,
        InspectorRow.Coordinates => 36,
        InspectorRow.Text => 168,
        InspectorRow.Summary => 16,
        InspectorRow.Error => 20,
        InspectorRow.Separator => 1,
        InspectorRow.Actions => 36,
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    /// <param name="timed">Whether the action is a timed hold, which has a duration.</param>
    /// <param name="error">Whether a field shows an error message.</param>
    /// <param name="blockEnd">Whether the selected row is the end of a block, which has no settings.</param>
    public static IReadOnlyList<InspectorRow> Rows(StepKind kind, HoldTargetKind hold, PositionMode position,
        RepeatMode repeat, bool timed, bool error, bool blockEnd)
    {
        var rows = new List<InspectorRow> { InspectorRow.Header };
        if (!blockEnd)
        {
            AddFields(rows, kind, hold, position, repeat, timed);
            if (error)
            {
                rows.Add(InspectorRow.Error);
            }
        }

        rows.Add(InspectorRow.Separator);
        rows.Add(InspectorRow.Actions);
        return rows;
    }

    /// <summary>The panel for several selected steps: what they are, a hint, and Duplicate and Delete.</summary>
    public static IReadOnlyList<InspectorRow> SelectionRows() =>
        [InspectorRow.Header, InspectorRow.Summary, InspectorRow.Separator, InspectorRow.Actions];

    public static int TotalHeight(IReadOnlyList<InspectorRow> rows) =>
        rows.Sum(Height) + (Gap * Math.Max(0, rows.Count - 1));

    private static void AddFields(List<InspectorRow> rows, StepKind kind, HoldTargetKind hold, PositionMode position,
        RepeatMode repeat, bool timed)
    {
        switch (kind)
        {
            case StepKind.Wait:
                rows.Add(InspectorRow.Number);
                break;
            case StepKind.Click:
                rows.Add(InspectorRow.Pair);
                AddPosition(rows, position);
                AddDuration(rows, timed);
                break;
            case StepKind.Scroll:
                rows.Add(InspectorRow.Choice);
                rows.Add(InspectorRow.Number);
                AddPosition(rows, position);
                break;
            case StepKind.Move:
                rows.Add(InspectorRow.Coordinates);
                break;
            case StepKind.Key:
                rows.Add(InspectorRow.KeyCapture);
                rows.Add(InspectorRow.Choice);
                AddDuration(rows, timed);
                break;
            case StepKind.TypeText:
                rows.Add(InspectorRow.Text);
                break;
            case StepKind.Repeat:
                rows.Add(InspectorRow.Choice);
                if (repeat == RepeatMode.Count)
                {
                    rows.Add(InspectorRow.Number);
                }

                rows.Add(InspectorRow.Summary);
                break;
            case StepKind.HoldWhile:
                AddHoldTarget(rows, hold, position);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static void AddHoldTarget(List<InspectorRow> rows, HoldTargetKind hold, PositionMode position)
    {
        rows.Add(InspectorRow.Choice);
        if (hold == HoldTargetKind.Keys)
        {
            rows.Add(InspectorRow.KeyCapture);
            return;
        }

        rows.Add(InspectorRow.Choice);
        AddPosition(rows, position);
    }

    private static void AddDuration(List<InspectorRow> rows, bool timed)
    {
        if (timed)
        {
            rows.Add(InspectorRow.Number);
        }
    }

    private static void AddPosition(List<InspectorRow> rows, PositionMode position)
    {
        rows.Add(InspectorRow.Choice);
        if (position == PositionMode.Fixed)
        {
            rows.Add(InspectorRow.Coordinates);
        }
    }
}
