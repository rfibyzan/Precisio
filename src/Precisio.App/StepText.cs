using System.Globalization;
using Precisio.App.Resources;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Precisio.Core.Settings;

namespace Precisio.App;

/// <summary>What the editor writes for a step: the row's title, subtitle and duration, and the type names.</summary>
internal static class StepText
{
    /// <summary>Longest text a "Ketik teks" subtitle copies; the row cuts it with an ellipsis anyway.</summary>
    private const int TypedTextPreview = 200;

    private static DurationUnits? s_units;

    /// <summary>Drops the units read from <see cref="Strings"/>, after the language changed.</summary>
    public static void ResetUnits() => s_units = null;

    public static DurationUnits Units => s_units ??= new DurationUnits(
        Strings.DurationMs, Strings.DurationSeconds, Strings.DurationMinutes, Strings.DurationHours,
        Strings.DecimalSeparator[0], Strings.GroupSeparator[0]);

    public static string Title(StepRow row)
    {
        if (row.IsBlockEnd)
        {
            return row.Step is HoldWhileStep hold
                ? Format(Strings.RowEndHold, Target(hold.Target))
                : Strings.RowEndRepeat;
        }

        if (row is { IsFolded: true, Run: { } run })
        {
            return Format(Strings.RowMoveRun, Group(run.Moves));
        }

        return Capitalize(row.Step switch
        {
            WaitStep => Strings.StepKindWait,
            ClickStep click => Format(Strings.RowClick, Button(click.Button)),
            MouseButtonStep button => Format(Strings.RowClick, Button(button.Button)),
            ScrollStep scroll => Format(Strings.RowScroll, Direction(scroll.Direction)),
            MoveStep => Strings.StepKindMove,
            KeyStep key => Format(Strings.RowKey, key.Keys),
            HoldForStep hold => Format(Strings.RowHold, Target(hold.Target)),
            TypeTextStep => Strings.StepKindTypeText,
            RepeatStep { Count: { } count } => Format(Plural.Pick(count, Strings.RowRepeatTimesOne, Strings.RowRepeatTimes), Group(count)),
            RepeatStep => Strings.RowRepeatForever,
            HoldWhileStep hold => Format(Strings.RowHoldWhile, Target(hold.Target)),
            _ => row.Step.GetType().Name,
        });
    }

