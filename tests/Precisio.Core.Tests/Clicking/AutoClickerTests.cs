using FluentAssertions;
using Precisio.Core.Clicking;
using Precisio.Core.Input;
using Precisio.Core.Tests.Fakes;

namespace Precisio.Core.Tests.Clicking;

public class AutoClickerTests
{
    private static TimeSpan Ms(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private readonly FakeClock _clock = new(Ms(100));
    private readonly RecordingInputSimulator _input;

    public AutoClickerTests() => _input = new RecordingInputSimulator(_clock);

    private Task<int> Run(AutoClickerSettings settings, IRandomSource? random = null, CancellationToken cancellationToken = default) =>
        new AutoClicker(_input, _clock, random ?? new SequenceRandomSource())
            .RunAsync(settings, cancellationToken);

    private IEnumerable<TimeSpan> ClickTimes => _input.Clicks.Select(c => c.At);

    [Fact]
    public async Task First_click_is_immediate_and_the_rest_follow_the_interval()
    {
        await Run(new AutoClickerSettings { Interval = Ms(10), RepeatCount = 5 });

        ClickTimes.Should().Equal(Ms(100), Ms(110), Ms(120), Ms(130), Ms(140));
    }

    [Fact]
    public async Task Time_spent_clicking_does_not_accumulate_into_drift()
    {
        _input.AfterClick = _ => _clock.Advance(Ms(3));

        await Run(new AutoClickerSettings { Interval = Ms(10), RepeatCount = 4 });

        ClickTimes.Should().Equal(Ms(100), Ms(110), Ms(120), Ms(130));
    }

    [Fact]
    public async Task Stops_after_the_repeat_count_and_reports_it()
    {
        var clicks = await Run(new AutoClickerSettings { Interval = Ms(1), RepeatCount = 3 });

        clicks.Should().Be(3);
        _input.Clicks.Should().HaveCount(3);
    }

    [Fact]
    public async Task Without_a_repeat_count_runs_until_cancelled()
    {
        using var stop = new CancellationTokenSource();
        _input.AfterClick = count => { if (count == 50) stop.Cancel(); };

        var clicks = await Run(new AutoClickerSettings { Interval = Ms(1) }, cancellationToken: stop.Token);

        clicks.Should().Be(50);
    }

    [Fact]
    public async Task After_a_stall_resumes_from_now_instead_of_bursting_missed_clicks()
    {
        _input.AfterClick = count => { if (count == 3) _clock.Advance(Ms(1000)); };

        await Run(new AutoClickerSettings { Interval = Ms(10), RepeatCount = 5 });

        ClickTimes.Should().Equal(Ms(100), Ms(110), Ms(120), Ms(1120), Ms(1130));
    }

    [Fact]
    public async Task Sends_the_chosen_button_and_click_type()
    {
        await Run(new AutoClickerSettings
        {
            Interval = Ms(10),
            RepeatCount = 1,
            Button = MouseButton.Right,
            ClickType = ClickType.Double,
        });

        _input.Clicks.Should().ContainSingle()
            .Which.Should().Be(new RecordedClick(Ms(100), MouseButton.Right, 2, null));
    }

    [Fact]
    public async Task Clicks_at_the_fixed_position_when_one_is_set()
    {
        await Run(new AutoClickerSettings { Interval = Ms(10), RepeatCount = 2, FixedPosition = new ScreenPoint(500, 300) });

        _input.Clicks.Select(c => c.Position).Should().Equal(new ScreenPoint(500, 300), new ScreenPoint(500, 300));
    }

    [Fact]
    public async Task Interval_jitter_offsets_each_click_without_accumulating()
    {
        // offset = (r * 2 - 1) * jitter: 0.5 -> 0 ms, 0.75 -> +2 ms, 0.25 -> -2 ms
        var random = new SequenceRandomSource(0.5, 0.75, 0.25);

        await Run(new AutoClickerSettings { Interval = Ms(100), RepeatCount = 3, IntervalJitter = Ms(4) }, random);

        ClickTimes.Should().Equal(Ms(100), Ms(202), Ms(298));
    }

    [Fact]
    public async Task Position_jitter_stays_within_the_radius()
    {
        // x draws 0.0 -> -5 px, y draws 0.999 -> +5 px
        var random = new SequenceRandomSource(0.0, 0.999);

        await Run(new AutoClickerSettings
        {
            Interval = Ms(10),
            RepeatCount = 1,
            FixedPosition = new ScreenPoint(500, 300),
            PositionJitter = 5,
        }, random);

        _input.Clicks.Single().Position.Should().Be(new ScreenPoint(495, 305));
    }

    [Fact]
    public async Task Invalid_settings_are_rejected_before_any_click()
    {
        var act = () => Run(new AutoClickerSettings { Interval = TimeSpan.Zero });

        await act.Should().ThrowAsync<ArgumentException>();
        _input.Clicks.Should().BeEmpty();
    }
}
