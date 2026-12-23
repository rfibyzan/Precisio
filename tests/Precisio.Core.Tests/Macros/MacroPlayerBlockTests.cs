using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

public class MacroPlayerBlockTests : MacroPlayerTestBase
{
    [Fact]
    public async Task Hold_for_presses_waits_then_releases_in_reverse()
    {
        await Play(Macro(HoldFor(KeyChord.Of(Keys.Ctrl, Keys.W), 2000), Press(Keys.A)));

        Log.Should().Equal(
            (Start, "KeysDown Ctrl,W"),
            (Start + Ms(2000), "KeysUp W,Ctrl"),
            (Start + Ms(2000), "PressKeys A"));
    }

    [Fact]
    public async Task Hold_for_a_mouse_button_presses_at_its_position()
    {
        await Play(Macro(HoldForMouse(MouseButton.Right, At(3, 4), 1500)));

        Log.Should().Equal((Start, "MouseDown Right 3,4"), (Start + Ms(1500), "MouseUp Right -"));
    }

    [Fact]
    public async Task Hold_while_wraps_its_body()
    {
        await Play(Macro(HoldWhile(Keys.Shift, Click(MouseButton.Left, 1, null), Wait(100), Click(MouseButton.Left, 1, null))));

        Log.Should().Equal(
            (Start, "KeysDown Shift"),
            (Start, "Click Left 1 -"),
            (Start + Ms(100), "Click Left 1 -"),
            (Start + Ms(100), "KeysUp Shift"));
    }

    [Fact]
    public async Task Mouse_hold_releases_where_the_cursor_is()
    {
        await Play(Macro(HoldWhile(MouseButton.Left, At(10, 10), Move(At(50, 50)))));

        Calls.Should().Equal("MouseDown Left 10,10", "MoveTo 50,50", "MouseUp Left -");
    }

    [Fact]
    public async Task Nested_repeats_keep_absolute_time()
    {
        await Play(Macro(Repeat(2, Repeat(3, Wait(5), Press(Keys.A)), Wait(10))));

        Times.Should().Equal(new[] { 5, 10, 15, 30, 35, 40 }.Select(ms => Start + Ms(ms)));
    }

    [Fact]
    public async Task Speed_scales_hold_durations()
    {
        await Play(Macro(HoldFor(KeyChord.Of(Keys.W), 2000)), speed: 2);

        Times.Should().Equal(Start, Start + Ms(1000));
    }

    [Fact]
    public async Task Inputs_still_held_at_the_end_are_released()
    {
        await Play(Macro(Key(KeyAction.Down, Keys.Ctrl, Keys.Shift), MouseDown(MouseButton.Middle, null), Press(Keys.A)));

        Calls.Should().Equal("KeysDown Ctrl,Shift", "MouseDown Middle -", "PressKeys A", "MouseUp Middle -", "KeysUp Shift,Ctrl");
    }

    [Fact]
    public async Task Inputs_left_down_are_released_at_the_end_of_every_pass()
    {
        await Play(Macro(Press(Keys.F), Down(Keys.Shift), Wait(3000)), repeat: new PlaybackRepeat.Times(2));

        Log.Should().Equal(
            (Start, "PressKeys F"),
            (Start, "KeysDown Shift"),
            (Start + Ms(3000), "KeysUp Shift"),
            (Start + Ms(3000), "PressKeys F"),
            (Start + Ms(3000), "KeysDown Shift"),
            (Start + Ms(6000), "KeysUp Shift"));
    }

    [Fact]
    public async Task A_key_left_down_stays_down_for_the_steps_after_it()
    {
        await Play(Macro(Down(Keys.Shift), Wait(3000), Press(Keys.F), Wait(2000)));

        Log.Should().Equal(
            (Start, "KeysDown Shift"),
            (Start + Ms(3000), "PressKeys F"),
            (Start + Ms(5000), "KeysUp Shift"));
    }

    [Fact]
    public async Task A_key_left_down_in_a_repeat_block_stays_down_until_the_pass_ends()
    {
        await Play(Macro(Repeat(2, Down(Keys.W), Wait(1000)), Press(Keys.F)));

        Log.Should().Equal(
            (Start, "KeysDown W"),
            (Start + Ms(1000), "KeysDown W"),
            (Start + Ms(2000), "PressKeys F"),
            (Start + Ms(2000), "KeysUp W"));
    }

    [Fact]
    public async Task A_key_left_down_with_nothing_after_it_is_released_at_once()
    {
        await Play(Macro(Down(Keys.W)));

        Log.Should().Equal((Start, "KeysDown W"), (Start, "KeysUp W"));
    }

    [Fact]
    public async Task Releasing_a_key_that_is_not_down_only_sends_the_release()
    {
        await Play(Macro(Up(Keys.W), Press(Keys.F)));

        Calls.Should().Equal("KeysUp W", "PressKeys F");
    }

    [Fact]
    public async Task A_failing_release_between_passes_stops_playback()
    {
        _input.Failures[2] = new InvalidOperationException("release");

        await FluentActions.Awaiting(() => Play(Macro(Down(Keys.Shift)), repeat: new PlaybackRepeat.Times(2)))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("release");

        Calls.Should().Equal("KeysDown Shift", "KeysUp Shift");
    }

    [Fact]
    public async Task Pressing_a_held_key_down_again_releases_it_once()
    {
        await Play(Macro(Down(Keys.Shift), Down(Keys.Shift)));

        Calls.Should().Equal("KeysDown Shift", "KeysDown Shift", "KeysUp Shift");
    }

