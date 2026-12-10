using Precisio.Core.Input;

namespace Precisio.Core.Macros;

public enum KeyAction
{
    /// <summary>Down then up, as one quick press.</summary>
    Press,
    Down,
    Up,
}

public enum ButtonAction
{
    Down,
    Up,
}

public enum ScrollDirection
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>One step of a macro. Durations are whole microseconds. Constructors reject invalid values.</summary>
public abstract record MacroStep
{
    /// <summary>Longest Wait or hold: one day, like the auto clicker's longest interval.</summary>
    public const long MaxDurationUs = 86_400_000_000;
}

/// <summary>A step that contains other steps.</summary>
public abstract record BlockStep(StepList Steps) : MacroStep;

/// <summary>Lets time pass. The only step besides <see cref="HoldForStep"/> that takes time.</summary>
public sealed record WaitStep(long DurationUs) : MacroStep
{
    public long DurationUs { get; } =
        DurationUs is >= 0 and <= MaxDurationUs ? DurationUs : throw new ArgumentOutOfRangeException(nameof(DurationUs));
}

/// <param name="Count">1 for a single click, 2 for a double click.</param>
/// <param name="At">Where to click, or <c>null</c> for wherever the cursor is.</param>
public sealed record ClickStep(MouseButton Button, int Count, ScreenPoint? At) : MacroStep
{
    public MouseButton Button { get; } = Validate.Button(Button);

    public int Count { get; } = Count is 1 or 2 ? Count : throw new ArgumentOutOfRangeException(nameof(Count));
}

/// <summary>A mouse button going down or up on its own, as recordings and manual hold/release produce.</summary>
public sealed record MouseButtonStep(MouseButton Button, ButtonAction Action, ScreenPoint? At) : MacroStep
{
    public MouseButton Button { get; } = Validate.Button(Button);

    public ButtonAction Action { get; } = Enum.IsDefined(Action) ? Action : throw new ArgumentOutOfRangeException(nameof(Action));
}

/// <param name="Ticks">Wheel notches, 1 to 100; one notch is <c>WHEEL_DELTA</c> (120).</param>
public sealed record ScrollStep(ScrollDirection Direction, int Ticks, ScreenPoint? At) : MacroStep
{
    public const int MaxTicks = 100;

    public ScrollDirection Direction { get; } =
        Enum.IsDefined(Direction) ? Direction : throw new ArgumentOutOfRangeException(nameof(Direction));

    public int Ticks { get; } = Ticks is >= 1 and <= MaxTicks ? Ticks : throw new ArgumentOutOfRangeException(nameof(Ticks));
}

public sealed record MoveStep(ScreenPoint To) : MacroStep;

public sealed record KeyStep(KeyChord Keys, KeyAction Action) : MacroStep
{
    public KeyChord Keys { get; } = Keys ?? throw new ArgumentNullException(nameof(Keys));

    public KeyAction Action { get; } = Enum.IsDefined(Action) ? Action : throw new ArgumentOutOfRangeException(nameof(Action));
}

/// <summary>Holds keys or a mouse button for a time, then releases it.</summary>
public sealed record HoldForStep(HoldTarget Target, long DurationUs) : MacroStep
{
    public const long MinimumDurationUs = 1000;

    public HoldTarget Target { get; } = Target ?? throw new ArgumentNullException(nameof(Target));

    public long DurationUs { get; } =
        DurationUs is >= MinimumDurationUs and <= MaxDurationUs ? DurationUs : throw new ArgumentOutOfRangeException(nameof(DurationUs));
}

/// <summary>Types text as Unicode characters, independent of the keyboard layout.</summary>
public sealed record TypeTextStep(string Text) : MacroStep
{
    public const int MaxLength = 10_000;

    public string Text { get; } = Text is { Length: > 0 and <= MaxLength }
        ? Text
        : throw new ArgumentException($"Text must be 1 to {MaxLength} characters.", nameof(Text));
}

/// <param name="Count">How many times to run <see cref="BlockStep.Steps"/>, or <c>null</c> to run until stopped.</param>
public sealed record RepeatStep(int? Count, StepList Steps) : BlockStep(Steps)
{
    public const int MaxCount = 1_000_000;

    public int? Count { get; } = Count is null or (>= 1 and <= MaxCount)
        ? Count
        : throw new ArgumentOutOfRangeException(nameof(Count));
}

/// <summary>Holds keys or a mouse button while its steps run, and releases it afterwards.</summary>
public sealed record HoldWhileStep(HoldTarget Target, StepList Steps) : BlockStep(Steps)
{
    public HoldTarget Target { get; } = Target ?? throw new ArgumentNullException(nameof(Target));
}

/// <summary>What a hold step holds down.</summary>
public abstract record HoldTarget;

public sealed record HeldKeys(KeyChord Keys) : HoldTarget
{
    public KeyChord Keys { get; } = Keys ?? throw new ArgumentNullException(nameof(Keys));
}

/// <param name="At">Where to press the button, or <c>null</c> for wherever the cursor is.</param>
public sealed record HeldMouseButton(MouseButton Button, ScreenPoint? At) : HoldTarget
{
    public MouseButton Button { get; } = Validate.Button(Button);
}

internal static class Validate
{
    public static MouseButton Button(MouseButton button) =>
        Enum.IsDefined(button) ? button : throw new ArgumentOutOfRangeException(nameof(button));
}
