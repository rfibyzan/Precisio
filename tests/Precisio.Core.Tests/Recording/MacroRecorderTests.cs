using System.Text;
using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Files;
using Precisio.Core.Recording;
using static Precisio.Core.Tests.Macros.MacroBuilders;

namespace Precisio.Core.Tests.Recording;

/// <summary>Turning hook events into steps. Timestamps here are microseconds unless a test says otherwise.</summary>
public class MacroRecorderTests
{
    private const long Start = 5_000_000;

    private static readonly Key Space = new(0x20);
    private static readonly Key LeftAlt = new(0xA4);
    private static readonly Key F4 = new(0x73);

    private static MacroRecorder Recorder() => new(Start, ticksPerSecond: 1_000_000);

    private static long T(double milliseconds) => Start + Us(milliseconds);

    private static StepList Record(params RecordedEvent[] events)
    {
        MacroRecorder recorder = Recorder();
        foreach (RecordedEvent e in events)
        {
            recorder.Add(e);
        }

        return recorder.Finish(RecordingCut.None);
    }

    [Fact]
    public void The_time_before_the_first_event_becomes_a_wait()
    {
        Record(RecordedEvent.Move(T(1.5), At(10, 20)))
            .Should().Equal(Wait(1.5), Move(At(10, 20)));
    }

    [Fact]
    public void Events_at_the_same_moment_keep_their_order_with_no_wait_between()
    {
        Record(RecordedEvent.Key(T(1), Keys.Ctrl, down: true), RecordedEvent.Key(T(1), Keys.C, down: true))
            .Should().Equal(Wait(1), Down(Keys.Ctrl), Down(Keys.C));
    }

    [Fact]
    public void Waits_follow_the_time_since_start_so_rounding_never_adds_up()
    {
        // Three ticks a second: each event is a third of a second after the last, which no whole microsecond is.
        var recorder = new MacroRecorder(0, ticksPerSecond: 3);
        recorder.Add(RecordedEvent.Move(1, At(1, 1)));
        recorder.Add(RecordedEvent.Move(2, At(2, 2)));
        recorder.Add(RecordedEvent.Move(3, At(3, 3)));

        StepList steps = recorder.Finish(RecordingCut.None);

        steps.OfType<WaitStep>().Select(w => w.DurationUs).Should().Equal(333_333, 333_333, 333_334);
    }

    [Fact]
    public void A_click_held_for_one_millisecond_is_a_down_and_an_up()
    {
        Record(
                RecordedEvent.Button(T(0), MouseButton.Left, down: true, At(5, 6)),
                RecordedEvent.Button(T(1), MouseButton.Left, down: false, At(5, 6)))
            .Should().Equal(MouseDown(MouseButton.Left, At(5, 6)), Wait(1), MouseUp(MouseButton.Left, At(5, 6)));
    }

    [Fact]
    public void Every_move_is_kept_even_to_the_same_place_and_to_the_screen_edge()
    {
        Record(
                RecordedEvent.Move(T(0), At(5, 5)),
                RecordedEvent.Move(T(0), At(5, 5)),
                RecordedEvent.Move(T(0), At(6, 4)),
                RecordedEvent.Move(T(0), At(0, 3)))
            .Should().Equal(Move(At(5, 5)), Move(At(5, 5)), Move(At(6, 4)), Move(At(0, 3)));
    }

    [Theory]
    [InlineData(MouseButton.Middle)]
    [InlineData(MouseButton.X1)]
    [InlineData(MouseButton.X2)]
    public void Middle_and_side_buttons_are_mouse_buttons(MouseButton button)
    {
        Record(
                RecordedEvent.Button(T(0), button, down: true, At(1, 2)),
                RecordedEvent.Button(T(0), button, down: false, At(1, 2)))
            .Should().Equal(MouseDown(button, At(1, 2)), MouseUp(button, At(1, 2)));
    }