    [Fact]
    public async Task Cancelling_during_a_long_wait_releases_held_inputs()
    {
        using var cts = new CancellationTokenSource();
        _input.AfterCall = n =>
        {
            if (n == 2)
            {
                cts.Cancel();
            }
        };

        int done = await Play(
            Macro(Key(KeyAction.Down, Keys.Shift), MouseDown(MouseButton.Left, null), Wait(3_600_000), Press(Keys.A)),
            ct: cts.Token);

        done.Should().Be(0);
        Calls.Should().Equal("KeysDown Shift", "MouseDown Left -", "MouseUp Left -", "KeysUp Shift");
    }

    [Fact]
    public async Task Cancelling_inside_a_timed_hold_releases_it()
    {
        using var cts = new CancellationTokenSource();
        _input.AfterCall = _ => cts.Cancel();

        await Play(Macro(HoldFor(KeyChord.Of(Keys.W), 10_000), Press(Keys.F)), ct: cts.Token);

        Calls.Should().Equal("KeysDown W", "KeysUp W");
    }

    [Fact]
    public async Task Cancelling_inside_hold_while_releases_its_target()
    {
        using var cts = new CancellationTokenSource();
        _input.AfterCall = n =>
        {
            if (n == 2)
            {
                cts.Cancel();
            }
        };

        await Play(Macro(HoldWhile(Keys.Shift, Press(Keys.A), Wait(1000), Press(Keys.B))), ct: cts.Token);

        Calls.Should().Equal("KeysDown Shift", "PressKeys A", "KeysUp Shift");
    }

    [Fact]
    public async Task Injection_failure_releases_held_inputs_and_propagates()
    {
        _input.ThrowOnCall = (2, new InputInjectionFailedException("uipi"));

        await FluentActions.Awaiting(() => Play(Macro(HoldWhile(Keys.W, Press(Keys.A), Press(Keys.B)))))
            .Should().ThrowAsync<InputInjectionFailedException>();

        Calls.Should().Equal("KeysDown W", "PressKeys A", "KeysUp W");
    }

    [Fact]
    public async Task Inputs_pressed_by_a_failing_call_are_still_released()
    {
        _input.ThrowOnCall = (2, new InputInjectionFailedException("uipi"));

        await FluentActions.Awaiting(() => Play(Macro(Down(Keys.Shift), MouseDown(MouseButton.Left, null), Press(Keys.A))))
            .Should().ThrowAsync<InputInjectionFailedException>().WithMessage("uipi");

        Calls.Should().Equal("KeysDown Shift", "MouseDown Left -", "MouseUp Left -", "KeysUp Shift");
    }

    [Fact]
    public async Task A_failing_release_does_not_hide_the_original_error()
    {
        _input.Failures[3] = new InputInjectionFailedException("uipi");
        _input.Failures[4] = new InvalidOperationException("release");

        await FluentActions.Awaiting(() => Play(Macro(Down(Keys.Shift), MouseDown(MouseButton.Left, null), Press(Keys.A))))
            .Should().ThrowAsync<InputInjectionFailedException>().WithMessage("uipi");

        Calls.Should().Equal("KeysDown Shift", "MouseDown Left -", "PressKeys A", "MouseUp Left -", "KeysUp Shift");
    }

    [Fact]
    public async Task A_failing_release_after_a_clean_run_is_reported()
    {
        _input.Failures[2] = new InvalidOperationException("release");

        await FluentActions.Awaiting(() => Play(Macro(Down(Keys.Shift))))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("release");
    }

    [Fact]
    public async Task Forever_repeat_runs_until_cancelled()
    {
        using var cts = new CancellationTokenSource();
        _input.AfterCall = n =>
        {
            if (n == 1000)
            {
                cts.Cancel();
            }
        };

        await Play(Macro(Forever(Wait(1), Press(Keys.A))), ct: cts.Token);

        Calls.Should().HaveCount(1000);
    }

    [Fact]
    public async Task Forever_block_of_only_waits_stops_at_the_deadline()
    {
        await Play(Macro(Forever(Wait(10))), repeat: new PlaybackRepeat.For(Ms(35)));

        _clock.Now.Should().Be(Start + Ms(35));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Forever_block_that_takes_no_time_still_stops_at_the_deadline(bool withZeroWait)
    {
        _clock.TimePerWait = Ms(1);

        await Play(withZeroWait ? Macro(Forever(Wait(0))) : Macro(Forever()), repeat: new PlaybackRepeat.For(Ms(50)));

        _clock.Now.Should().BeCloseTo(Start + Ms(50), Ms(2));
    }

    [Fact]
    public async Task A_hold_running_past_the_deadline_lasts_until_the_deadline()
    {
        await Play(Macro(HoldFor(KeyChord.Of(Keys.W), 10_000)), repeat: new PlaybackRepeat.For(Ms(5_000)));

        Log.Should().Equal((Start, "KeysDown W"), (Start + Ms(5_000), "KeysUp W"));
    }

    [Fact]
    public async Task A_deadline_inside_a_hold_still_releases_it()
    {
        await Play(Macro(HoldWhile(Keys.Shift, Repeat(10, Wait(10), Press(Keys.A)))), repeat: new PlaybackRepeat.For(Ms(25)));

        Calls.Should().Equal("KeysDown Shift", "PressKeys A", "PressKeys A", "KeysUp Shift");
    }

    [Fact]
    public async Task Position_reports_iteration_and_nested_path()
    {
        var seen = new List<PlaybackPosition?>();
        _input.AfterCall = _ => seen.Add(_player.Position);

        await Play(Macro(Repeat(2, Press(Keys.A))), repeat: new PlaybackRepeat.Times(2));

        seen.Should().Equal(Pos(1, 0, 0), Pos(1, 0, 0), Pos(2, 0, 0), Pos(2, 0, 0));
    }

    [Fact]
    public async Task Position_clears_when_playback_ends()
    {
        await Play(Macro(Press(Keys.A)));

        _player.Position.Should().BeNull();
    }
}
