namespace Precisio.Core.Windowing;

public enum ListKey
{
    Up,
    Down,
    PageUp,
    PageDown,
    Home,
    End,
}

/// <summary>Which row a navigation key selects in a list that may have nothing selected.</summary>
public static class ListNavigation
{
    /// <param name="selected">The selected row, or -1: the key then starts at the end of the list it comes from.</param>
    /// <param name="page">How many rows one page holds.</param>
    /// <returns>The row to select, or -1 for an empty list.</returns>
    public static int Target(ListKey key, int selected, int count, int page)
    {
        int last = count - 1;
        if (selected < 0)
        {
            return count == 0 || key is ListKey.Up or ListKey.PageUp or ListKey.End ? last : 0;
        }

        int rows = Math.Max(1, page);
        int target = key switch
        {
            ListKey.Up => selected - 1,
            ListKey.Down => selected + 1,
            ListKey.PageUp => selected - rows,
            ListKey.PageDown => selected + rows,
            ListKey.Home => 0,
            ListKey.End => last,
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
        return Math.Clamp(target, 0, last);
    }
}
