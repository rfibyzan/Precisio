using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

public class StepDefaultsTests
{
    private static readonly ScreenPoint Cursor = At(640, 360);

    public static TheoryData<StepKind, MacroStep> Defaults => new()
    {
        { StepKind.Click, new ClickStep(MouseButton.Left, 1, null) },
        { StepKind.Scroll, new ScrollStep(ScrollDirection.Down, 3, null) },
        { StepKind.Move, new MoveStep(Cursor) },
        { StepKind.Key, new KeyStep(KeyChord.Of(Keys.A), KeyAction.Press) },
        { StepKind.TypeText, new TypeTextStep("teks") },
        { StepKind.Wait, new WaitStep(1_000_000) },
        { StepKind.Repeat, new RepeatStep(2, StepList.Empty) },
        { StepKind.HoldWhile, new HoldWhileStep(new HeldKeys(KeyChord.Of(Keys.Shift)), StepList.Empty) },
    };

    [Theory]
    [MemberData(nameof(Defaults))]
    public void Create_gives_the_documented_default(StepKind kind, MacroStep expected)
    {
        StepDefaults.Create(kind, Cursor).Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Defaults))]
    public void KindOf_maps_every_step_type(StepKind kind, MacroStep step)
    {
        StepDefaults.KindOf(step).Should().Be(kind);
    }

    [Fact]
    public void KindOf_counts_a_separate_button_press_as_a_click()
    {
        StepDefaults.KindOf(MouseDown(MouseButton.Right, null)).Should().Be(StepKind.Click);
    }

    [Fact]
    public void KindOf_puts_a_timed_hold_with_the_device_it_holds()
    {
        StepDefaults.KindOf(HoldFor(KeyChord.Of(Keys.W), 2000)).Should().Be(StepKind.Key);
        StepDefaults.KindOf(HoldForMouse(MouseButton.Left, null, 500)).Should().Be(StepKind.Click);
    }

    [Fact]
    public void Every_kind_has_a_default()
    {
        foreach (StepKind kind in Enum.GetValues<StepKind>())
        {
            StepDefaults.KindOf(StepDefaults.Create(kind, Cursor)).Should().Be(kind);
        }
    }
}
