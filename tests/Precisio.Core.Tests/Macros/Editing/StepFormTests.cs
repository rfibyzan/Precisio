using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros.Editing;

public class StepFormTests
{
    private const char Comma = ',';

    public static TheoryData<MacroStep> EveryShape => new()
    {
        new WaitStep(16_700),
        new WaitStep(0),
        Click(MouseButton.Right, 2, At(412, 318)),
        Click(MouseButton.Left, 1, null),
        new MouseButtonStep(MouseButton.X1, ButtonAction.Down, At(-5, 10)),
        new MouseButtonStep(MouseButton.Left, ButtonAction.Up, null),
        Scroll(ScrollDirection.Left, 7, At(640, 400)),
        Move(At(1, 2)),
        Press(Keys.Ctrl, Keys.S),
        Key(KeyAction.Down, Keys.Shift),
        new HoldForStep(new HeldKeys(KeyChord.Of(Keys.W)), 2_000_000),
        new HoldForStep(new HeldMouseButton(MouseButton.Middle, At(3, 4)), 1_000),
        Type("Budi\nSantoso"),
        Repeat(5, Wait(10)),
        Forever(Wait(10)),
        HoldWhile(Keys.Shift, Click(MouseButton.Left, 1, null)),
    };

    [Theory]
    [MemberData(nameof(EveryShape))]
    public void From_then_Read_gives_the_same_step(MacroStep step)
    {
        var result = StepForm.From(step, Comma).Read(step);

        result.Errors.Should().BeEmpty();
        result.Step.Should().Be(step);
    }

    [Fact]
    public void From_Wait_shows_a_lossless_duration()
    {
        var form = StepForm.From(new WaitStep(16_700), Comma);

        form.Duration.Should().Be("16,7");
        form.Unit.Should().Be(DurationUnit.Milliseconds);
    }

    [Fact]
    public void From_cursor_position_leaves_coordinates_empty()
    {
        var form = StepForm.From(Click(MouseButton.Left, 1, null), Comma);

        form.Position.Should().Be(PositionMode.Cursor);
        form.X.Should().BeEmpty();
        form.Y.Should().BeEmpty();
    }

    [Theory]
    [InlineData(ClickAction.Double)]
    [InlineData(ClickAction.Hold)]
    [InlineData(ClickAction.Down)]
    [InlineData(ClickAction.Up)]
    public void Read_click_actions_keep_button_and_position(ClickAction action)
    {
        var current = Click(MouseButton.Right, 1, At(7, 8));
        var form = StepForm.From(current, Comma) with { ClickAction = action };

        MacroStep expected = action switch
        {
            ClickAction.Double => Click(MouseButton.Right, 2, At(7, 8)),
            ClickAction.Hold => HoldForMouse(MouseButton.Right, At(7, 8), 1000),
            ClickAction.Down => new MouseButtonStep(MouseButton.Right, ButtonAction.Down, At(7, 8)),
            _ => new MouseButtonStep(MouseButton.Right, ButtonAction.Up, At(7, 8)),
        };
        form.Read(current).Step.Should().Be(expected);
    }

    [Theory]
    [InlineData(KeyStepAction.Press)]
    [InlineData(KeyStepAction.Hold)]
    [InlineData(KeyStepAction.Down)]
    [InlineData(KeyStepAction.Up)]
    public void Read_key_actions_keep_the_keys(KeyStepAction action)
    {
        var current = Press(Keys.Ctrl, Keys.S);
        var form = StepForm.From(current, Comma) with { KeyAction = action };

        MacroStep expected = action switch
        {
            KeyStepAction.Press => current,
            KeyStepAction.Hold => HoldFor(KeyChord.Of(Keys.Ctrl, Keys.S), 1000),
            KeyStepAction.Down => Key(KeyAction.Down, Keys.Ctrl, Keys.S),
            _ => Key(KeyAction.Up, Keys.Ctrl, Keys.S),
        };
        form.Read(current).Step.Should().Be(expected);
    }

    [Fact]
    public void Down_and_up_are_not_offered_for_steps_made_by_hand()
    {
        MacroStep[] steps = [Press(Keys.F), HoldFor(KeyChord.Of(Keys.W), 5), Click(MouseButton.Left, 2, null), HoldForMouse(MouseButton.Left, null, 5)];

        foreach (var form in steps.Select(step => StepForm.From(step, Comma)))
        {
            form.OfferedKeyActions.Should().Equal(KeyStepAction.Press, KeyStepAction.Hold);
            form.OfferedClickActions.Should().Equal(ClickAction.Single, ClickAction.Double, ClickAction.Hold);
        }
    }

