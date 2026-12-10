using FluentAssertions;
using Precisio.Core.Input;
using Precisio.Core.Tests.Fakes;

namespace Precisio.Core.Tests.Input;

public class CountingInputSimulatorTests
{
    [Fact]
    public void Forwards_each_click_unchanged()
    {
        var inner = new RecordingInputSimulator(new FakeClock(TimeSpan.Zero));
        var counting = new CountingInputSimulator(inner);

        counting.Click(MouseButton.Right, 2, new ScreenPoint(5, 6));

        inner.Clicks.Should().ContainSingle()
            .Which.Should().Be(new RecordedClick(TimeSpan.Zero, MouseButton.Right, 2, new ScreenPoint(5, 6)));
    }

    [Fact]
    public void Counts_calls_so_a_double_click_counts_once()
    {
        var counting = new CountingInputSimulator(new RecordingInputSimulator(new FakeClock(TimeSpan.Zero)));

        counting.Click(MouseButton.Left, 2, null);
        counting.Click(MouseButton.Left, 1, null);

        counting.Count.Should().Be(2);
    }

    [Fact]
    public void Click_that_Windows_rejected_is_not_counted()
    {
        var counting = new CountingInputSimulator(new RejectingInputSimulator());

        counting.Invoking(c => c.Click(MouseButton.Left, 1, null)).Should().Throw<InputInjectionFailedException>();

        counting.Count.Should().Be(0);
    }

    private sealed class RejectingInputSimulator : IInputSimulator
    {
        public void Click(MouseButton button, int clickCount, ScreenPoint? at) =>
            throw new InputInjectionFailedException("rejected");
    }
}
