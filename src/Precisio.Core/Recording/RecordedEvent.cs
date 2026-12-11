using Precisio.Core.Input;

namespace Precisio.Core.Recording;

public enum RecordedKind
{
    Move,
    ButtonDown,
    ButtonUp,
    Wheel,
    HorizontalWheel,
    KeyDown,
    KeyUp,
}

/// <summary>One input event as a low-level hook saw it, copied out of the hook callback as it was.</summary>
/// <param name="Timestamp">When the callback ran, in <c>Stopwatch</c> ticks.</param>
/// <param name="At">Where the cursor was, in physical screen pixels; unused for keys.</param>
/// <param name="Data">
/// The <see cref="MouseButton"/> for a button, the signed wheel delta for a wheel (120 a notch; positive is up or
/// right), the virtual key for a key.
/// </param>
/// <param name="IsFromPrecisio">The event carries <see cref="InputTag"/>: Precisio sent it itself.</param>
public readonly record struct RecordedEvent(RecordedKind Kind, long Timestamp, ScreenPoint At, int Data, bool IsFromPrecisio = false)
{
    public static RecordedEvent Move(long timestamp, ScreenPoint at) => new(RecordedKind.Move, timestamp, at, 0);

    public static RecordedEvent Button(long timestamp, MouseButton button, bool down, ScreenPoint at) =>
        new(down ? RecordedKind.ButtonDown : RecordedKind.ButtonUp, timestamp, at, (int)button);

    public static RecordedEvent Wheel(long timestamp, bool horizontal, int delta, ScreenPoint at) =>
        new(horizontal ? RecordedKind.HorizontalWheel : RecordedKind.Wheel, timestamp, at, delta);

    public static RecordedEvent Key(long timestamp, Key key, bool down) =>
        new(down ? RecordedKind.KeyDown : RecordedKind.KeyUp, timestamp, default, key.VirtualKey);
}
