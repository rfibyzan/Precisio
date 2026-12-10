namespace Precisio.Core.Input;

public static class AbsoluteCoordinates
{
    public const int Max = 65535;

    /// <summary>
    /// Converts a pixel to the normalized space of <c>MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK</c>.
    /// Rounds up so that Windows' reverse mapping (n * size / 65536, rounded down) lands on the same pixel
    /// rather than the one before it.
    /// </summary>
    public static NormalizedPoint Normalize(ScreenPoint point, VirtualScreen screen) =>
        new(Axis(point.X - screen.Left, screen.Width), Axis(point.Y - screen.Top, screen.Height));

    private static int Axis(int offset, int size)
    {
        long normalized = ((long)offset * 65536 + size - 1) / size;
        return (int)Math.Clamp(normalized, 0, Max);
    }
}
