using Precisio.Core.Input;

namespace Precisio.Core.Macros.Editing;

/// <summary>The step types of the "Tambah langkah" menu, in the design's order.</summary>
public enum StepKind
{
    Click,
    Scroll,
    Move,
    Key,
    TypeText,
    Wait,
    HoldFor,
    Repeat,
    HoldWhile,
}

/// <summary>What a step added from the menu starts as, before the user changes its settings.</summary>
public static class StepDefaults
{
    private const long OneSecondUs = 1_000_000;

    /// <param name="cursor">Where a new "Gerak kursor" step points: the cursor when it is added.</param>
    public static MacroStep Create(StepKind kind, ScreenPoint cursor) => kind switch
    {
        StepKind.Click => new ClickStep(MouseButton.Left, 1, null),
        StepKind.Scroll => new ScrollStep(ScrollDirection.Down, 3, null),
        StepKind.Move => new MoveStep(cursor),
        StepKind.Key => new KeyStep(KeyChord.Of(Keys.A), KeyAction.Press),
        StepKind.TypeText => new TypeTextStep("teks"),
        StepKind.Wait => new WaitStep(OneSecondUs),
        StepKind.HoldFor => new HoldForStep(new HeldKeys(KeyChord.Of(Keys.Shift)), OneSecondUs),
        StepKind.Repeat => new RepeatStep(2, StepList.Empty),
        StepKind.HoldWhile => new HoldWhileStep(new HeldKeys(KeyChord.Of(Keys.Shift)), StepList.Empty),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The menu entry a step belongs to; a separate button down or up counts as a click.</summary>
    public static StepKind KindOf(MacroStep step) => step switch
    {
        ClickStep or MouseButtonStep => StepKind.Click,
        ScrollStep => StepKind.Scroll,
        MoveStep => StepKind.Move,
        KeyStep => StepKind.Key,
        TypeTextStep => StepKind.TypeText,
        WaitStep => StepKind.Wait,
        HoldForStep => StepKind.HoldFor,
        RepeatStep => StepKind.Repeat,
        HoldWhileStep => StepKind.HoldWhile,
        _ => throw new ArgumentException($"Unknown step type {step?.GetType().Name}.", nameof(step)),
    };
}
