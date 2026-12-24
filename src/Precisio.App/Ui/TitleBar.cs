using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Precisio.App.Resources;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>The buttons a <see cref="TitleBar"/> can show, in the order they appear from left to right.</summary>
[Flags]
internal enum TitleButtons
{
    None = 0,

    /// <summary>←, in the logo's place while <see cref="TitleBar.ShowBack"/>.</summary>
    Back = 16,
    Settings = 1,
    Pin = 2,
    Minimize = 4,
    Close = 8,
}

/// <summary>
/// The title bar Precisio draws in place of the Windows caption (docs/design/Precisio-UI.figcraft, "TitleBar").
/// The window keeps its native frame and style; <c>WM_NCCALCSIZE</c> removes only the caption, so drag, snap,
/// the system menu, the shadow and the Windows 11 corners still come from Windows.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class TitleBar
{
    /// <summary>Height in 96-DPI design pixels.</summary>
    public const int Height = 40;

    private const int ButtonSize = 28;
    private const int ButtonGap = 2;
    private const int RightPadding = 6;
    private const int LogoLeft = 14;
    private const int LogoSize = 18;
    private const int BackLeft = LogoLeft + (LogoSize - ButtonSize) / 2;
    private const int TextGap = 8;
    private const string UnsavedDot = " •";

    private static readonly bool s_windows11 = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Title buttons by window, for the subclass procedure. Windows live on the UI thread only.</summary>
    private static readonly Dictionary<nint, TitleBar> s_owners = [];

    private readonly HWND _window;
    private readonly bool _resizable;
    private readonly Action<TitleButtons> _onButton;
    private readonly List<(TitleButtons Kind, HWND Hwnd, int Id)> _buttons = [];
    private readonly HWND _tooltip;

    private HWND _hot;
    private bool _active = true;
    private bool _pinned;
    private bool _settingsActive;
    private bool _minimizesToTray;
    private bool _showBack;
    private uint _dpi = 96;
    private int _clientWidth;

    /// <summary>
    /// Creates the buttons as children of <paramref name="window"/>, in the order Back, Settings, Pin, Minimize, Close.
    /// Construct it before the window's other controls, because creation order is the Tab order.
    /// </summary>
    /// <param name="firstId">Control id of the first button; the others follow.</param>
    /// <param name="onButton">Called for Back, Settings and Pin. The title bar handles Minimize and Close itself.</param>
    public TitleBar(HWND window, TitleButtons buttons, bool resizable, int firstId, Action<TitleButtons> onButton)
    {
        _window = window;
        _resizable = resizable;
        _onButton = onButton;
        Title = string.Empty;

        _tooltip = CreateTooltip(window);
        int id = firstId;
        foreach (TitleButtons kind in new[]
        {
            TitleButtons.Back, TitleButtons.Settings, TitleButtons.Pin, TitleButtons.Minimize, TitleButtons.Close,
        })
        {
            if ((buttons & kind) != 0)
            {
                AddButton(kind, id++);
            }
        }
    }

    /// <summary>
    /// Makes Windows compute the frame again, now without the caption. Call once, after the window stores this
    /// object where its <c>OnMessage</c> passes <c>WM_NCCALCSIZE</c> to <see cref="TryHandleMessage"/>; the frame
    /// computed while the window was created still has the caption.
    /// </summary>
    public void ApplyFrame() =>
        PInvoke.SetWindowPos(_window, default, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    /// <summary>Drawn in Semibold after the logo.</summary>
    public string Title { get; set; }

    /// <summary>Drawn smaller and muted after the title, cut with an ellipsis where it would reach the buttons.</summary>
    public string? Detail { get; set; }

    /// <summary>Whether a dot follows <see cref="Detail"/>; it still shows when the detail is cut.</summary>
    public bool Unsaved { get; set; }

    /// <summary>Whether ← stands in the logo's place.</summary>
    public bool ShowBack
    {
        get => _showBack;
        set
        {
            if (_showBack != value && Find(TitleButtons.Back) is { } back)
            {
                _showBack = value;
                PInvoke.ShowWindow(back, value ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE);
                Invalidate();
            }
        }
    }

    /// <summary>Whether Pin shows as on. Also sets the button's accessible name and tooltip.</summary>
    public bool Pinned
    {
        get => _pinned;
        set
        {
            _pinned = value;
            if (Find(TitleButtons.Pin) is { } pin)
            {
                SetName(pin, PinName());
                PInvoke.InvalidateRect(pin, (RECT*)null, false);
            }
        }
    }

    /// <summary>Whether ⚙ shows as on, while the window shows Pengaturan.</summary>
    public bool SettingsActive
    {
        get => _settingsActive;
        set
        {
            _settingsActive = value;
            if (Find(TitleButtons.Settings) is { } settings)
            {
                PInvoke.InvalidateRect(settings, (RECT*)null, false);
            }
        }
    }

    /// <summary>Whether Minimize hides the window in the tray. Sets the button's accessible name and tooltip.</summary>
    public bool MinimizesToTray
    {
        get => _minimizesToTray;
        set
        {
            _minimizesToTray = value;
            if (Find(TitleButtons.Minimize) is { } minimize)
            {
                SetName(minimize, MinimizeName());
            }
        }
    }

    /// <summary>Enables or disables one of the bar's buttons; a disabled button is drawn faded and skipped by Tab.</summary>
    public void SetEnabled(TitleButtons kind, bool enabled)
    {
        if (Find(kind) is { } button && PInvoke.IsWindowEnabled(button) != enabled)
        {
            PInvoke.EnableWindow(button, enabled);
            PInvoke.InvalidateRect(button, (RECT*)null, false);
        }
    }

    /// <summary>Moves the keyboard focus to one of the bar's buttons.</summary>
    public void Focus(TitleButtons kind)
    {
        if (Find(kind) is { } button)
        {
            PInvoke.SetFocus(button);
        }
    }

    /// <summary>The bar's bottom in client pixels.</summary>
    public int Bottom(uint dpi) => Scale.By(Height, dpi);

    /// <summary>Places the buttons: ← at the left end of the bar, the others at the right end.</summary>
    public void Layout(int clientWidth, uint dpi)
    {
        _clientWidth = clientWidth;
        _dpi = dpi;
        int size = Scale.By(ButtonSize, dpi);
        int top = (Bottom(dpi) - size) / 2;
        int x = FirstButtonLeft(clientWidth, dpi);
        foreach ((TitleButtons kind, HWND hwnd, _) in _buttons)
        {
            bool back = kind == TitleButtons.Back;
            PInvoke.SetWindowPos(hwnd, default, back ? Scale.By(BackLeft, dpi) : x, top, size, size,
                SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            x += back ? 0 : size + Scale.By(ButtonGap, dpi);
        }
    }

    /// <summary>Paints the bar into the window's buffer, at the top of the client area.</summary>
    public void Paint(ref Canvas canvas, int clientWidth, Palette palette, Fonts fonts, uint dpi)
    {
        int S(int pixels) => Scale.By(pixels, dpi);
        int bottom = Bottom(dpi);
        int line = Math.Max(1, S(1));

        canvas.Fill(new RECT { right = clientWidth, bottom = bottom }, palette.Background);
        canvas.Fill(new RECT { top = bottom - line, right = clientWidth, bottom = bottom }, palette.Border);
        if (!s_windows11 && !PInvoke.IsZoomed(_window))
        {
            // Windows 10 draws no border along the top once the caption is client area.
            canvas.Fill(new RECT { right = clientWidth, bottom = line }, palette.Border);
        }

        int logo = S(LogoSize);
        int logoLeft = S(LogoLeft);
        int logoTop = (bottom - logo) / 2;
        if (!_showBack)
        {
            Logo.Paint(ref canvas, new RECT { left = logoLeft, top = logoTop, right = logoLeft + logo, bottom = logoTop + logo },
                palette.Primary, palette.PrimaryForeground);
        }

        Rgb titleInk = _active ? palette.Foreground : palette.MutedForeground;
        int textLeft = logoLeft + logo + S(TextGap);
        int textRight = RightButtons == 0 ? clientWidth - S(TextGap) : FirstButtonLeft(clientWidth, dpi) - S(TextGap);
        int titleWidth = Math.Min(canvas.MeasureWidth(Title, fonts.BodyStrong), Math.Max(0, textRight - textLeft));
        canvas.Label(Title, new RECT { left = textLeft, right = textLeft + titleWidth, bottom = bottom }, fonts.BodyStrong, titleInk);

        if (Detail is { Length: > 0 } detail)
        {
            int detailLeft = textLeft + titleWidth + S(TextGap);
            int dotWidth = Unsaved ? canvas.MeasureWidth(UnsavedDot, fonts.Small) : 0;
            int detailRight = Math.Min(detailLeft + canvas.MeasureWidth(detail, fonts.Small), textRight - dotWidth);
            if (detailLeft < detailRight)
            {
                canvas.Label(detail, new RECT { left = detailLeft, right = detailRight, bottom = bottom }, fonts.Small, palette.MutedForeground);
                if (Unsaved)
                {
                    canvas.Label(UnsavedDot, new RECT { left = detailRight, right = detailRight + dotWidth, bottom = bottom },
                        fonts.Small, palette.MutedForeground);
                }
            }
        }
    }

    /// <summary>Paints one of the bar's buttons for <c>WM_DRAWITEM</c>; false when the item is not one of them.</summary>
    public bool TryDrawItem(DRAWITEMSTRUCT* item, Palette palette, Fonts fonts, uint dpi)
    {
        int index = _buttons.FindIndex(b => b.Hwnd == item->hwndItem);
        if (index < 0)
        {
            return false;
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
            PaintButton(ref canvas, _buttons[index].Kind, item->hwndItem, new RECT { right = width, bottom = height },
                (uint)item->itemState, palette, dpi);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(item->hDC, bounds.left, bounds.top, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        return true;
    }

    /// <summary>
    /// Handles <c>WM_COMMAND</c> from a bar button; false when the id is not one of them. Acts on <c>BN_CLICKED</c>
    /// only: owner-drawn buttons also send <c>BN_DOUBLECLICKED</c>, which would run a double-click twice.
    /// </summary>
    public bool TryCommand(int id, uint notification)
    {
        int index = _buttons.FindIndex(b => b.Id == id);
        if (index < 0)
        {
            return false;
        }

        if (notification != Native.BN_CLICKED)
        {
            return true;
        }

        switch (_buttons[index].Kind)
        {
            case TitleButtons.Minimize:
                PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_MINIMIZE);
                break;
            case TitleButtons.Close:
                PInvoke.SendMessage(_window, PInvoke.WM_CLOSE, 0, 0);
                break;
            default:
                _onButton(_buttons[index].Kind);
                break;
        }

        return true;
    }

    /// <summary>
    /// Handles <c>WM_NCCALCSIZE</c> and <c>WM_NCHITTEST</c>, and watches <c>WM_ACTIVATE</c> for the inactive look.
    /// False lets the window handle the message.
    /// </summary>
    public bool TryHandleMessage(uint message, WPARAM wParam, LPARAM lParam, out LRESULT result)
    {
        result = default;
        switch (message)
        {
            case PInvoke.WM_NCCALCSIZE when wParam.Value != 0:
            {
                var parameters = (NCCALCSIZE_PARAMS*)lParam.Value;
                int top = parameters->rgrc._0.top;
                PInvoke.DefWindowProc(_window, message, wParam, lParam);

                // Keep the native left, right and bottom frame; take the caption into the client area. A maximized
                // window hangs its frame off the screen, so the top moves down by the frame to stay visible.
                parameters->rgrc._0.top = PInvoke.IsZoomed(_window) ? top + ResizeBorder() : top;
                return true;
            }

            case PInvoke.WM_NCHITTEST:
            {
                result = PInvoke.DefWindowProc(_window, message, wParam, lParam);
                if (result.Value != PInvoke.HTCLIENT)
                {
                    return true;
                }

                result = (LRESULT)(nint)(AreaAt(lParam) switch
                {
                    WindowArea.Caption => PInvoke.HTCAPTION,
                    WindowArea.Top => PInvoke.HTTOP,
                    WindowArea.TopLeft => PInvoke.HTTOPLEFT,
                    WindowArea.TopRight => PInvoke.HTTOPRIGHT,
                    _ => PInvoke.HTCLIENT,
                });
                return true;
            }

            case PInvoke.WM_ACTIVATE:
                // A menu this window opens takes the activation, but the window should still look active under it.
                _active = (wParam.Value & 0xFFFF) != PInvoke.WA_INACTIVE
                    || (!PopupMenu.OpenHandle.IsNull && (HWND)(nint)lParam.Value == PopupMenu.OpenHandle);
                Invalidate();
                return false;

            default:
                return false;
        }
    }

    /// <summary>Repaints the bar and its buttons.</summary>
    public void Invalidate()
    {
        var bar = new RECT { right = _clientWidth, bottom = Bottom(_dpi) };
        PInvoke.InvalidateRect(_window, &bar, false);
        foreach ((_, HWND hwnd, _) in _buttons)
        {
            PInvoke.InvalidateRect(hwnd, (RECT*)null, false);
        }
    }

    /// <summary>How many buttons stand at the right end: all but ←.</summary>
    private int RightButtons => _buttons.Count - (Find(TitleButtons.Back) is null ? 0 : 1);

    private int FirstButtonLeft(int clientWidth, uint dpi) =>
        clientWidth - Scale.By(RightPadding, dpi)
        - RightButtons * Scale.By(ButtonSize, dpi) - Math.Max(0, RightButtons - 1) * Scale.By(ButtonGap, dpi);

    /// <summary>
    /// The height of the sizing frame at the window's DPI, which is also how far a maximized window overhangs.
    /// Reads the window's DPI rather than the one from the last <see cref="Layout"/>: Windows sends WM_NCCALCSIZE
    /// for the new DPI before the window lays itself out again.
    /// </summary>
    private int ResizeBorder()
    {
        uint dpi = PInvoke.GetDpiForWindow(_window);
        return PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYFRAME, dpi)
            + PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);
    }

    /// <summary>The part of the window under a WM_NCHITTEST point (screen coordinates in <paramref name="lParam"/>).</summary>
    private WindowArea AreaAt(LPARAM lParam)
    {
        var point = new System.Drawing.Point((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
        PInvoke.MapWindowPoints(default, _window, &point, 1);
        PInvoke.GetClientRect(_window, out RECT client);
        return TitleBarHitTest.Classify(point.X, point.Y, client.right, Bottom(PInvoke.GetDpiForWindow(_window)),
            ResizeBorder(), _resizable, PInvoke.IsZoomed(_window));
    }

    /// <summary>Whether <paramref name="hwnd"/> is one of the bar's buttons.</summary>
    public bool Owns(HWND hwnd) => _buttons.Exists(b => b.Hwnd == hwnd);

    private void PaintButton(ref Canvas canvas, TitleButtons kind, HWND hwnd, RECT rect, uint state, Palette p, uint dpi)
    {
        float F(float pixels) => pixels * dpi / 96f;
        bool disabled = (state & Native.ODS_DISABLED) != 0;
        bool pressed = !disabled && (state & Native.ODS_SELECTED) != 0;
        bool hot = !disabled && hwnd == _hot;
        bool focusRing = (state & Native.ODS_FOCUS) != 0 && (state & Native.ODS_NOFOCUSRECT) == 0;
        float radius = F(6);

        // Pin while pinned and ⚙ while Pengaturan shows look pressed in; a disabled button never does.
        bool on = !disabled && ((kind == TitleButtons.Pin && _pinned) || (kind == TitleButtons.Settings && _settingsActive));
        Rgb? fill = null;
        Rgb ink = kind == TitleButtons.Back ? p.Foreground : p.MutedForeground;
        if (kind == TitleButtons.Close && (hot || pressed))
        {
            fill = p.Destructive;
            ink = p.DestructiveForeground;
        }
        else if (pressed || (on && hot))
        {
            fill = p.Input;
            ink = p.Foreground;
        }
        else if (hot || on)
        {
            fill = p.Secondary;
            ink = p.Foreground;
        }

        if (!_active && !hot && !pressed)
        {
            ink = p.MutedForeground;
        }

        if (disabled)
        {
            ink = ink.Over(fill ?? p.Background, 0.5);
        }

        canvas.Fill(rect, p.Background);
        if (fill is { } color)
        {
            canvas.FillRounded(rect, radius, color);
        }

        float stroke = F(1.5f);
        void Line(float x1, float y1, float x2, float y2, ref Canvas c) => c.Line(F(x1), F(y1), F(x2), F(y2), stroke, ink);

        switch (kind)
        {
            case TitleButtons.Back:
                Line(20, 14, 8, 14, ref canvas);
                Line(13, 9, 8, 14, ref canvas);
                Line(8, 14, 13, 19, ref canvas);
                break;

            case TitleButtons.Settings:
                Line(8, 9.5f, 11, 9.5f, ref canvas);
                Line(15, 9.5f, 20, 9.5f, ref canvas);
                Line(8, 18.5f, 13, 18.5f, ref canvas);
                Line(17, 18.5f, 20, 18.5f, ref canvas);
                canvas.StrokeCircle(F(13), F(9.5f), F(2), stroke, ink);
                canvas.StrokeCircle(F(15), F(18.5f), F(2), stroke, ink);
                break;

            case TitleButtons.Pin:
                // The design's pin, 8 × 12 at (10, 8).
                Line(11, 8, 17, 8, ref canvas);
                Line(12, 8, 12, 13, ref canvas);
                Line(12, 13, 10, 15.5f, ref canvas);
                Line(10, 15.5f, 18, 15.5f, ref canvas);
                Line(18, 15.5f, 16, 13, ref canvas);
                Line(16, 13, 16, 8, ref canvas);
                Line(14, 15.5f, 14, 20, ref canvas);
                break;

            case TitleButtons.Minimize:
                Line(9, 14, 19, 14, ref canvas);
                break;

            case TitleButtons.Close:
                Line(9.5f, 9.5f, 18.5f, 18.5f, ref canvas);
                Line(18.5f, 9.5f, 9.5f, 18.5f, ref canvas);
                break;
        }

        if (focusRing)
        {
            canvas.StrokeRounded(rect, radius, F(2), p.Ring);
        }
    }

    /// <summary>Names every button again, after the language changed; the owner sets <see cref="Title"/> itself.</summary>
    public void Relabel()
    {
        foreach ((TitleButtons kind, HWND hwnd, _) in _buttons)
        {
            SetName(hwnd, Name(kind));
        }

        Invalidate();
    }

    private string Name(TitleButtons kind) => kind switch
    {
        TitleButtons.Back => Strings.TitleBack,
        TitleButtons.Settings => Strings.TitleSettings,
        TitleButtons.Pin => PinName(),
        TitleButtons.Minimize => MinimizeName(),
        _ => Strings.TitleClose,
    };

    private void AddButton(TitleButtons kind, int id)
    {
        string name = Name(kind);
        WINDOW_STYLE visible = kind == TitleButtons.Back ? default : WINDOW_STYLE.WS_VISIBLE;

        HWND hwnd;
        fixed (char* className = "BUTTON")
        fixed (char* text = name)
        {
            hwnd = PInvoke.CreateWindowEx(default, className, text,
                WINDOW_STYLE.WS_CHILD | visible | WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)Native.BS_OWNERDRAW,
                0, 0, 0, 0, _window, (HMENU)(nint)id, Instance, null);
        }

        if (hwnd.IsNull)
        {
            throw new Win32Exception();
        }

        _buttons.Add((kind, hwnd, id));
        s_owners[hwnd] = this;
        PInvoke.SetWindowSubclass(hwnd, &ButtonProcedure, 0, 0);
        AddTool(hwnd, name);
    }

    private string PinName() => _pinned ? Strings.TitlePinOn : Strings.TitlePinOff;

    private string MinimizeName() => _minimizesToTray ? Strings.TitleMinimizeToTray : Strings.TitleMinimize;

    private HWND? Find(TitleButtons kind)
    {
        int index = _buttons.FindIndex(b => b.Kind == kind);
        return index < 0 ? null : _buttons[index].Hwnd;
    }

    /// <summary>Screen readers read the window text; the tooltip shows the same.</summary>
    private void SetName(HWND hwnd, string name)
    {
        PInvoke.SetWindowText(hwnd, name);
        fixed (char* text = name)
        {
            TTTOOLINFOW tool = Tool(hwnd, text);
            PInvoke.SendMessage(_tooltip, PInvoke.TTM_UPDATETIPTEXTW, 0, (nint)(&tool));
        }
    }

    private void AddTool(HWND hwnd, string name)
    {
        fixed (char* text = name)
        {
            TTTOOLINFOW tool = Tool(hwnd, text);
            PInvoke.SendMessage(_tooltip, PInvoke.TTM_ADDTOOLW, 0, (nint)(&tool));
        }
    }

    private TTTOOLINFOW Tool(HWND hwnd, char* text) => new()
    {
        cbSize = (uint)sizeof(TTTOOLINFOW),
        uFlags = TOOLTIP_FLAGS.TTF_IDISHWND | TOOLTIP_FLAGS.TTF_SUBCLASS,
        hwnd = _window,
        uId = (nuint)(nint)hwnd.Value,
        lpszText = text,
    };

    private static HWND CreateTooltip(HWND owner)
    {
        HWND tooltip;
        fixed (char* className = PInvoke.TOOLTIPS_CLASS)
        {
            tooltip = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST, className, null,
                WINDOW_STYLE.WS_POPUP | (WINDOW_STYLE)(PInvoke.TTS_ALWAYSTIP | PInvoke.TTS_NOPREFIX),
                PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT,
                owner, default, Instance, null);
        }

        return tooltip.IsNull ? throw new Win32Exception() : tooltip;
    }

    private static HINSTANCE Instance => (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null).Value;

    private void OnButtonMouse(HWND hwnd, uint message)
    {
        if (message == PInvoke.WM_MOUSEMOVE && _hot != hwnd)
        {
            HWND old = _hot;
            _hot = hwnd;
            var track = new TRACKMOUSEEVENT
            {
                cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                hwndTrack = hwnd,
            };
            PInvoke.TrackMouseEvent(&track);
            if (!old.IsNull)
            {
                PInvoke.InvalidateRect(old, (RECT*)null, false);
            }

            PInvoke.InvalidateRect(hwnd, (RECT*)null, false);
        }
        else if (message == PInvoke.WM_MOUSELEAVE && _hot == hwnd)
        {
            _hot = default;
            PInvoke.InvalidateRect(hwnd, (RECT*)null, false);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT ButtonProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (s_owners.TryGetValue(hwnd, out TitleBar? owner))
        {
            if (message is PInvoke.WM_MOUSEMOVE or PInvoke.WM_MOUSELEAVE)
            {
                owner.OnButtonMouse(hwnd, message);
            }
            else if (message == PInvoke.WM_NCHITTEST
                && owner.AreaAt(lParam) is WindowArea.Top or WindowArea.TopLeft or WindowArea.TopRight)
            {
                // The buttons reach into the top resize band; let the window resize there, as the native frame does.
                return (LRESULT)PInvoke.HTTRANSPARENT;
            }
            else if (message == PInvoke.WM_NCDESTROY)
            {
                PInvoke.RemoveWindowSubclass(hwnd, &ButtonProcedure, id);
                s_owners.Remove(hwnd);
            }
        }

        return PInvoke.DefSubclassProc(hwnd, message, wParam, lParam);
    }
}
