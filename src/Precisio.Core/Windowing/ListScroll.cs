namespace Precisio.Core.Windowing;

/// <summary>How far a list is scrolled, the same along either axis.</summary>
public static class ListScroll
{
    /// <summary>
    /// The offset nearest to <paramref name="offset"/> that shows everything from <paramref name="start"/> to
    /// <paramref name="end"/>, or its start when the view is smaller than that.
    /// </summary>
    /// <param name="view">The visible length.</param>
    public static int Reveal(int offset, int view, int start, int end) => Math.Min(Math.Max(offset, end - view), start);
}