    [Theory]
    [InlineData(KeyAction.Down, ButtonAction.Down)]
    [InlineData(KeyAction.Up, ButtonAction.Up)]
    public void Down_and_up_are_offered_for_recorded_steps(KeyAction key, ButtonAction button)
    {
        StepForm.From(Key(key, Keys.W), Comma).OfferedKeyActions.Should().Equal(Enum.GetValues<KeyStepAction>());
        StepForm.From(new MouseButtonStep(MouseButton.Left, button, null), Comma).OfferedClickActions
            .Should().Equal(Enum.GetValues<ClickAction>());
    }

    [Fact]
    public void A_timed_hold_can_become_another_action()
    {
        var keys = HoldFor(KeyChord.Of(Keys.W), 2000);
        var mouse = HoldForMouse(MouseButton.Middle, At(3, 4), 500);

        (StepForm.From(keys, Comma) with { KeyAction = KeyStepAction.Press }).Read(keys).Step.Should().Be(Press(Keys.W));
        (StepForm.From(mouse, Comma) with { ClickAction = ClickAction.Single }).Read(mouse).Step
            .Should().Be(Click(MouseButton.Middle, 1, At(3, 4)));
    }

    [Fact]
    public void Only_waits_and_timed_holds_have_a_duration()
    {
        MacroStep[] timed = [Wait(1), HoldFor(KeyChord.Of(Keys.W), 5), HoldForMouse(MouseButton.Left, null, 5)];
        MacroStep[] instant =
        [
            Press(Keys.A), Key(KeyAction.Down, Keys.A), Click(MouseButton.Left, 1, null), MouseDown(MouseButton.Left, null),
            Scroll(ScrollDirection.Down, 3, null), Move(At(1, 2)), Type("a"), Repeat(5, Wait(1)), HoldWhile(Keys.Shift, Wait(1)),
        ];

        timed.Should().OnlyContain(step => StepForm.From(step, Comma).HasDuration);
        instant.Should().OnlyContain(step => !StepForm.From(step, Comma).HasDuration);
    }

    [Fact]
    public void A_duration_that_is_not_shown_is_not_checked()
    {
        var current = HoldFor(KeyChord.Of(Keys.W), 5);
        var form = StepForm.From(current, Comma) with { Duration = "abc", KeyAction = KeyStepAction.Press };

        form.Read(current).Step.Should().Be(Press(Keys.W));
    }

    [Fact]
    public void Read_block_keeps_the_current_children()
    {
        var current = Repeat(5, Wait(10), Press(Keys.A));
        var form = StepForm.From(current, Comma);

        (form with { RepeatCount = "3" }).Read(current).Step
            .Should().Be(new RepeatStep(3, current.Steps));
        (form with { Repeat = RepeatMode.UntilStopped }).Read(current).Step
            .Should().Be(new RepeatStep(null, current.Steps));
    }

