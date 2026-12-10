using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Tests.Fakes;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Macros;

/// <summary>Shared setup for player tests: fake clock starting at 100 ms and a logging input.</summary>
public abstract class MacroPlayerTestBase
{
    protected static readonly TimeSpan Start = Ms(100);

    protected readonly FakeClock _clock = new(Start);
    protected readonly RecordingMacroInput _input;
    protected readonly MacroPlayer _player;

    protected MacroPlayerTestBase()
    {
        _input = new RecordingMacroInput(_clock);
        _player = new MacroPlayer(_input, _clock);
    }

    protected IEnumerable<(TimeSpan At, string Call)> Log => _input.Log;

    protected IEnumerable<TimeSpan> Times => _input.Log.Select(e => e.At);

    protected IEnumerable<string> Calls => _input.Log.Select(e => e.Call);

    protected Task<int> Play(Macro macro, double speed = 1, PlaybackRepeat? repeat = null, CancellationToken ct = default) =>
        _player.RunAsync(macro, new PlaybackOptions(speed, repeat ?? new PlaybackRepeat.Times(1)), ct);
}

public class MacroPlayerTests : MacroPlayerTestBase
{
    [Fact]
    public async Task Actions_fire_at_cumulative_wait_times()
    {
        await Play(Macro(Wait(10), Press(Keys.A), Wait(20), Press(Keys.B)));

        Times.Should().Equal(Start + Ms(10), Start + Ms(30));
    }

    [Theory]
    [InlineData(2, 5, 15)]
    [InlineData(0.25, 40, 120)]
    public async Task Speed_scales_every_wait(double speed, double first, double second)
    {
        await Play(Macro(Wait(10), Press(Keys.A), Wait(20), Press(Keys.B)), speed);

        Times.Should().Equal(Start + Ms(first), Start + Ms(second));
    }

