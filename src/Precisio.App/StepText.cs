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
            MouseButtonStep button => Format(button.Action == ButtonAction.Down ? Strings.RowKeyDown : Strings.RowKeyUp,
                Format(Strings.RowHoldMouse, Button(button.Button))),
            ScrollStep scroll => Format(Strings.RowScroll, Direction(scroll.Direction)),
            MoveStep => Strings.StepKindMove,
            KeyStep key => Format(KeyFormat(key.Action), key.Keys),
            HoldForStep hold => Format(Strings.RowHold, Target(hold.Target)),
            TypeTextStep => Strings.StepKindTypeText,
            RepeatStep { Count: { } count } => Format(Plural.Pick(count, Strings.RowRepeatTimesOne, Strings.RowRepeatTimes), Group(count)),
            RepeatStep => Strings.RowRepeatForever,
            HoldWhileStep hold => Format(Strings.RowHoldWhile, Target(hold.Target)),
            _ => row.Step.GetType().Name,
        });
    }

    /// <summary>The keyboard keys or mouse button a row draws instead of an icon.</summary>
    /// <returns><c>null</c> for a row that uses neither.</returns>
    public static HoldTarget? Uses(StepRow row) => row switch
    {
        { IsFolded: true, Run: not null } => null,
        { Step: ClickStep click } => new HeldMouseButton(click.Button, click.At),
        { Step: MouseButtonStep button } => new HeldMouseButton(button.Button, button.At),
        { Step: KeyStep key } => new HeldKeys(key.Keys),
        { Step: HoldForStep hold } => hold.Target,
        { Step: HoldWhileStep hold } => hold.Target,
        _ => null,
    };

    /// <summary>
    /// What a row writes beside its keys or icon, which already show what the step uses: what it does, and the details.
    /// Every row has the same two parts, so the list reads as two columns. How long or how much comes first in the
    /// details, because a narrow card cuts their end. <see cref="Title"/>, <see cref="Subtitle"/>, and
    /// <see cref="Duration(StepRow)"/> stay the sentence screen readers get.
    /// </summary>
    public static (string Action, string? Details) CardText(StepRow row)
    {
        if (row.IsBlockEnd)
        {
            return (row.Step is HoldWhileStep ? ActionOf(Strings.RowEndHold) : Strings.RowEndRepeat, null);
        }

        string? duration = Duration(row);
        if (row is { IsFolded: true, Run: { } run })
        {
            return (Format(Strings.RowMoveTimes, Group(run.Moves)), Joined(duration, Steps(run.Length)));
        }

        // A block holds its button wherever its steps take the cursor, so only fixed coordinates tell something there.
        string? at = Uses(row) is HeldMouseButton mouse && !(mouse.At is null && row.Step is BlockStep) ? Position(mouse.At) : null;
        return row.Step switch
        {
            ClickStep click => (click.Count == 2 ? Strings.RowClickTwice : Strings.RowClickOnce, at),
            MouseButtonStep button => (Capitalize(ActionOf(button.Action == ButtonAction.Down ? Strings.RowKeyDown : Strings.RowKeyUp)), at),
            KeyStep key => (Capitalize(ActionOf(KeyFormat(key.Action))), null),
            HoldForStep => (Capitalize(ActionOf(Strings.RowHold)), Joined(duration, at)),
            HoldWhileStep => (Capitalize(ActionOf(Strings.RowHoldWhile)), Joined(Joined(duration, Subtitle(row)), at)),
            ScrollStep scroll => (ActionOf(Strings.RowScroll), Joined(Ticks(scroll), Position(scroll.At))),
            MoveStep move => (Strings.RowMoveOnce, To(move)),
            TypeTextStep type => (Strings.RowTypeText, Quote(type.Text)),
            RepeatStep => (Title(row), Joined(duration, Subtitle(row))),
            _ => (Title(row), duration),
        };
    }

    /// <summary>A title's format without the place for what it acts on: "Tahan {0} sambil" gives "Tahan sambil".</summary>
    private static string ActionOf(string format) =>
        string.Join(' ', format.Replace("{0}", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string? Joined(string? first, string? second) =>
        first is null ? second : second is null ? first : first + " · " + second;

    private static string Ticks(ScrollStep scroll) =>
        Format(Plural.Pick(scroll.Ticks, Strings.RowTicksOne, Strings.RowTicks), Group(scroll.Ticks));

    private static string To(MoveStep move) => Format(Strings.RowMoveTo, Coordinate(move.To.X), Coordinate(move.To.Y));

    private static string KeyFormat(KeyAction action) => action switch
    {
        KeyAction.Down => Strings.RowKeyDown,
        KeyAction.Up => Strings.RowKeyUp,
        _ => Strings.RowKeyPress,
    };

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
            MouseButtonStep button => Position(button.At),
            HoldForStep { Target: HeldMouseButton mouse } => Position(mouse.At),
            ScrollStep scroll => Ticks(scroll) + " " + Position(scroll.At),
            MoveStep move => To(move),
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
            RepeatStep { Count: null } => null, // Its title already says "terus".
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
        StepKind.Repeat => Strings.StepKindRepeat,
        _ => Strings.StepKindHoldWhile,
    };

    /// <summary>"7 langkah · total 12 dtk", "7 langkah · terus", or "0 langkah".</summary>
    public static string Summary(StepList steps)
    {
        long stepCount = MacroSummary.CountSteps(steps);
        if (stepCount == 0)
        {
            return Steps(0);
        }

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

    public static string Button(MouseButton button) => button switch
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
