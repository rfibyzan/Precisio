using Precisio.Core.Input;

namespace Precisio.Core.Tests.Fakes;

public sealed record RecordedClick(TimeSpan At, MouseButton Button, int ClickCount, ScreenPoint? Position);

public sealed class RecordingInputSimulator(FakeClock clock) : IInputSimulator
{
    public List<RecordedClick> Clicks { get; } = [];

    /// <summary>Runs after each click with the number of clicks so far.</summary>
    public Action<int>? AfterClick { get; set; }

    public void Click(MouseButton button, int clickCount, ScreenPoint? at)
    {
        Clicks.Add(new RecordedClick(clock.Now, button, clickCount, at));
        AfterClick?.Invoke(Clicks.Count);
    }
}
