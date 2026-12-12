namespace Precisio.Core.Windowing;

/// <summary>
/// Keyboard movement in a popup menu, as Windows menus do it: Up and Down wrap around, Page Up and Page Down stop
/// at the ends, and entries that can't be chosen are skipped. Every method returns an entry index, or -1 when
/// no entry can be chosen.
/// </summary>
public static class MenuNavigation
{
    public static int First(IReadOnlyList<bool> enabled) => Scan(enabled, 0, 1);

    public static int Last(IReadOnlyList<bool> enabled) => Scan(enabled, enabled.Count - 1, -1);

    /// <param name="current">The highlighted entry, or -1 for none.</param>
    /// <param name="direction">1 for Down, -1 for Up.</param>
    public static int Step(IReadOnlyList<bool> enabled, int current, int direction)
    {
        if (current < 0)
        {
            return direction > 0 ? First(enabled) : Last(enabled);
        }

        int count = enabled.Count;
        for (int moved = 1; moved <= count; moved++)
        {
            int index = ((current + direction * moved) % count + count) % count;
            if (enabled[index])
            {
                return index;
            }
        }

        return -1;
    }

    /// <param name="current">The highlighted entry, or -1 for none.</param>
    /// <param name="direction">1 for Page Down, -1 for Page Up.</param>
    /// <param name="pageSize">How many entries one page holds.</param>
    public static int Page(IReadOnlyList<bool> enabled, int current, int direction, int pageSize)
    {
        if (current < 0)
        {
            return direction > 0 ? First(enabled) : Last(enabled);
        }

        int target = Math.Clamp(current + direction * Math.Max(1, pageSize), 0, enabled.Count - 1);
        int onward = Scan(enabled, target, direction);
        return onward >= 0 ? onward : Scan(enabled, target, -direction);
    }

    /// <summary>The next entry after <paramref name="current"/> whose text starts with the typed letter.</summary>
    public static int ByLetter(IReadOnlyList<string> texts, IReadOnlyList<bool> enabled, int current, char letter)
    {
        char wanted = char.ToUpperInvariant(letter);
        int count = enabled.Count;
        for (int moved = 1; moved <= count; moved++)
        {
            int index = ((current + moved) % count + count) % count;
            if (enabled[index] && texts[index].Length > 0 && char.ToUpperInvariant(texts[index][0]) == wanted)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>The first enabled entry from <paramref name="start"/> on in <paramref name="direction"/>.</summary>
    private static int Scan(IReadOnlyList<bool> enabled, int start, int direction)
    {
        for (int index = start; index >= 0 && index < enabled.Count; index += direction)
        {
            if (enabled[index])
            {
                return index;
            }
        }

        return -1;
    }
}
