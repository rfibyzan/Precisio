using System.Globalization;
using Precisio.Core.Clicking;
using Precisio.Core.Input;

namespace Precisio.Core.Macros.Editing;

/// <summary>The "Aksi" choice of the click panel: a click, or a button going down or up on its own.</summary>
public enum ClickAction
{
    Single,
    Double,
    Down,
    Up,
}

public enum HoldTargetKind
{
    Keys,
    MouseButton,
}

public enum StepField
{
    Duration,
    Ticks,
    X,
    Y,
    Text,
    RepeatCount,
}

public enum StepFormError
{
    NotANumber,
    WrongDecimalSeparator,
    DurationTooLong,
    DurationTooShort,
    NotAWholeNumber,
    TicksOutOfRange,
    RepeatCountOutOfRange,
    TextEmpty,
    TextTooLong,
}

public readonly record struct StepFieldError(StepField Field, StepFormError Error);

/// <param name="Step">The step the fields describe, or <c>null</c> when <paramref name="Errors"/> is not empty.</param>
public sealed record StepFormResult(MacroStep? Step, IReadOnlyList<StepFieldError> Errors);

/// <summary>
/// What the settings panel shows for one step: text fields as typed and choices as enums.
/// <see cref="From"/> fills it from a step and <see cref="Read"/> turns it back into one, so
/// a step that is only looked at comes back unchanged.
/// </summary>
public sealed record StepForm
{
    public StepKind Kind { get; init; }

    public char DecimalSeparator { get; init; } = ',';

    public string Duration { get; init; } = "1";

    public DurationUnit Unit { get; init; } = DurationUnit.Seconds;

    public MouseButton Button { get; init; } = MouseButton.Left;

    public ClickAction ClickAction { get; init; } = ClickAction.Single;

    public ScrollDirection Direction { get; init; } = ScrollDirection.Down;

    public string Ticks { get; init; } = "3";

    public PositionMode Position { get; init; } = PositionMode.Cursor;

    public string X { get; init; } = "";

    public string Y { get; init; } = "";

    public KeyChord Keys { get; init; } = KeyChord.Of(Input.Keys.Shift);

    public KeyAction KeyAction { get; init; } = KeyAction.Press;

    public HoldTargetKind Hold { get; init; } = HoldTargetKind.Keys;

    public string Text { get; init; } = "";

    public RepeatMode Repeat { get; init; } = RepeatMode.Count;

    public string RepeatCount { get; init; } = "5";

    public static StepForm From(MacroStep step, char decimalSeparator)
    {
        var form = new StepForm { Kind = StepDefaults.KindOf(step), DecimalSeparator = decimalSeparator };
        return step switch
        {
            WaitStep wait => form.WithDuration(wait.DurationUs),
            ClickStep click => form.WithPosition(click.At) with
            {
                Button = click.Button,
                ClickAction = click.Count == 2 ? ClickAction.Double : ClickAction.Single,
            },
            MouseButtonStep button => form.WithPosition(button.At) with
            {
                Button = button.Button,
                ClickAction = button.Action == ButtonAction.Down ? ClickAction.Down : ClickAction.Up,
            },
            ScrollStep scroll => form.WithPosition(scroll.At) with
            {
                Direction = scroll.Direction,
                Ticks = Whole(scroll.Ticks),
            },
            MoveStep move => form with { Position = PositionMode.Fixed, X = Whole(move.To.X), Y = Whole(move.To.Y) },
            KeyStep key => form with { Keys = key.Keys, KeyAction = key.Action },
            HoldForStep holdFor => form.WithTarget(holdFor.Target).WithDuration(holdFor.DurationUs),
            TypeTextStep type => form with { Text = type.Text },
            RepeatStep repeat => form with
            {
                Repeat = repeat.Count is null ? RepeatMode.UntilStopped : RepeatMode.Count,
                RepeatCount = repeat.Count is { } count ? Whole(count) : "5",
            },
            HoldWhileStep holdWhile => form.WithTarget(holdWhile.Target),
            _ => throw new ArgumentException($"Unknown step type {step.GetType().Name}.", nameof(step)),
        };
    }

