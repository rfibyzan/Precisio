using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>One entry of a <see cref="PopupMenu"/>.</summary>
/// <param name="Shortcut">Shown at the right edge in muted text, e.g. "Ctrl+D".</param>
/// <param name="SeparatorAbove">A line between this entry and the one before it.</param>
internal readonly record struct MenuItem(string Text, string? Shortcut, bool Enabled, bool Checked, bool SeparatorAbove);

/// <summary>
/// A dropdown menu drawn with the palette, in place of the Windows menu, which stays light in dark mode. The
/// entries live in an owner-drawn LISTBOX, so the keyboard focus and screen readers see a real list; the menu's
/// own message loop moves the highlight the way Windows menus do (<see cref="MenuNavigation"/>) and closes on a
/// choice, Esc, Alt, a click outside, or switching away.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class PopupMenu : Window
{
    private const string ClassName = "Precisio.PopupMenu";
    private const int ListId = 1;
    private const int ItemHeight = 32;
    private const int SeparatorHeight = 9;
    private const int Padding = 4;

    /// <summary>A long menu, like the key list, scrolls past this height instead of reaching the screen's edge.</summary>
    private const int MaxHeight = 400;

    private const uint LBS_OWNERDRAWVARIABLE = 0x0020;
    private const uint LBS_HASSTRINGS = 0x0040;
    private const uint LBS_NOINTEGRALHEIGHT = 0x0100;
    private const uint LB_ADDSTRING = 0x0180;
    private const uint LB_SETCURSEL = 0x0186;
    private const uint LB_GETCURSEL = 0x0188;
    private const uint LB_GETITEMRECT = 0x0198;
    private const uint LB_ITEMFROMPOINT = 0x01A9;
    private const uint WM_CTLCOLORLISTBOX = 0x0134;
    private const uint WM_MEASUREITEM = 0x002C;

    private const ushort VK_TAB = 0x09;
    private const ushort VK_RETURN = 0x0D;
    private const ushort VK_ESCAPE = 0x1B;
    private const ushort VK_SPACE = 0x20;
    private const ushort VK_PRIOR = 0x21;
    private const ushort VK_NEXT = 0x22;
    private const ushort VK_END = 0x23;
    private const ushort VK_HOME = 0x24;
    private const ushort VK_LEFT = 0x25;
    private const ushort VK_UP = 0x26;
    private const ushort VK_RIGHT = 0x27;
    private const ushort VK_DOWN = 0x28;

    private static bool s_registered;

    private readonly MenuItem[] _items;
    private readonly bool[] _enabled;
    private readonly string[] _texts;
    private readonly Palette _palette;
    private readonly Fonts _fonts;
    private readonly uint _dpi;
    private readonly bool _hasChecks;
    private HWND _list;
    private bool _ownBorder;
    private int _pageSize = 1;
    private bool _done;
    private int _chosen = -1;

    private PopupMenu(MenuItem[] items, Palette palette, Fonts fonts)
    {
        _items = items;
        _palette = palette;
        _fonts = fonts;
        _dpi = fonts.Dpi;
        _enabled = new bool[items.Length];
        _texts = new string[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            _enabled[i] = items[i].Enabled;
            _texts[i] = items[i].Text;
            _hasChecks |= items[i].Checked;
        }
    }

    /// <summary>The menu open now, so its owner's title bar can keep looking active.</summary>
    public static HWND OpenHandle { get; private set; }

    /// <summary>Opens the menu with its top-left corner at a screen point and waits for a choice.</summary>
    /// <param name="flipBottom">Where the menu's bottom edge goes when it does not fit below <paramref name="y"/>:
    /// the top of the button it drops from, or the point itself.</param>
    /// <param name="minWidth">At least this wide, e.g. as wide as the button it drops from.</param>
    /// <param name="initial">The entry highlighted first, or -1 for none.</param>
    /// <param name="modal">Runs the menu's loop, so hotkeys do not start a run meanwhile.</param>
    /// <returns>The chosen entry's index, or -1 when the menu was closed without a choice.</returns>
    public static int Show(HWND owner, MenuItem[] items, int x, int y, int flipBottom, int minWidth, int initial,
        Palette palette, Fonts fonts, Func<Func<int>, int> modal)
    {
        if (items.Length == 0)
        {
            return -1;
        }

        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor, WNDCLASS_STYLES.CS_DROPSHADOW);
            s_registered = true;
        }

        HWND focus = PInvoke.GetFocus();
        var menu = new PopupMenu(items, palette, fonts);
        menu.Open(owner, x, y, flipBottom, minWidth, initial);
        try
        {
            return modal(menu.Loop);
        }
        finally
        {
            OpenHandle = default;
            PInvoke.DestroyWindow(menu.Handle);

            // Windows menus leave the focus where it was; this one took it for its list.
            if (!focus.IsNull && PInvoke.GetForegroundWindow() == owner && PInvoke.IsWindowVisible(focus))
            {
                PInvoke.SetFocus(focus);
            }
        }
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private int HeightOf(int index) =>
        S(ItemHeight) + (_items[index].SeparatorAbove ? S(SeparatorHeight) : 0);

    private int TextLeft => _hasChecks ? S(32) : S(8);

    private void Open(HWND owner, int x, int y, int flipBottom, int minWidth, int initial)
    {
        // Size: the widest entry, and every entry's height.
        int contentWidth = 0;
        int contentHeight = 0;
        HDC measureDc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(measureDc);
        try
        {
            for (int i = 0; i < _items.Length; i++)
            {
                int width = TextLeft + measure.MeasureWidth(_items[i].Text, _fonts.Body) + S(8);
                if (_items[i].Shortcut is { } shortcut)
                {
                    width += S(24) + measure.MeasureWidth(shortcut, _fonts.Small);
                }

                contentWidth = Math.Max(contentWidth, width);
                contentHeight += HeightOf(i);
            }
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(measureDc);
        }

        // Place: below the point when it fits, else wherever there is more room, scrolling if needed.
        var monitorInfo = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        HMONITOR monitor = PInvoke.MonitorFromPoint(new System.Drawing.Point(x, y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        PInvoke.GetMonitorInfo(monitor, &monitorInfo);
        RECT work = monitorInfo.rcWork;
        int frame = 2 * S(Padding);
        int outerHeight = Math.Min(contentHeight + frame, S(MaxHeight));
        int below = work.bottom - y;
        int above = flipBottom - work.top;
        int height;
        int top;
        if (outerHeight <= below || below >= above)
        {
            height = Math.Min(outerHeight, below);
            top = y;
        }
        else
        {
            height = Math.Min(outerHeight, above);
            top = flipBottom - height;
        }

        int listHeight = height - frame;
        bool scrolls = listHeight < contentHeight;
        int scrollBar = scrolls ? PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXVSCROLL, _dpi) : 0;
        int outerWidth = Math.Max(minWidth, contentWidth + scrollBar + frame);
        int left = Math.Max(work.left, Math.Min(x, work.right - outerWidth));
        _pageSize = Math.Max(1, listHeight / S(ItemHeight));

        Create(ClassName, string.Empty, WINDOW_STYLE.WS_POPUP, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            left, top, outerWidth, height, owner);

        // Windows 11 rounds the corners and draws the border; older Windows gets a square border from Paint.
        int corners = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUNDSMALL;
        if (PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(int)).Succeeded)
        {
            uint border = _palette.Border.ColorRef;
            PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &border, sizeof(uint));
        }
        else
        {
            _ownBorder = true;
        }

        _list = CreateChild("LISTBOX", string.Empty,
            WINDOW_STYLE.WS_VSCROLL | (WINDOW_STYLE)(LBS_OWNERDRAWVARIABLE | LBS_HASSTRINGS | LBS_NOINTEGRALHEIGHT),
            Handle, ListId);
        PInvoke.SetWindowTheme(_list, _palette.IsDark ? "DarkMode_Explorer" : "Explorer", (string?)null);
        PInvoke.SetWindowPos(_list, default, S(Padding), S(Padding), outerWidth - frame, listHeight,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        foreach (string text in _texts)
        {
            fixed (char* chars = text)
            {
                PInvoke.SendMessage(_list, LB_ADDSTRING, 0, (nint)chars);
            }
        }

        // As with Windows menus, nothing is highlighted until the pointer or an arrow key moves, except a Select's value.
        if (initial >= 0 && initial < _items.Length && _enabled[initial])
        {
            Highlight(initial);
        }

        OpenHandle = Handle;
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(Handle);
        PInvoke.SetFocus(_list);
    }

    private int Loop()
    {
        MSG message;
        while (!_done)
        {
            BOOL got = PInvoke.GetMessage(&message, default, 0, 0);
            if (got <= 0)
            {
                // WM_QUIT (or a broken loop): close, and leave the quit for the main loop to see.
                if (got == 0)
                {
                    PInvoke.PostQuitMessage((int)message.wParam.Value);
                }

                Close(-1);
                break;
            }

            if (Program.IsOwnSyntheticClick(message.message) || Filter(in message))
            {
                continue;
            }

            PInvoke.TranslateMessage(&message);
            PInvoke.DispatchMessage(&message);
        }

        return _chosen;
    }

    /// <returns><c>true</c> when the menu handled the message and it must not be dispatched.</returns>
    private bool Filter(in MSG message)
    {
        bool onList = message.hwnd == _list;
        bool inside = onList || message.hwnd == Handle;
        switch (message.message)
        {
            case PInvoke.WM_LBUTTONDOWN:
            case PInvoke.WM_RBUTTONDOWN:
            case PInvoke.WM_MBUTTONDOWN:
            case PInvoke.WM_XBUTTONDOWN:
            case PInvoke.WM_LBUTTONDBLCLK:
            case PInvoke.WM_RBUTTONDBLCLK:
            case PInvoke.WM_NCLBUTTONDOWN:
            case PInvoke.WM_NCRBUTTONDOWN:
            case PInvoke.WM_NCMBUTTONDOWN:
                if (!inside)
                {
                    // A click elsewhere in Precisio closes the menu and does nothing else, as with Windows menus.
                    Close(-1);
                    return true;
                }

                // The list's scroll bar is its non-client area: let it scroll. A click on an entry counts on release.
                return message.message is not (PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCRBUTTONDOWN or PInvoke.WM_NCMBUTTONDOWN);

            case PInvoke.WM_LBUTTONUP:
            case PInvoke.WM_RBUTTONUP:
                if (onList && ItemAt(message.lParam) is var picked and >= 0)
                {
                    Close(picked);
                }

                return inside;

            case PInvoke.WM_MOUSEMOVE when onList:
                if (ItemAt(message.lParam) is var hovered and >= 0)
                {
                    Highlight(hovered);
                }

                return true;

            case PInvoke.WM_KEYDOWN when inside:
                return Key((ushort)message.wParam.Value);

            case PInvoke.WM_SYSKEYDOWN:
                // Alt or F10 closes a Windows menu too.
                Close(-1);
                return true;

            case PInvoke.WM_CHAR when inside:
                int match = MenuNavigation.ByLetter(_texts, _enabled, Current, (char)message.wParam.Value);
                if (match >= 0)
                {
                    Highlight(match);
                }

                return true;

            default:
                return false;
        }
    }

    /// <returns><c>true</c> when the key was the menu's; other keys go on, so letters become WM_CHAR.</returns>
    private bool Key(ushort key)
    {
        switch (key)
        {
            case VK_ESCAPE:
                Close(-1);
                return true;
            case VK_RETURN:
            case VK_SPACE:
                if (Current >= 0 && _enabled[Current])
                {
                    Close(Current);
                }

                return true;
            case VK_UP:
            case VK_DOWN:
                Highlight(MenuNavigation.Step(_enabled, Current, key == VK_DOWN ? 1 : -1));
                return true;
            case VK_HOME:
                Highlight(MenuNavigation.First(_enabled));
                return true;
            case VK_END:
                Highlight(MenuNavigation.Last(_enabled));
                return true;
            case VK_PRIOR:
            case VK_NEXT:
                Highlight(MenuNavigation.Page(_enabled, Current, key == VK_NEXT ? 1 : -1, _pageSize));
                return true;
            case VK_TAB:
            case VK_LEFT:
            case VK_RIGHT:
                return true;
            default:
                return false;
        }
    }

    private int Current => (int)PInvoke.SendMessage(_list, LB_GETCURSEL, 0, 0).Value;

    private void Highlight(int index)
    {
        if (index >= 0 && index != Current)
        {
            PInvoke.SendMessage(_list, LB_SETCURSEL, (nuint)index, 0);
        }
    }

    /// <returns>The entry under a point in the list's client area that can be chosen, or -1.</returns>
    private int ItemAt(LPARAM point)
    {
        nint result = PInvoke.SendMessage(_list, LB_ITEMFROMPOINT, 0, point).Value;
        int index = (int)(result & 0xFFFF);
        if ((result >> 16 & 0xFFFF) != 0 || index >= _items.Length || !_enabled[index])
        {
            return -1;
        }

        // The separator above an entry belongs to its row, but pointing at it picks nothing.
        RECT row;
        PInvoke.SendMessage(_list, LB_GETITEMRECT, (nuint)index, (nint)(&row));
        int y = (short)((point.Value >> 16) & 0xFFFF);
        return _items[index].SeparatorAbove && y < row.top + S(SeparatorHeight) ? -1 : index;
    }

    private void Close(int choice)
    {
        if (!_done)
        {
            _chosen = choice;
            _done = true;
        }
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WM_MEASUREITEM:
            {
                var item = (MEASUREITEMSTRUCT*)lParam.Value;
                if (item->itemID < _items.Length)
                {
                    item->itemHeight = (uint)HeightOf((int)item->itemID);
                }

                return (LRESULT)1;
            }

            case PInvoke.WM_DRAWITEM:
                DrawItem((DRAWITEMSTRUCT*)lParam.Value);
                return (LRESULT)1;

            case WM_CTLCOLORLISTBOX:
                PInvoke.SetDCBrushColor((HDC)(nint)wParam.Value, (COLORREF)_palette.Background.ColorRef);
                return (LRESULT)(nint)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.DC_BRUSH).Value;

            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_ACTIVATE when (wParam.Value & 0xFFFF) == PInvoke.WA_INACTIVE:
            case PInvoke.WM_CANCELMODE:
                Close(-1);
                break;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private void Paint()
    {
        HDC dc = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        using (var canvas = new Canvas(dc))
        {
            canvas.Fill(client, _palette.Background);
            if (_ownBorder)
            {
                float r = client.right - 0.5f;
                float b = client.bottom - 0.5f;
                canvas.Line(0.5f, 0.5f, r, 0.5f, 1, _palette.Border);
                canvas.Line(r, 0.5f, r, b, 1, _palette.Border);
                canvas.Line(r, b, 0.5f, b, 1, _palette.Border);
                canvas.Line(0.5f, b, 0.5f, 0.5f, 1, _palette.Border);
            }
        }

        PInvoke.EndPaint(Handle, &paint);
    }

    private void DrawItem(DRAWITEMSTRUCT* item)
    {
        if ((int)item->itemID < 0 || item->itemID >= _items.Length)
        {
            return;
        }

        RECT bounds = item->rcItem;
        int width = bounds.right - bounds.left;
        int height = bounds.bottom - bounds.top;
        HDC dc = PInvoke.CreateCompatibleDC(item->hDC);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(item->hDC, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);
        var canvas = new Canvas(dc);
        try
        {
            MenuItem entry = _items[item->itemID];
            bool highlighted = ((uint)item->itemState & Native.ODS_SELECTED) != 0 && entry.Enabled;
            PaintItem(ref canvas, entry, new RECT { right = width, bottom = height }, highlighted);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(item->hDC, bounds.left, bounds.top, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
    }

    private void PaintItem(ref Canvas canvas, MenuItem entry, RECT rect, bool highlighted)
    {
        Palette p = _palette;
        canvas.Fill(rect, p.Background);
        if (entry.SeparatorAbove)
        {
            float line = rect.top + S(SeparatorHeight) / 2f;
            canvas.Line(rect.left, line, rect.right, line, Math.Max(1, S(1)), p.Border);
            rect.top += S(SeparatorHeight);
        }

        if (highlighted)
        {
            canvas.FillRounded(rect, S(4), p.Muted);
        }

        Rgb ink = entry.Enabled ? p.Foreground : p.Foreground.Over(p.Background, 0.5);
        if (entry.Checked)
        {
            float cx = rect.left + S(16);
            float cy = (rect.top + rect.bottom) / 2f;
            float stroke = Math.Max(1.25f, S(1) * 1.5f);
            canvas.Line(cx - S(5), cy, cx - S(2), cy + S(3), stroke, ink);
            canvas.Line(cx - S(2), cy + S(3), cx + S(5), cy - S(4), stroke, ink);
        }

        int right = rect.right - S(8);
        if (entry.Shortcut is { } shortcut)
        {
            RECT keys = rect;
            keys.right = right;
            canvas.Label(shortcut, keys, _fonts.Small, entry.Enabled ? p.MutedForeground : ink, DRAW_TEXT_FORMAT.DT_RIGHT);
            right -= canvas.MeasureWidth(shortcut, _fonts.Small) + S(24);
        }

        RECT text = rect;
        text.left += TextLeft;
        text.right = right;
        canvas.Label(entry.Text, text, _fonts.Body, ink);
    }
}
