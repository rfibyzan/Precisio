using Precisio.Core.Clicking;
using Precisio.Core.Macros.Editing;

namespace Precisio.Core.Windowing;

/// <summary>
/// One field, button or help text of the step panel, in reading order. The controls are created in this order too,
/// so Tab follows it.
/// </summary>
public enum PanelField
{
    HoldTarget,
    RepeatMode,
    Direction,
    Keys,
    MouseButton,
    KeyAction,
    ClickAction,
    Ticks,
    Rounds,
    Duration,
    Unit,
    Position,
    X,
    Y,
    Pick,

    /// <summary>The text to type; it takes both rows.</summary>
    Text,
    DurationHelp,
    KeyHelp,

    /// <summary>One line about a repeat block: its steps, one pass, and the total.</summary>
    Summary,

    /// <summary>What can be done with several selected steps.</summary>
    SelectionHelp,

    /// <summary>Where the settings of a block-end row are.</summary>
    BlockEndHelp,
}

/// <param name="Row">0 or 1.</param>
/// <param name="Left">From the left edge of the panel's content.</param>
public readonly record struct PanelCell(PanelField Field, int Row, int Left, int Width);

/// <summary>
/// Which fields the panel under the step list shows for a step, and where. Every panel is as tall as the others, so
/// selecting another step never moves the list. All values are 96-DPI pixels.
/// </summary>
public static class StepPanelLayout
{
    /// <summary>Between the panel's side margins.</summary>
    public const int Width = 368;

    /// <summary>With the line above the panel and the margin below it.</summary>
    public const int Height = 189;

    public const int HeaderTop = 9;
    public const int HeaderHeight = 32;

    /// <summary>The label of the first row; the next row is <see cref="RowStep"/> lower.</summary>
    public const int LabelTop = 49;
    public const int LabelHeight = 16;
    public const int FieldTop = 69;
    public const int FieldHeight = 36;
    public const int RowStep = 68;

    /// <summary>The height of <see cref="PanelField.Text"/>, down to the end of the second row.</summary>
    public const int TextHeight = RowStep + FieldHeight;

    /// <summary>The button at the right end of <see cref="PanelField.Keys"/> that lists every key.</summary>
    public const int KeyListWidth = 32;

    private const int Half = 178;
    private const int SecondHalf = 190;

    /// <summary>For several selected steps.</summary>
    public static IReadOnlyList<PanelCell> Several { get; } = [new(PanelField.SelectionHelp, 0, 0, Width)];

    public static IReadOnlyList<PanelCell> BlockEnd { get; } = [new(PanelField.BlockEndHelp, 0, 0, Width)];

    public static IReadOnlyList<PanelCell> For(StepForm form)
    {
        ArgumentNullException.ThrowIfNull(form);
        var cells = new List<PanelCell>(8);
        switch (form.Kind)
        {
            case StepKind.Wait:
                AddDuration(cells, 0);
                break;
            case StepKind.Click:
                cells.Add(new(PanelField.MouseButton, 0, 0, 88));
                cells.Add(new(PanelField.ClickAction, 0, 96, 124));
                if (form.HasDuration)
                {
                    cells.Add(new(PanelField.Duration, 0, 228, 64));
                    cells.Add(new(PanelField.Unit, 0, 300, 68));
                }

                AddPosition(cells, form);
                break;
            case StepKind.Scroll:
                cells.Add(new(PanelField.Direction, 0, 0, 260));
                cells.Add(new(PanelField.Ticks, 0, 272, 96));
                AddPosition(cells, form);
                break;
            case StepKind.Move:
                cells.Add(new(PanelField.X, 0, 0, 116));
                cells.Add(new(PanelField.Y, 0, 124, 116));
                cells.Add(new(PanelField.Pick, 0, 248, 120));
                break;
            case StepKind.Key when form.KeyAction is KeyStepAction.Down or KeyStepAction.Up:
                cells.Add(new(PanelField.Keys, 0, 0, Width));
                cells.Add(new(PanelField.KeyAction, 1, 0, Width));
                break;
            case StepKind.Key:
                cells.Add(new(PanelField.Keys, 0, 0, Half));
                cells.Add(new(PanelField.KeyAction, 0, SecondHalf, Half));
                if (form.HasDuration)
                {
                    AddDuration(cells, 1);
                }
                else
                {
                    cells.Add(new(PanelField.KeyHelp, 1, 0, Width));
                }

                break;
            case StepKind.TypeText:
                cells.Add(new(PanelField.Text, 0, 0, Width));
                break;
            case StepKind.Repeat:
                cells.Add(new(PanelField.RepeatMode, 0, 0, 232));
                if (form.Repeat == RepeatMode.Count)
                {
                    cells.Add(new(PanelField.Rounds, 0, 244, 124));
                }

                cells.Add(new(PanelField.Summary, 1, 0, Width));
                break;
            case StepKind.HoldWhile:
                cells.Add(new(PanelField.HoldTarget, 0, 0, Half));
                if (form.Hold == HoldTargetKind.Keys)
                {
                    cells.Add(new(PanelField.Keys, 0, SecondHalf, Half));
                    cells.Add(new(PanelField.KeyHelp, 1, 0, Width));
                }
                else
                {
                    cells.Add(new(PanelField.MouseButton, 0, SecondHalf, Half));
                    AddPosition(cells, form);
                }

                break;
            default:
                throw new ArgumentException($"Unknown step kind {form.Kind}.", nameof(form));
        }

        return cells;
    }

    private static void AddDuration(List<PanelCell> cells, int row)
    {
        cells.Add(new(PanelField.Duration, row, 0, 102));
        cells.Add(new(PanelField.Unit, row, 110, 68));
        cells.Add(new(PanelField.DurationHelp, row, SecondHalf, Half));
    }

    private static void AddPosition(List<PanelCell> cells, StepForm form)
    {
        cells.Add(new(PanelField.Position, 1, 0, 152));
        if (form.Position == PositionMode.Fixed)
        {
            cells.Add(new(PanelField.X, 1, 160, 70));
            cells.Add(new(PanelField.Y, 1, 238, 70));
            cells.Add(new(PanelField.Pick, 1, 316, 52));
        }
    }
}