    public static TheoryData<MacroStep, Func<StepForm, StepForm>, StepFieldError[]> ErrorCases => new()
    {
        { Wait(1000), f => f with { Duration = "1.5" }, [new(StepField.Duration, StepFormError.WrongDecimalSeparator)] },
        { Wait(1000), f => f with { Duration = "abc" }, [new(StepField.Duration, StepFormError.NotANumber)] },
        { Wait(1000), f => f with { Duration = "1441", Unit = DurationUnit.Minutes }, [new(StepField.Duration, StepFormError.DurationTooLong)] },
        { Wait(1000), f => f with { Duration = "99999999999999999999" }, [new(StepField.Duration, StepFormError.DurationTooLong)] },
        {
            HoldFor(KeyChord.Of(Keys.W), 5), f => f with { Duration = "0,5", Unit = DurationUnit.Milliseconds },
            [new(StepField.Duration, StepFormError.DurationTooShort)]
        },
        {
            HoldForMouse(MouseButton.Left, At(1, 1), 5), f => f with { X = "", Duration = "0" },
            [new(StepField.X, StepFormError.NotAWholeNumber), new(StepField.Duration, StepFormError.DurationTooShort)]
        },
        { Scroll(ScrollDirection.Down, 3, null), f => f with { Ticks = "0" }, [new(StepField.Ticks, StepFormError.TicksOutOfRange)] },
        { Scroll(ScrollDirection.Down, 3, null), f => f with { Ticks = "101" }, [new(StepField.Ticks, StepFormError.TicksOutOfRange)] },
        { Scroll(ScrollDirection.Down, 3, null), f => f with { Ticks = "x" }, [new(StepField.Ticks, StepFormError.NotAWholeNumber)] },
        {
            Click(MouseButton.Left, 1, At(1, 1)), f => f with { X = "1,5", Y = "" },
            [new(StepField.X, StepFormError.NotAWholeNumber), new(StepField.Y, StepFormError.NotAWholeNumber)]
        },
        { Click(MouseButton.Left, 1, At(1, 1)), f => f with { X = "99999999999" }, [new(StepField.X, StepFormError.NotAWholeNumber)] },
        { Repeat(5, Wait(1)), f => f with { RepeatCount = "0" }, [new(StepField.RepeatCount, StepFormError.RepeatCountOutOfRange)] },
        { Repeat(5, Wait(1)), f => f with { RepeatCount = "1000001" }, [new(StepField.RepeatCount, StepFormError.RepeatCountOutOfRange)] },
        { Type("a"), f => f with { Text = "" }, [new(StepField.Text, StepFormError.TextEmpty)] },
        { Type("a"), f => f with { Text = new string('x', 10_001) }, [new(StepField.Text, StepFormError.TextTooLong)] },
    };

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public void Read_reports_field_errors(MacroStep current, Func<StepForm, StepForm> change, StepFieldError[] expected)
    {
        var result = change(StepForm.From(current, Comma)).Read(current);

        result.Step.Should().BeNull();
        result.Errors.Should().Equal(expected);
    }

    [Fact]
    public void Read_ignores_fields_the_kind_does_not_use()
    {
        var current = Wait(1000);
        var form = StepForm.From(current, Comma) with { Ticks = "x", X = "?" };

        var result = form.Read(current);

        result.Errors.Should().BeEmpty();
        result.Step.Should().Be(current);
    }

    [Fact]
    public void Read_with_a_step_of_another_kind_throws()
    {
        var form = StepForm.From(Wait(1000), Comma);

        form.Invoking(f => f.Read(Click(MouseButton.Left, 1, null))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithFixedPosition_fills_empty_coordinates_from_the_cursor()
    {
        var form = StepForm.From(Click(MouseButton.Left, 1, null), Comma).WithFixedPosition(At(100, -20));

        form.Position.Should().Be(PositionMode.Fixed);
        form.X.Should().Be("100");
        form.Y.Should().Be("-20");
    }

    [Fact]
    public void WithFixedPosition_keeps_typed_coordinates()
    {
        var form = StepForm.From(Click(MouseButton.Left, 1, null), Comma) with { X = "5", Y = "6" };

        var fixedForm = form.WithFixedPosition(At(100, -20));

        fixedForm.X.Should().Be("5");
        fixedForm.Y.Should().Be("6");
    }

    [Fact]
    public void WithHold_mouse_starts_with_the_left_button_at_the_cursor()
    {
        var form = StepForm.From(HoldWhile(Keys.W), Comma).WithHold(HoldTargetKind.MouseButton);

        form.Hold.Should().Be(HoldTargetKind.MouseButton);
        form.Button.Should().Be(MouseButton.Left);
        form.Position.Should().Be(PositionMode.Cursor);
        form.X.Should().BeEmpty();
    }

    [Fact]
    public void WithHold_keys_starts_with_shift()
    {
        var form = StepForm.From(HoldWhile(MouseButton.Right, At(1, 2)), Comma).WithHold(HoldTargetKind.Keys);

        form.Hold.Should().Be(HoldTargetKind.Keys);
        form.Keys.Should().Be(KeyChord.Of(Keys.Shift));
    }

    [Fact]
    public void WithHold_the_same_kind_changes_nothing()
    {
        var form = StepForm.From(HoldWhile(MouseButton.Right, At(1, 2)), Comma);

        form.WithHold(HoldTargetKind.MouseButton).Should().Be(form);
    }
}
