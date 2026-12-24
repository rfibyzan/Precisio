namespace Precisio.Core.Windowing;

/// <param name="Time">The message time in milliseconds, which wraps around.</param>
public readonly record struct ClickPoint(int X, int Y, uint Time);

public static class DoubleClick
{
    /// <summary>
    /// Whether <paramref name="second"/> makes a double click with <paramref name="first"/> by the rule Windows uses:
    /// within the time, and inside a box of the given size centred on the first click.
    /// </summary>
    public static bool Completes(ClickPoint first, ClickPoint second, uint maxMs, int width, int height) =>
        unchecked(second.Time - first.Time) <= maxMs
        && Math.Abs(second.X - first.X) <= width / 2
        && Math.Abs(second.Y - first.Y) <= height / 2;
}
