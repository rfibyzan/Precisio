namespace Precisio.Core.Windowing;

/// <summary>A part of a window with a custom title bar, as the window manager needs to know it.</summary>
public enum WindowArea
{
    /// <summary>The window's content.</summary>
    Client,

    /// <summary>Drags the window; double-click maximizes a resizable one.</summary>
    Caption,

    /// <summary>Resizes from the top edge.</summary>
    Top,

    /// <summary>Resizes from the top-left corner.</summary>
    TopLeft,

    /// <summary>Resizes from the top-right corner.</summary>
    TopRight,
}

/// <summary>
/// Decides which part of the window a point in the client area belongs to, when the client area covers the caption.
/// The side and bottom edges stay in the native frame; title buttons are child windows and never reach this.
/// </summary>
public static class TitleBarHitTest
{
    /// <summary>Which part of the window a point in its client area is in.</summary>
    /// <param name="x">Client coordinates, physical pixels.</param>
    /// <param name="y">Client coordinates, physical pixels.</param>
    /// <param name="width">Client width, physical pixels.</param>
    /// <param name="titleBarHeight">Title bar height, physical pixels.</param>
    /// <param name="resizeBorder">Height of the top resize band, physical pixels; corners are twice as wide.</param>
    /// <param name="resizable">Whether the window can be resized.</param>
    /// <param name="maximized">Whether the window is maximized.</param>
    public static WindowArea Classify(int x, int y, int width, int titleBarHeight, int resizeBorder,
        bool resizable, bool maximized)
    {
        if (y >= titleBarHeight)
        {
            return WindowArea.Client;
        }

        if (!resizable || maximized || y >= resizeBorder)
        {
            return WindowArea.Caption;
        }

        int corner = 2 * resizeBorder;
        if (x < corner)
        {
            return WindowArea.TopLeft;
        }

        return x >= width - corner ? WindowArea.TopRight : WindowArea.Top;
    }
}