    [Fact]
    public void A_release_whose_press_came_before_the_recording_is_dropped()
    {
        // The click on Record: its button went down before recording began.
        Record(
                RecordedEvent.Button(T(1), MouseButton.Left, down: false, At(1, 1)),
                RecordedEvent.Key(T(2), Space, down: false),
                RecordedEvent.Move(T(3), At(2, 2)))
            .Should().Equal(Wait(3), Move(At(2, 2)));
    }

    [Fact]
    public void A_key_held_down_keeps_its_repeats()
    {
        Record(
                RecordedEvent.Key(T(0), Keys.A, down: true),
                RecordedEvent.Key(T(0), Keys.A, down: true),
                RecordedEvent.Key(T(0), Keys.A, down: false))
            .Should().Equal(Down(Keys.A), Down(Keys.A), Up(Keys.A));
    }

    [Fact]
    public void Input_Precisio_sent_itself_is_ignored()
    {
        Record(
                RecordedEvent.Move(T(1), At(1, 1)) with { IsFromPrecisio = true },
                RecordedEvent.Key(T(1), Keys.F, down: true) with { IsFromPrecisio = true },
                RecordedEvent.Move(T(2), At(2, 2)))
            .Should().Equal(Wait(2), Move(At(2, 2)));
    }

    [Theory]
    [InlineData(false, 120, ScrollDirection.Up, 1)]
    [InlineData(false, -240, ScrollDirection.Down, 2)]
    [InlineData(true, 120, ScrollDirection.Right, 1)]
    [InlineData(true, -360, ScrollDirection.Left, 3)]
    public void Whole_wheel_notches_become_scroll_steps(bool horizontal, int delta, ScrollDirection direction, int ticks)
    {
        Record(RecordedEvent.Wheel(T(0), horizontal, delta, At(7, 8)))
            .Should().Equal(Scroll(direction, ticks, At(7, 8)));
    }

    [Fact]
    public void Touchpad_fractions_add_up_to_a_notch_where_the_notch_completes()
    {
        var events = Enumerable.Range(1, 8).Select(i => RecordedEvent.Wheel(T(i), false, 15, At(i, i))).ToArray();

        Record(events).Should().Equal(Wait(8), Scroll(ScrollDirection.Up, 1, At(8, 8)));
    }

    [Fact]
    public void A_fraction_scrolled_back_cancels_out()
    {
        Record(
                RecordedEvent.Wheel(T(0), false, 60, At(1, 1)),
                RecordedEvent.Wheel(T(0), false, -60, At(1, 1)),
                RecordedEvent.Wheel(T(0), false, -120, At(1, 1)))
            .Should().Equal(Scroll(ScrollDirection.Down, 1, At(1, 1)));
    }

    [Fact]
    public void A_huge_wheel_turn_splits_into_steps_of_at_most_100_notches()
    {
        Record(RecordedEvent.Wheel(T(0), false, 120 * 150, At(1, 1)))
            .Should().Equal(Scroll(ScrollDirection.Up, 100, At(1, 1)), Scroll(ScrollDirection.Up, 50, At(1, 1)));
    }

    [Fact]
    public void A_pause_longer_than_a_day_splits_into_waits_of_at_most_a_day()
    {
        long day = MacroStep.MaxDurationUs;

        Record(RecordedEvent.Move(Start + day * 2 + 5, At(1, 1)))
            .Should().Equal(new WaitStep(day), new WaitStep(day), new WaitStep(5), Move(At(1, 1)));
    }

    [Fact]
    public void A_timestamp_that_goes_back_gives_no_negative_wait()
    {
        Record(RecordedEvent.Move(T(5), At(1, 1)), RecordedEvent.Move(T(3), At(2, 2)), RecordedEvent.Move(T(6), At(3, 3)))
            .Should().Equal(Wait(5), Move(At(1, 1)), Move(At(2, 2)), Wait(1), Move(At(3, 3)));
    }

    [Fact]
    public void An_event_from_before_the_start_counts_as_the_start()
    {
        Record(RecordedEvent.Move(Start - 1000, At(1, 1))).Should().Equal(Move(At(1, 1)));
    }