    /// <summary>Reads the fields this step kind uses; a block keeps the children of <paramref name="current"/>.</summary>
    public StepFormResult Read(MacroStep current)
    {
        if (StepDefaults.KindOf(current) != Kind)
        {
            throw new ArgumentException($"The form is for a {Kind} step, not {current.GetType().Name}.", nameof(current));
        }

        var errors = new List<StepFieldError>();
        MacroStep? step = Kind switch
        {
            StepKind.Wait => ReadDuration(0, errors) is { } wait ? new WaitStep(wait) : null,
            StepKind.Click => ReadClick(errors),
            StepKind.Scroll => ReadScroll(errors),
            StepKind.Move => ReadPoint(errors) is { } to ? new MoveStep(to) : null,
            StepKind.Key => new KeyStep(Keys, KeyAction),
            StepKind.HoldFor => ReadHoldFor(errors),
            StepKind.TypeText => ReadText(errors) is { } text ? new TypeTextStep(text) : null,
            StepKind.Repeat => ReadRepeat(((BlockStep)current).Steps, errors),
            StepKind.HoldWhile => ReadTarget(errors) is { } target ? new HoldWhileStep(target, ((BlockStep)current).Steps) : null,
            _ => throw new InvalidOperationException($"Unknown step kind {Kind}."),
        };

        return errors.Count == 0 ? new StepFormResult(step, errors) : new StepFormResult(null, errors);
    }

    /// <summary>Switches to a fixed position; empty coordinates start at <paramref name="cursor"/> so the step stays valid.</summary>
    public StepForm WithFixedPosition(ScreenPoint cursor) => this with
    {
        Position = PositionMode.Fixed,
        X = X.Length == 0 ? Whole(cursor.X) : X,
        Y = Y.Length == 0 ? Whole(cursor.Y) : Y,
    };

    /// <summary>Switches what a hold holds: the left button at the cursor, or Shift, like a new step.</summary>
    public StepForm WithHold(HoldTargetKind hold)
    {
        if (hold == Hold)
        {
            return this;
        }

        return hold == HoldTargetKind.MouseButton
            ? this with { Hold = hold, Button = MouseButton.Left, Position = PositionMode.Cursor, X = "", Y = "" }
            : this with { Hold = hold, Keys = KeyChord.Of(Input.Keys.Shift) };
    }

    private StepForm WithDuration(long microseconds)
    {
        var (number, unit) = DurationText.Format(microseconds, DecimalSeparator);
        return this with { Duration = number, Unit = unit };
    }

    private StepForm WithPosition(ScreenPoint? at) => at is { } point
        ? this with { Position = PositionMode.Fixed, X = Whole(point.X), Y = Whole(point.Y) }
        : this with { Position = PositionMode.Cursor, X = "", Y = "" };

    private StepForm WithTarget(HoldTarget target) => target switch
    {
        HeldKeys keys => this with { Hold = HoldTargetKind.Keys, Keys = keys.Keys },
        HeldMouseButton mouse => WithPosition(mouse.At) with { Hold = HoldTargetKind.MouseButton, Button = mouse.Button },
        _ => throw new ArgumentException($"Unknown hold target {target.GetType().Name}.", nameof(target)),
    };

    private long? ReadDuration(long minimum, List<StepFieldError> errors)
    {
        var error = DurationText.TryParse(Duration, Unit, DecimalSeparator, out var microseconds) switch
        {
            DurationParseError.None when microseconds < minimum => StepFormError.DurationTooShort,
            DurationParseError.None when microseconds > MacroStep.MaxDurationUs => StepFormError.DurationTooLong,
            DurationParseError.None => (StepFormError?)null,
            DurationParseError.WrongDecimalSeparator => StepFormError.WrongDecimalSeparator,
            DurationParseError.TooLarge => StepFormError.DurationTooLong,
            _ => StepFormError.NotANumber,
        };

        if (error is { } e)
        {
            errors.Add(new StepFieldError(StepField.Duration, e));
            return null;
        }

        return microseconds;
    }