    /// <summary>
    /// The title of a row that names keyboard keys, split around them so the row can draw the keys as keycaps:
    /// "Tombol", Ctrl S, "" for "Tombol Ctrl+S". <see cref="Title"/> stays the text screen readers get.
    /// </summary>
    /// <returns><c>null</c> for a row without keys in its title.</returns>
    public static (string Before, IReadOnlyList<Key> Keys, string After)? TitleKeys(StepRow row)
    {
        (string Format, KeyChord Keys)? parts = row switch
        {
            { IsBlockEnd: true, Step: HoldWhileStep { Target: HeldKeys held } } => (Strings.RowEndHold, held.Keys),
            { IsBlockEnd: true } or { IsFolded: true, Run: not null } => null,
            { Step: KeyStep key } => (Strings.RowKey, key.Keys),
            { Step: HoldForStep { Target: HeldKeys held } } => (Strings.RowHold, held.Keys),
            { Step: HoldWhileStep { Target: HeldKeys held } } => (Strings.RowHoldWhile, held.Keys),
            _ => null,
        };

        if (parts is not { } found)
        {
            return null;
        }

        int at = found.Format.IndexOf("{0}", StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        string before = found.Format[..at].TrimEnd();
        return (row.IsBlockEnd ? before : Capitalize(before), found.Keys.Keys, found.Format[(at + 3)..].TrimStart());
    }

    /// <summary>
    /// Upper-cases the first letter. English puts the mouse button first ("Left click"), and the button's name is
    /// lower case because it also goes inside sentences ("Hold left click").
    /// </summary>
    public static string Capitalize(string text) =>
        text.Length == 0 || char.IsUpper(text[0]) ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <returns>The second line, or <c>null</c> for a one-line row.</returns>
    public static string? Subtitle(StepRow row)
    {
        if (row.IsBlockEnd)
        {
            return null;
        }

        if (row is { IsFolded: true, Run: { } run })
        {
            return Steps(run.Length);
        }

        return row.Step switch
        {
            ClickStep click => (click.Count == 2 ? Strings.RowTwice : Strings.RowOnce) + " " + Position(click.At),
            MouseButtonStep button => (button.Action == ButtonAction.Down ? Strings.RowButtonDown : Strings.RowButtonUp)
                + " " + Position(button.At),
            ScrollStep scroll => Format(Plural.Pick(scroll.Ticks, Strings.RowTicksOne, Strings.RowTicks), Group(scroll.Ticks))
                + " " + Position(scroll.At),
            MoveStep move => Format(Strings.RowMoveTo, Coordinate(move.To.X), Coordinate(move.To.Y)),
            KeyStep key => key.Action switch
            {
                KeyAction.Down => Strings.RowKeyDown,
                KeyAction.Up => Strings.RowKeyUp,
                _ => Strings.RowKeyPress,
            },
            HoldForStep hold => Format(Strings.RowHoldFor, Duration(hold.DurationUs)),
            TypeTextStep type => Quote(type.Text),
            BlockStep block => Steps(MacroSummary.CountSteps(block.Steps)),
            _ => null,
        };
    }

    /// <returns>The time the step takes, or <c>null</c> where the row shows none.</returns>
    public static string? Duration(StepRow row)
    {
        if (row.IsBlockEnd)
        {
            return null;
        }

        if (row is { IsFolded: true, Run: { } run })
        {
            return run.DurationUs > 0 ? Duration(run.DurationUs) : null;
        }

        return row.Step switch
        {
            WaitStep wait => Duration(wait.DurationUs),
            HoldForStep hold => Duration(hold.DurationUs),
            BlockStep block => MacroAnalyzer.TotalDurationUs(StepList.Of(block)) switch
            {
                null => Strings.RowForever,
                0 => null,
                { } total => Duration(total),
            },
            _ => null,
        };
    }

    public static string KindName(StepKind kind) => kind switch
    {
        StepKind.Click => Strings.StepKindClick,
        StepKind.Scroll => Strings.StepKindScroll,
        StepKind.Move => Strings.StepKindMove,
        StepKind.Key => Strings.StepKindKey,
        StepKind.TypeText => Strings.StepKindTypeText,
        StepKind.Wait => Strings.StepKindWait,
        StepKind.HoldFor => Strings.StepKindHoldFor,
        StepKind.Repeat => Strings.StepKindRepeat,
        _ => Strings.StepKindHoldWhile,
    };

    /// <summary>"7 langkah · total 12 dtk", or "7 langkah · terus".</summary>
    public static string Summary(StepList steps)
    {
        long stepCount = MacroSummary.CountSteps(steps);
        string count = Group(stepCount);
        return MacroAnalyzer.TotalDurationUs(steps) is { } total
            ? Format(Plural.Pick(stepCount, Strings.EditorSummaryOne, Strings.EditorSummary), count, Duration(total))
            : Format(Plural.Pick(stepCount, Strings.EditorSummaryForeverOne, Strings.EditorSummaryForever), count);
    }

    /// <summary>"7 langkah", "1 step".</summary>
    private static string Steps(long count) => Format(Plural.Pick(count, Strings.RowStepCountOne, Strings.RowStepCount), Group(count));

    public static string Duration(long microseconds) => MacroSummary.FormatDuration(microseconds, Units);

    /// <summary>Groups thousands with the language's separator (formatting is culture-invariant in this build).</summary>
    public static string Group(long value) =>
        value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', Units.GroupSeparator);

    public static string Target(HoldTarget target) => target switch
    {
        HeldKeys keys => keys.Keys.ToString(),
        HeldMouseButton mouse => Format(Strings.RowHoldMouse, Button(mouse.Button)),
        _ => target.GetType().Name,
    };

    private static string Button(MouseButton button) => button switch
    {
        MouseButton.Right => Strings.RowButtonRight,
        MouseButton.Middle => Strings.RowButtonMiddle,
        MouseButton.X1 => Strings.RowButtonX1,
        MouseButton.X2 => Strings.RowButtonX2,
        _ => Strings.RowButtonLeft,
    };

    private static string Direction(ScrollDirection direction) => direction switch
    {
        ScrollDirection.Up => Strings.RowScrollUp,
        ScrollDirection.Left => Strings.RowScrollLeft,
        ScrollDirection.Right => Strings.RowScrollRight,
        _ => Strings.RowScrollDown,
    };

    private static string Position(ScreenPoint? at) =>
        at is { } point ? Format(Strings.RowAt, Coordinate(point.X), Coordinate(point.Y)) : Strings.RowAtCursor;

    /// <summary>Screen coordinates are pixel positions, not quantities: no thousands separator.</summary>
    private static string Coordinate(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string text)
    {
        string preview = text.Length > TypedTextPreview ? text[..TypedTextPreview] : text;
        var chars = preview.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (char.IsControl(chars[i]))
            {
                chars[i] = ' ';
            }
        }

        return "“" + new string(chars) + "”";
    }

    private static string Format(string format, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, format, args);
}