    [Fact]
    public async Task Time_spent_sending_input_does_not_drift()
    {
        _input.AfterCall = _ => _clock.Advance(Ms(3));

        await Play(Macro(Wait(10), Press(Keys.A), Wait(10), Press(Keys.B), Wait(10), Press(Keys.C)));

        Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30));
    }

    [Fact]
    public async Task A_stall_fires_late_actions_without_dropping_them_then_keeps_spacing()
    {
        _input.AfterCall = n =>
        {
            if (n == 1)
            {
                _clock.Advance(Ms(200));
            }
        };

        await Play(Macro(Wait(10), Press(Keys.A), Wait(10), Press(Keys.B), Wait(10), Press(Keys.C)));

        Times.Should().Equal(Start + Ms(10), Start + Ms(210), Start + Ms(220));
    }

    [Fact]
    public async Task Small_lateness_is_caught_up_without_moving_the_schedule()
    {
        _input.AfterCall = n =>
        {
            if (n == 1)
            {
                _clock.Advance(Ms(15));
            }
        };

        await Play(Macro(Wait(10), Press(Keys.A), Wait(10), Press(Keys.B), Wait(10), Press(Keys.C)));

        Times.Should().Equal(Start + Ms(10), Start + Ms(25), Start + Ms(30));
    }

    [Fact]
    public async Task Each_step_type_maps_to_one_input_call()
    {
        await Play(Macro(
            Click(MouseButton.Left, 2, At(412, 318)),
            MouseDown(MouseButton.X1, null),
            Scroll(ScrollDirection.Down, 3, At(640, 400)),
            MouseUp(MouseButton.X1, null),
            Move(At(1, 2)),
            Key(KeyAction.Press, Keys.Ctrl, Keys.S),
            Key(KeyAction.Down, Keys.Shift),
            Key(KeyAction.Up, Keys.Shift),
            Type("Hi")));

        Calls.Should().Equal(
            "Click Left 2 412,318", "MouseDown X1 -", "Scroll Down 3 640,400", "MouseUp X1 -", "MoveTo 1,2",
            "PressKeys Ctrl+S", "KeysDown Shift", "KeysUp Shift", "TypeText Hi");
    }

    [Fact]
    public async Task Releasing_a_chord_goes_in_reverse_order()
    {
        await Play(Macro(Key(KeyAction.Down, Keys.Ctrl, Keys.Shift), Key(KeyAction.Up, Keys.Ctrl, Keys.Shift)));

        Calls.Should().Equal("KeysDown Ctrl,Shift", "KeysUp Shift,Ctrl");
    }

    [Fact]
    public async Task Repeat_times_continues_virtual_time_across_iterations()
    {
        int done = await Play(Macro(Wait(10), Press(Keys.A)), repeat: new PlaybackRepeat.Times(3));

        done.Should().Be(3);
        Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30));
    }

    [Fact]
    public async Task Trailing_waits_count_before_the_next_iteration()
    {
        await Play(Macro(Press(Keys.A), Wait(10)), repeat: new PlaybackRepeat.Times(3));

        Times.Should().Equal(Start, Start + Ms(10), Start + Ms(20));
        _clock.Now.Should().Be(Start + Ms(30));
    }

    [Fact]
    public async Task Repeat_for_duration_stops_before_the_deadline()
    {
        int done = await Play(Macro(Wait(10), Press(Keys.A)), repeat: new PlaybackRepeat.For(Ms(35)));

        Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30));
        done.Should().Be(3);
    }

    [Fact]
    public async Task A_macro_of_only_waits_honours_its_time()
    {
        await Play(Macro(Wait(10)), repeat: new PlaybackRepeat.For(Ms(35)));

        _clock.Now.Should().Be(Start + Ms(35));
    }

    [Fact]
    public async Task Repeat_for_duration_ends_at_the_deadline_not_before()
    {
        await Play(Macro(Wait(10), Press(Keys.A)), repeat: new PlaybackRepeat.For(Ms(35)));

        _clock.Now.Should().Be(Start + Ms(35));
    }

    [Fact]
    public async Task Huge_durations_play_without_overflowing()
    {
        await Play(Macro(Repeat(1_000_000, Wait(86_400_000)), Press(Keys.A)), speed: 0.25);

        Calls.Should().Equal("PressKeys A");
    }

    [Fact]
    public async Task An_empty_macro_plays_nothing()
    {
        int done = await Play(Macro(), repeat: PlaybackRepeat.Endless);

        done.Should().Be(0);
        Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ten_thousand_one_ms_steps_land_exactly()
    {
        IEnumerable<MacroStep> steps = Enumerable.Range(0, 10_000).SelectMany(_ => new MacroStep[] { Wait(1), Press(Keys.A) });

        await Play(new Macro(new StepList(steps)));

        Times.Should().Equal(Enumerable.Range(1, 10_000).Select(i => Start + Ms(i)));
    }

    [Fact]
    public async Task Position_points_at_the_running_step()
    {
        var seen = new List<PlaybackPosition?>();
        _input.AfterCall = _ => seen.Add(_player.Position);

        await Play(Macro(Wait(1), Press(Keys.A), Press(Keys.B)), repeat: new PlaybackRepeat.Times(2));

        seen.Should().Equal(Pos(1, 1), Pos(1, 2), Pos(2, 1), Pos(2, 2));
    }

    [Theory]
    [InlineData(0.24)]
    [InlineData(100.1)]
    [InlineData(double.NaN)]
    public void Speed_outside_the_range_is_rejected(double speed) =>
        FluentActions.Invoking(() => new PlaybackOptions(speed, new PlaybackRepeat.Times(1)))
            .Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void Repeat_options_are_validated()
    {
        FluentActions.Invoking(() => new PlaybackRepeat.Times(0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PlaybackRepeat.For(TimeSpan.Zero)).Should().Throw<ArgumentOutOfRangeException>();
    }
}