    private MacroStep? ReadClick(List<StepFieldError> errors)
    {
        if (!ReadPosition(errors, out var at))
        {
            return null;
        }

        return ClickAction switch
        {
            ClickAction.Single => new ClickStep(Button, 1, at),
            ClickAction.Double => new ClickStep(Button, 2, at),
            ClickAction.Down => new MouseButtonStep(Button, ButtonAction.Down, at),
            ClickAction.Up => new MouseButtonStep(Button, ButtonAction.Up, at),
            _ => throw new InvalidOperationException($"Unknown click action {ClickAction}."),
        };
    }

    private MacroStep? ReadScroll(List<StepFieldError> errors)
    {
        int? ticks = ReadCount(Ticks, StepField.Ticks, 1, ScrollStep.MaxTicks, StepFormError.TicksOutOfRange, errors);
        var positioned = ReadPosition(errors, out var at);
        return ticks is { } t && positioned ? new ScrollStep(Direction, t, at) : null;
    }

    private MacroStep? ReadHoldFor(List<StepFieldError> errors)
    {
        var target = ReadTarget(errors);
        var duration = ReadDuration(HoldForStep.MinimumDurationUs, errors);
        return target is not null && duration is { } d ? new HoldForStep(target, d) : null;
    }

    private HoldTarget? ReadTarget(List<StepFieldError> errors)
    {
        if (Hold == HoldTargetKind.Keys)
        {
            return new HeldKeys(Keys);
        }

        return ReadPosition(errors, out var at) ? new HeldMouseButton(Button, at) : null;
    }

    private string? ReadText(List<StepFieldError> errors)
    {
        StepFormError? error = Text.Length switch
        {
            0 => StepFormError.TextEmpty,
            > TypeTextStep.MaxLength => StepFormError.TextTooLong,
            _ => null,
        };

        if (error is { } e)
        {
            errors.Add(new StepFieldError(StepField.Text, e));
            return null;
        }

        return Text;
    }

    private MacroStep? ReadRepeat(StepList children, List<StepFieldError> errors)
    {
        if (Repeat == RepeatMode.UntilStopped)
        {
            return new RepeatStep(null, children);
        }

        int? count = ReadCount(RepeatCount, StepField.RepeatCount, 1, RepeatStep.MaxCount, StepFormError.RepeatCountOutOfRange, errors);
        return count is { } c ? new RepeatStep(c, children) : null;
    }

    private bool ReadPosition(List<StepFieldError> errors, out ScreenPoint? at)
    {
        at = null;
        if (Position == PositionMode.Cursor)
        {
            return true;
        }

        at = ReadPoint(errors);
        return at is not null;
    }

    private ScreenPoint? ReadPoint(List<StepFieldError> errors)
    {
        int? x = ReadCoordinate(X, StepField.X, errors);
        int? y = ReadCoordinate(Y, StepField.Y, errors);
        return x is { } px && y is { } py ? new ScreenPoint(px, py) : null;
    }

    private static int? ReadCoordinate(string text, StepField field, List<StepFieldError> errors)
    {
        if (int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
        {
            return value;
        }

        errors.Add(new StepFieldError(field, StepFormError.NotAWholeNumber));
        return null;
    }

    private static int? ReadCount(string text, StepField field, int minimum, int maximum, StepFormError outOfRange, List<StepFieldError> errors)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value))
        {
            errors.Add(new StepFieldError(field, StepFormError.NotAWholeNumber));
            return null;
        }

        if (value < minimum || value > maximum)
        {
            errors.Add(new StepFieldError(field, outOfRange));
            return null;
        }

        return value;
    }

    private static string Whole(int value) => value.ToString(CultureInfo.InvariantCulture);
}
