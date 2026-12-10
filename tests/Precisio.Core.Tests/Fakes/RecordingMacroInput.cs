using Precisio.Core.Input;
using Precisio.Core.Macros;

namespace Precisio.Core.Tests.Fakes;

/// <summary>Logs every input call as readable text with the fake time it happened at.</summary>
public sealed class RecordingMacroInput(FakeClock clock) : IMacroInput
{
    public List<(TimeSpan At, string Call)> Log { get; } = [];

    /// <summary>Runs after each successful call with the number of calls so far.</summary>
    public Action<int>? AfterCall { get; set; }

    /// <summary>Makes the given call (1-based) throw after it is logged.</summary>
    public (int CallNumber, Exception Error)? ThrowOnCall { get; set; }

    /// <summary>More calls (1-based) that throw after they are logged.</summary>
    public Dictionary<int, Exception> Failures { get; } = [];

    public void Click(MouseButton button, int clickCount, ScreenPoint? at) => Record($"Click {button} {clickCount} {Point(at)}");

    public void MoveTo(ScreenPoint to) => Record($"MoveTo {Point(to)}");

    public void MouseDown(MouseButton button, ScreenPoint? at) => Record($"MouseDown {button} {Point(at)}");

    public void MouseUp(MouseButton button, ScreenPoint? at) => Record($"MouseUp {button} {Point(at)}");

    public void Scroll(ScrollDirection direction, int ticks, ScreenPoint? at) => Record($"Scroll {direction} {ticks} {Point(at)}");

    public void KeysDown(IReadOnlyList<Key> keys) => Record($"KeysDown {string.Join(",", keys)}");

    public void KeysUp(IReadOnlyList<Key> keys) => Record($"KeysUp {string.Join(",", keys)}");

    public void PressKeys(KeyChord chord) => Record($"PressKeys {chord}");

    public void TypeText(string text) => Record($"TypeText {text}");

    private static string Point(ScreenPoint? point) => point is { } p ? $"{p.X},{p.Y}" : "-";

    private void Record(string call)
    {
        Log.Add((clock.Now, call));
        if (ThrowOnCall is { } failure && failure.CallNumber == Log.Count)
        {
            throw failure.Error;
        }

        if (Failures.TryGetValue(Log.Count, out Exception? error))
        {
            throw error;
        }

        AfterCall?.Invoke(Log.Count);
    }
}
