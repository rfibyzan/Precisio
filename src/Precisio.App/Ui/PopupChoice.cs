using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>The menu a Select button opens below itself.</summary>
internal static unsafe class PopupChoice
{
    /// <param name="modal">Runs the menu's own message loop, so hotkeys do not start a run meanwhile.</param>
    /// <returns>The chosen value, or <paramref name="current"/> when the menu is closed without a choice.</returns>
    public static T Choose<T>(HWND owner, HWND anchor, (T Value, string Text)[] options, T current, uint dpi,
        Func<Func<int>, int> modal)
        where T : struct, Enum
    {
        var items = new string?[options.Length];
        var isChecked = new bool[options.Length];
        for (int i = 0; i < options.Length; i++)
        {
            items[i] = options[i].Text;
            isChecked[i] = EqualityComparer<T>.Default.Equals(options[i].Value, current);
        }

        int chosen = ChooseIndex(owner, anchor, items, isChecked, dpi, modal);
        return chosen >= 0 ? options[chosen].Value : current;
    }

    /// <param name="items">The entries; <c>null</c> is a separator.</param>
    /// <returns>The index of the chosen entry, or -1 when the menu is closed without a choice.</returns>
    public static int ChooseIndex(HWND owner, HWND anchor, string?[] items, bool[] isChecked, uint dpi,
        Func<Func<int>, int> modal)
    {
        PInvoke.GetWindowRect(anchor, out RECT rect);
        return ChooseIndexAt(owner, rect.left, rect.bottom + Scale.By(4, dpi), items, isChecked, null, modal);
    }

    /// <summary>Opens the menu with its top-left corner at a screen point, e.g. under a row or at the mouse.</summary>
    /// <param name="items">The entries; <c>null</c> is a separator. A tab separates an entry from its shortcut.</param>
    /// <param name="isEnabled">Which entries can be chosen; <c>null</c> for all.</param>
    /// <returns>The index of the chosen entry, or -1 when the menu is closed without a choice.</returns>
    public static int ChooseIndexAt(HWND owner, int x, int y, string?[] items, bool[] isChecked, bool[]? isEnabled,
        Func<Func<int>, int> modal)
    {
        HMENU menu = PInvoke.CreatePopupMenu();
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] is not { } text)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (PCWSTR)null);
                continue;
            }

            MENU_ITEM_FLAGS flags = MENU_ITEM_FLAGS.MF_STRING;
            if (isChecked[i])
            {
                flags |= MENU_ITEM_FLAGS.MF_CHECKED;
            }

            if (isEnabled is not null && !isEnabled[i])
            {
                flags |= MENU_ITEM_FLAGS.MF_GRAYED;
            }

            fixed (char* chars = text)
            {
                PInvoke.AppendMenu(menu, flags, (nuint)(i + 1), chars);
            }
        }

        int chosen = modal(() => (int)PInvoke.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD, x, y, owner, null));
        PInvoke.DestroyMenu(menu);
        return chosen - 1;
    }
}
