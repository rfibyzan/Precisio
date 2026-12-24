using Windows.Win32;
using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>The menus Precisio opens: a Select button's choices, the editor's Add step and row menus.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal static class PopupChoice
{
    /// <param name="modal">Runs the menu's own message loop, so hotkeys do not start a run meanwhile.</param>
    /// <returns>The chosen value, or <paramref name="current"/> when the menu is closed without a choice.</returns>
    public static T Choose<T>(HWND owner, HWND anchor, (T Value, string Text)[] options, T current, Palette palette,
        Fonts fonts, Func<Func<int>, int> modal)
        where T : struct, Enum
    {
        var items = new string?[options.Length];
        var isChecked = new bool[options.Length];
        for (int i = 0; i < options.Length; i++)
        {
            items[i] = options[i].Text;
            isChecked[i] = EqualityComparer<T>.Default.Equals(options[i].Value, current);
        }

        int chosen = ChooseIndex(owner, anchor, items, isChecked, palette, fonts, modal);
        return chosen >= 0 ? options[chosen].Value : current;
    }

    /// <summary>Opens the menu under <paramref name="anchor"/>, at least as wide as it.</summary>
    /// <param name="items">The entries; <c>null</c> is a separator.</param>
    /// <returns>The index of the chosen entry, or -1 when the menu is closed without a choice.</returns>
    public static int ChooseIndex(HWND owner, HWND anchor, string?[] items, bool[] isChecked, Palette palette,
        Fonts fonts, Func<Func<int>, int> modal)
    {
        PInvoke.GetWindowRect(anchor, out RECT rect);
        int gap = Scale.By(4, fonts.Dpi);
        return Open(owner, rect.left, rect.bottom + gap, rect.top - gap, rect.right - rect.left, items, isChecked, null,
            palette, fonts, modal);
    }

    /// <summary>Opens the menu with its top-left corner at a screen point, e.g. under a row or at the mouse.</summary>
    /// <param name="items">The entries; <c>null</c> is a separator. A tab separates an entry from its shortcut.</param>
    /// <param name="isEnabled">Which entries can be chosen; <c>null</c> for all.</param>
    /// <returns>The index of the chosen entry, or -1 when the menu is closed without a choice.</returns>
    public static int ChooseIndexAt(HWND owner, int x, int y, string?[] items, bool[] isChecked, bool[]? isEnabled,
        Palette palette, Fonts fonts, Func<Func<int>, int> modal) =>
        Open(owner, x, y, y, 0, items, isChecked, isEnabled, palette, fonts, modal);

    private static int Open(HWND owner, int x, int y, int flipBottom, int minWidth, string?[] items, bool[] isChecked,
        bool[]? isEnabled, Palette palette, Fonts fonts, Func<Func<int>, int> modal)
    {
        // The menu has no separator entries: a separator becomes a line above the next entry.
        var entries = new List<MenuItem>(items.Length);
        var indexOf = new List<int>(items.Length);
        bool separator = false;
        int checkedCount = 0;
        int checkedEntry = -1;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] is not { } text)
            {
                separator = entries.Count > 0;
                continue;
            }

            int tab = text.IndexOf('\t');
            string? shortcut = tab >= 0 ? text[(tab + 1)..] : null;
            if (isChecked[i])
            {
                checkedCount++;
                checkedEntry = entries.Count;
            }

            entries.Add(new MenuItem(tab >= 0 ? text[..tab] : text, shortcut, isEnabled?[i] ?? true, isChecked[i], separator));
            indexOf.Add(i);
            separator = false;
        }

        // A Select's current value is highlighted first; a list of ticked modifiers starts at the top.
        int initial = checkedCount == 1 ? checkedEntry : -1;
        int chosen = PopupMenu.Show(owner, [.. entries], x, y, flipBottom, minWidth, initial, palette, fonts, modal);
        return chosen >= 0 ? indexOf[chosen] : -1;
    }
}