    [Fact]
    public void Nothing_is_added_after_the_last_event()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Move(T(1), At(1, 1)));

        recorder.Finish(RecordingCut.None).Should().Equal(Wait(1), Move(At(1, 1)));
    }

    [Fact]
    public void Stopping_with_Precisio_s_button_drops_the_press_on_that_button()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), Keys.A, down: true));
        recorder.Add(RecordedEvent.Key(T(2), Keys.A, down: false));
        recorder.Add(RecordedEvent.Move(T(3), At(9, 9)));
        recorder.Add(RecordedEvent.Button(T(4), MouseButton.Left, down: true, At(9, 9)));
        recorder.Add(RecordedEvent.Button(T(5), MouseButton.Left, down: false, At(9, 9)));

        recorder.Finish(RecordingCut.LastPress)
            .Should().Equal(Wait(1), Down(Keys.A), Wait(1), Up(Keys.A), Wait(1), Move(At(9, 9)));
    }

    [Fact]
    public void Closing_the_window_with_the_mouse_drops_the_click_on_its_button()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), LeftAlt, down: true));
        recorder.Add(RecordedEvent.Key(T(2), LeftAlt, down: false));
        recorder.Add(RecordedEvent.Button(T(3), MouseButton.Left, down: true, At(9, 9)));
        recorder.Add(RecordedEvent.Button(T(4), MouseButton.Left, down: false, At(9, 9)));

        recorder.Finish(RecordingCut.WindowClose).Should().Equal(Wait(1), Down(LeftAlt), Wait(1), Up(LeftAlt));
    }

    [Fact]
    public void Closing_the_window_with_Alt_F4_drops_only_that_shortcut()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Button(T(1), MouseButton.Left, down: true, At(9, 9)));
        recorder.Add(RecordedEvent.Button(T(2), MouseButton.Left, down: false, At(9, 9)));
        recorder.Add(RecordedEvent.Key(T(3), LeftAlt, down: true));
        recorder.Add(RecordedEvent.Key(T(4), F4, down: true));

        recorder.Finish(RecordingCut.WindowClose).Count.Should().Be(4, "the click before the shortcut stays");
    }

    [Fact]
    public void Closing_the_window_without_any_such_press_keeps_the_whole_recording()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), Keys.A, down: true));

        recorder.Finish(RecordingCut.WindowClose).Should().Equal(Wait(1), Down(Keys.A));
    }

    [Fact]
    public void Stopping_with_the_keyboard_on_Precisio_s_button_drops_that_key_press()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Move(T(1), At(9, 9)));
        recorder.Add(RecordedEvent.Key(T(2), Space, down: true));
        recorder.Add(RecordedEvent.Key(T(3), Space, down: false));

        recorder.Finish(RecordingCut.LastPress).Should().Equal(Wait(1), Move(At(9, 9)));
    }

    [Fact]
    public void Step_count_includes_waits()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Move(T(1), At(1, 1)));
        recorder.Add(RecordedEvent.Move(T(1), At(2, 2)));

        recorder.StepCount.Should().Be(3);
    }

    [Fact]
    public void A_full_recording_ignores_further_events()
    {
        MacroRecorder recorder = Recorder();
        for (int i = 0; i < MacroRecorder.MaxSteps + 5; i++)
        {
            recorder.Add(RecordedEvent.Move(Start, At(i, 0)));
        }

        recorder.IsFull.Should().BeTrue();
        recorder.StepCount.Should().Be(MacroRecorder.MaxSteps);
        recorder.Finish(RecordingCut.None).Count.Should().Be(MacroRecorder.MaxSteps);
    }

    [Fact]
    public void A_recording_is_not_full_below_the_limit()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Move(T(1), At(1, 1)));

        recorder.IsFull.Should().BeFalse();
    }

    [Fact]
    public void A_full_recording_of_the_largest_steps_still_fits_in_a_file_that_opens()
    {
        // The largest step a recording makes, with coordinates as long as an int can be.
        var largest = new MouseButtonStep(MouseButton.X2, ButtonAction.Down, At(int.MinValue, int.MinValue));
        var steps = new StepList(Enumerable.Repeat<MacroStep>(largest, MacroRecorder.MaxSteps));

        long bytes = Encoding.UTF8.GetByteCount(MacroFile.Write(new Macro(steps)));

        bytes.Should().BeLessThanOrEqualTo(MacroFile.MaxBytes);
    }

    [Fact]
    public void A_last_press_that_cannot_press_a_button_is_kept()
    {
        // The button was pressed without a press of its own (a screen reader): keep the user's right click.
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Button(T(1), MouseButton.Right, down: true, At(9, 9)));
        recorder.Add(RecordedEvent.Button(T(2), MouseButton.Right, down: false, At(9, 9)));

        recorder.Finish(RecordingCut.LastPress)
            .Should().Equal(Wait(1), MouseDown(MouseButton.Right, At(9, 9)), Wait(1), MouseUp(MouseButton.Right, At(9, 9)));
    }

    [Fact]
    public void Stopping_with_Enter_on_Precisio_s_button_drops_that_key_press()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), Keys.A, down: true));
        recorder.Add(RecordedEvent.Key(T(2), new Key(0x0D), down: true));

        recorder.Finish(RecordingCut.LastPress).Should().Equal(Wait(1), Down(Keys.A));
    }

    [Fact]
    public void Stopping_from_a_menu_drops_the_right_click_that_opened_it_and_the_click_on_the_item()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), Keys.A, down: true));
        recorder.Add(RecordedEvent.Key(T(2), Keys.A, down: false));
        recorder.Add(RecordedEvent.Button(T(3), MouseButton.Right, down: true, At(900, 1000)));
        recorder.Add(RecordedEvent.Button(T(4), MouseButton.Right, down: false, At(900, 1000)));
        recorder.Add(RecordedEvent.Move(T(5), At(880, 960)));
        recorder.Add(RecordedEvent.Button(T(6), MouseButton.Left, down: true, At(880, 960)));
        recorder.Add(RecordedEvent.Button(T(7), MouseButton.Left, down: false, At(880, 960)));

        recorder.Finish(RecordingCut.MenuOpen).Should().Equal(Wait(1), Down(Keys.A), Wait(1), Up(Keys.A));
    }

    [Fact]
    public void Stopping_from_a_menu_opened_with_the_menu_key_drops_that_key_press()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Move(T(1), At(9, 9)));
        recorder.Add(RecordedEvent.Key(T(2), new Key(0x5D), down: true));
        recorder.Add(RecordedEvent.Key(T(3), new Key(0x5D), down: false));
        recorder.Add(RecordedEvent.Key(T(4), new Key(0x0D), down: true));

        recorder.Finish(RecordingCut.MenuOpen).Should().Equal(Wait(1), Move(At(9, 9)));
    }

    [Fact]
    public void Stopping_from_a_menu_keeps_right_clicks_before_the_last_one()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Button(T(1), MouseButton.Right, down: true, At(5, 5)));
        recorder.Add(RecordedEvent.Button(T(2), MouseButton.Right, down: false, At(5, 5)));
        recorder.Add(RecordedEvent.Button(T(3), MouseButton.Right, down: true, At(900, 1000)));

        recorder.Finish(RecordingCut.MenuOpen)
            .Should().Equal(Wait(1), MouseDown(MouseButton.Right, At(5, 5)), Wait(1), MouseUp(MouseButton.Right, At(5, 5)));
    }

    [Fact]
    public void Stopping_from_a_menu_with_no_press_that_opened_it_drops_the_last_press()
    {
        MacroRecorder recorder = Recorder();
        recorder.Add(RecordedEvent.Key(T(1), Keys.A, down: true));
        recorder.Add(RecordedEvent.Button(T(2), MouseButton.Left, down: true, At(9, 9)));

        recorder.Finish(RecordingCut.MenuOpen).Should().Equal(Wait(1), Down(Keys.A));
    }
}
