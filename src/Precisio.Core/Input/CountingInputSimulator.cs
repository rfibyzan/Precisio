namespace Precisio.Core.Input;

/// <summary>
/// Counts the clicks Windows accepted, so a UI thread can show progress while another thread clicks.
/// </summary>
public sealed class CountingInputSimulator(IInputSimulator inner) : IInputSimulator
{
    private int _count;

    /// <summary>Clicks accepted so far; a double click counts once. Safe to read from any thread.</summary>
    public int Count => Volatile.Read(ref _count);

    public void Click(MouseButton button, int clickCount, ScreenPoint? at)
    {
        inner.Click(button, clickCount, at);
        Interlocked.Increment(ref _count);
    }
}
