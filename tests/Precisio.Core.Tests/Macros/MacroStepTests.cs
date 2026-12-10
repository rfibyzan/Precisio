using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroStepTests
{
    [Fact]
    public void Blocks_compare_structurally() =>
        new RepeatStep(3, StepList.Of(new WaitStep(5))).Should().Be(new RepeatStep(3, StepList.Of(new WaitStep(5))));

    [Fact]
    public void Whole_macros_compare_structurally() =>
        Macro(HoldWhile(Keys.Shift, Press(Keys.A)), Forever(Wait(1)))
            .Should().Be(Macro(HoldWhile(Keys.Shift, Press(Keys.A)), Forever(Wait(1))));

    [Fact]
    public void Different_children_make_blocks_differ() =>
        Repeat(2, Press(Keys.A)).Should().NotBe(Repeat(2, Press(Keys.B)));

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_001)]
    public void Repeat_count_is_bounded(int count) =>
        FluentActions.Invoking(() => new RepeatStep(count, StepList.Empty)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void Invalid_values_are_rejected()
    {
        FluentActions.Invoking(() => new WaitStep(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new WaitStep(MacroStep.MaxDurationUs + 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new HoldForStep(new HeldKeys(KeyChord.Of(Keys.W)), MacroStep.MaxDurationUs + 1))
            .Should().Throw<ArgumentOutOfRangeException>();
        new WaitStep(MacroStep.MaxDurationUs).DurationUs.Should().Be(86_400_000_000);
        FluentActions.Invoking(() => new HoldForStep(new HeldKeys(KeyChord.Of(Keys.W)), 999)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new ClickStep(MouseButton.Left, 3, null)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new ScrollStep(ScrollDirection.Down, 0, null)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new ScrollStep(ScrollDirection.Down, 101, null)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new TypeTextStep("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new TypeTextStep(new string('a', 10_001))).Should().Throw<ArgumentException>();
    }
}
