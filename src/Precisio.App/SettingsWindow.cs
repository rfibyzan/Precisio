using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>
/// Pengaturan, after "Pengaturan (ID)" in docs/design/Precisio-UI.figcraft, with only the settings that work so far:
/// theme and always on top. Nothing changes until Simpan. Its owner stays disabled while it is open.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class SettingsWindow : Window
{
    private const string ClassName = "Precisio.Settings";
    private const WINDOW_STYLE Style = WINDOW_STYLE.WS_OVERLAPPED | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU
        | WINDOW_STYLE.WS_CLIPCHILDREN;

    private const int ClientWidth = 400;
    private const int Padding = 16;
    private const int ContentWidth = ClientWidth - 2 * Padding;
    private const int IdOk = 1;
    private const int IdCancel = 2;
    private static bool s_registered;

    private static readonly ThemeChoice[] s_themes = [ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark];

    private readonly HWND _owner;
    private readonly Action<ThemeChoice, bool> _onSave;
    private readonly Action _onClosing;
    private readonly bool _initialAlwaysOnTop;
    private readonly List<OwnerButton> _buttons = [];
    private readonly List<(string Text, RECT Rect, bool Heading)> _texts = [];
    private OwnerButton[] _themeButtons = [];
    private OwnerButton _alwaysOnTop = null!;
    private OwnerButton _restore = null!;
    private OwnerButton _cancel = null!;
    private OwnerButton _save = null!;
    private TitleBar? _titleBar;
    private Palette _palette = AppTheme.Palette;
    private Fonts _fonts = null!;
    private uint _dpi;
    private ThemeChoice _theme;
    private RECT _themeTrack;
    private RECT _separator;
    private RECT _footerLine;
    private int _clientHeight;
    private bool _closing;

    private SettingsWindow(HWND owner, ThemeChoice theme, bool alwaysOnTop, Action<ThemeChoice, bool> onSave, Action onClosing)
    {
        _owner = owner;
        _theme = theme;
        _onSave = onSave;
        _onClosing = onClosing;
        _initialAlwaysOnTop = alwaysOnTop;
    }

    /// <summary>The open window, for the message loop; <c>null</c> when none is open.</summary>
    public static SettingsWindow? Current { get; private set; }

    /// <param name="onSave">Simpan: apply and store the choices. The window closes afterwards.</param>
    /// <param name="onClosing">Runs before the window goes, so the owner can enable itself and take the activation.</param>
    public static void Open(HWND owner, ThemeChoice theme, bool alwaysOnTop, Action<ThemeChoice, bool> onSave, Action onClosing)
    {
        if (Current is { } open)
        {
            PInvoke.SetForegroundWindow(open.Handle);
            return;
        }

        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor);
            s_registered = true;
        }

        var window = new SettingsWindow(owner, theme, alwaysOnTop, onSave, onClosing);
        window.Create(ClassName, Strings.TitleSettings, Style, default,
            PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, 0, 0, owner);
        Current = window;
        window.Initialize();
        PInvoke.ShowWindow(window.Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        PInvoke.SetFocus(window.ThemeButton(window._theme).Hwnd);
    }

    private void Initialize()
    {
        _dpi = PInvoke.GetDpiForWindow(Handle);
        _fonts = new Fonts(_dpi);
        WindowTheme.ApplyTitleBar(Handle, _palette);

        // Creation order is the Tab order. Each WS_GROUP starts a group the arrow keys move within.
        _titleBar = new TitleBar(Handle, TitleButtons.Close, resizable: false, firstId: 50, _ => { })
        {
            Title = Strings.TitleSettings,
        };
        _titleBar.ApplyFrame();
        _themeButtons =
        [
            AddButton(ButtonKind.Segment, Strings.ThemeSystem, WINDOW_STYLE.WS_GROUP),
            AddButton(ButtonKind.Segment, Strings.ThemeLight, 0),
            AddButton(ButtonKind.Segment, Strings.ThemeDark, 0),
        ];
        _alwaysOnTop = AddButton(ButtonKind.Checkbox, Strings.AlwaysOnTop, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _alwaysOnTop.Checked = _initialAlwaysOnTop;
        _restore = AddButton(ButtonKind.Ghost, Strings.SettingsRestoreDefaults, WINDOW_STYLE.WS_GROUP | WINDOW_STYLE.WS_TABSTOP);
        _cancel = AddButton(ButtonKind.Outline, Strings.Cancel, WINDOW_STYLE.WS_TABSTOP);
        _save = AddButton(ButtonKind.Primary, Strings.SettingsSave, WINDOW_STYLE.WS_TABSTOP);
        SyncTheme();

        Layout();
        CenterOnOwner();
    }

    /// <summary>
    /// The theme buttons notify when they get the focus (<c>BS_NOTIFY</c>), so the arrow keys choose as they move,
    /// as in a radio group; only the chosen one is a Tab stop.
    /// </summary>
    private OwnerButton AddButton(ButtonKind kind, string text, WINDOW_STYLE extra)
    {
        int id = 100 + _buttons.Count;
        var style = (WINDOW_STYLE)Native.BS_OWNERDRAW | extra;
        if (kind == ButtonKind.Segment)
        {
            style |= (WINDOW_STYLE)Native.BS_NOTIFY;
        }

        HWND hwnd = CreateChild("BUTTON", text, style, Handle, id);
        var button = new OwnerButton(hwnd, id, kind, text);
        _buttons.Add(button);
        return button;
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        if (_titleBar is not null && _titleBar.TryHandleMessage(message, wParam, lParam, out LRESULT handled))
        {
            return handled;
        }

        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;

            case PInvoke.WM_PAINT:
                Paint();
                return default;

            case PInvoke.WM_DRAWITEM:
                var item = (DRAWITEMSTRUCT*)lParam.Value;
                if (_titleBar?.TryDrawItem(item, _palette, _fonts, _dpi) != true
                    && _buttons.Find(b => b.Hwnd == item->hwndItem) is { } button)
                {
                    ButtonPainter.Draw(item, button, _palette, _fonts, _dpi);
                }

                return (LRESULT)1;

            case PInvoke.WM_COMMAND:
                int id = (int)(wParam.Value & 0xFFFF);
                uint notification = (uint)((wParam.Value >> 16) & 0xFFFF);
                if (_titleBar?.TryCommand(id, notification) != true)
                {
                    OnCommand(id, notification);
                }

                return default;

            case PInvoke.WM_SETTINGCHANGE when WindowTheme.IsColorSchemeChange(lParam):
                _palette = AppTheme.Palette;
                WindowTheme.ApplyTitleBar(Handle, _palette);
                RedrawAll();
                return default;

            case PInvoke.WM_DPICHANGED:
                OnDpiChanged((uint)((wParam.Value >> 16) & 0xFFFF), (RECT*)lParam.Value);
                return default;

            case PInvoke.WM_CLOSE:
                Close();
                return default;

            case PInvoke.WM_NCDESTROY:
                Current = null;
                _fonts?.Dispose();
                break;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private void OnCommand(int id, uint notification)
    {
        if (id == IdOk)
        {
            // Enter. Owner-drawn buttons are not push buttons to the dialog manager, so Enter on any of them
            // arrives as IDOK: press the focused one, and Simpan otherwise.
            HWND focus = PInvoke.GetFocus();
            if (_titleBar!.Owns(focus) || (_buttons.Exists(b => b.Hwnd == focus) && focus != _save.Hwnd))
            {
                PInvoke.SendMessage(focus, Native.BM_CLICK, 0, 0);
            }
            else
            {
                Save();
            }

            return;
        }

        if (id == IdCancel)
        {
            Close(); // Esc
            return;
        }

        if (_buttons.Find(b => b.Id == id) is not { } button)
        {
            return;
        }

        int themeIndex = Array.IndexOf(_themeButtons, button);
        if (themeIndex >= 0 && notification is Native.BN_CLICKED or Native.BN_SETFOCUS)
        {
            _theme = s_themes[themeIndex];
            SyncTheme();
            return;
        }

        if (notification != Native.BN_CLICKED)
        {
            return;
        }

        if (button == _alwaysOnTop)
        {
            _alwaysOnTop.Checked = !_alwaysOnTop.Checked;
            PInvoke.InvalidateRect(_alwaysOnTop.Hwnd, (RECT*)null, false);
        }
        else if (button == _restore)
        {
            _theme = AppSettings.Default.Theme;
            _alwaysOnTop.Checked = AppSettings.Default.AlwaysOnTop;
            SyncTheme();
            PInvoke.InvalidateRect(_alwaysOnTop.Hwnd, (RECT*)null, false);
        }
        else if (button == _cancel)
        {
            Close();
        }
        else if (button == _save)
        {
            Save();
        }
    }

    private void Save()
    {
        ThemeChoice theme = _theme;
        bool alwaysOnTop = _alwaysOnTop.Checked;
        Close();
        _onSave(theme, alwaysOnTop);
    }

    /// <summary>Closes the window as Batal does.</summary>
    public void Cancel() => Close();

    private void Close()
    {
        if (_closing)
        {
            return;
        }

        // The owner is enabled before this window goes, so Windows hands the activation back to it rather than
        // to another program.
        _closing = true;
        _onClosing();
        PInvoke.DestroyWindow(Handle);
    }

    private OwnerButton ThemeButton(ThemeChoice theme) => _themeButtons[Array.IndexOf(s_themes, theme)];

    private void SyncTheme()
    {
        foreach (OwnerButton button in _themeButtons)
        {
            bool chosen = button == ThemeButton(_theme);
            button.Checked = chosen;
            nint style = PInvoke.GetWindowLongPtr(button.Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
            style = chosen ? style | (nint)WINDOW_STYLE.WS_TABSTOP : style & ~(nint)WINDOW_STYLE.WS_TABSTOP;
            PInvoke.SetWindowLongPtr(button.Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, style);
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private void Layout()
    {
        HDC measureDc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(measureDc);
        try
        {
            LayoutWith(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(measureDc);
        }

        (int width, int height) = WindowSize();
        PInvoke.SetWindowPos(Handle, default, 0, 0, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void LayoutWith(ref Canvas measure)
    {
        _texts.Clear();
        int left = S(Padding);
        int width = S(ContentWidth);
        _titleBar!.Layout(S(ClientWidth), _dpi);
        int y = _titleBar.Bottom(_dpi) + S(16);

        // Tampilan
        _texts.Add((Strings.SettingsAppearance, Rect(left, y, width, S(20)), true));
        y += S(20) + S(12);
        _texts.Add((Strings.SettingsTheme, Rect(left, y, width, S(16)), false));
        y += S(16) + S(6);
        _themeTrack = Rect(left, y, width, S(36));
        int segment = (width - S(6)) / _themeButtons.Length;
        for (int i = 0; i < _themeButtons.Length; i++)
        {
            Place(_themeButtons[i].Hwnd, Rect(left + S(3) + i * segment, y + S(3), segment, S(30)));
        }

        y += S(36) + S(20);
        _separator = Rect(left, y, width, Math.Max(1, S(1)));
        y += S(1) + S(20);

        // Umum
        _texts.Add((Strings.SettingsGeneral, Rect(left, y, width, S(20)), true));
        y += S(20) + S(12);
        int checkboxWidth = S(24) + measure.MeasureWidth(_alwaysOnTop.Text, _fonts.Body) + S(4);
        Place(_alwaysOnTop.Hwnd, Rect(left, y - S(2), checkboxWidth, S(24)));
        y += S(20) + S(20);

        // Footer
        _footerLine = Rect(0, y, S(ClientWidth), Math.Max(1, S(1)));
        int buttonTop = y + S(1) + S(12);
        int restoreWidth = ButtonPainter.Width(ref measure, _restore, _fonts, _dpi);
        int cancelWidth = ButtonPainter.Width(ref measure, _cancel, _fonts, _dpi);
        int saveWidth = ButtonPainter.Width(ref measure, _save, _fonts, _dpi);
        int right = left + width;
        Place(_restore.Hwnd, Rect(left, buttonTop, restoreWidth, S(36)));
        Place(_save.Hwnd, Rect(right - saveWidth, buttonTop, saveWidth, S(36)));
        Place(_cancel.Hwnd, Rect(right - saveWidth - S(8) - cancelWidth, buttonTop, cancelWidth, S(36)));
        _clientHeight = y + S(64);
    }

    private (int Width, int Height) WindowSize()
    {
        var rect = new RECT { right = S(ClientWidth), bottom = _clientHeight };
        PInvoke.AdjustWindowRectExForDpi(&rect, Style, false, default, _dpi);
        rect.top = 0; // The title bar is client area: no caption above it.
        return (rect.right - rect.left, rect.bottom - rect.top);
    }

    private void CenterOnOwner()
    {
        PInvoke.GetWindowRect(_owner, out RECT owner);
        PInvoke.GetWindowRect(Handle, out RECT own);
        int width = own.right - own.left;
        int height = own.bottom - own.top;
        int x = owner.left + (owner.right - owner.left - width) / 2;
        int y = owner.top + (owner.bottom - owner.top - height) / 2;

        // Kept inside the owner's monitor, so a main window near an edge does not push this one off the screen.
        HMONITOR monitor = PInvoke.MonitorFromWindow(_owner, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (PInvoke.GetMonitorInfo(monitor, &info))
        {
            RECT work = info.rcWork;
            x = Math.Clamp(x, work.left, Math.Max(work.left, work.right - width));
            y = Math.Clamp(y, work.top, Math.Max(work.top, work.bottom - height));
        }

        PInvoke.SetWindowPos(Handle, default, x, y, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void OnDpiChanged(uint dpi, RECT* suggested)
    {
        _dpi = dpi;
        _fonts.Dispose();
        _fonts = new Fonts(dpi);
        PInvoke.SetWindowPos(Handle, default, suggested->left, suggested->top, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Layout();
        RedrawAll();
    }

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = client.right;
        int height = client.bottom;
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);
        var canvas = new Canvas(dc);
        try
        {
            Palette p = _palette;
            canvas.Fill(client, p.Background);
            _titleBar!.Paint(ref canvas, width, p, _fonts, _dpi);
            canvas.FillRounded(_themeTrack, S(8), p.Muted);
            foreach ((string text, RECT rect, bool heading) in _texts)
            {
                canvas.Label(text, rect, heading ? _fonts.BodyStrong : _fonts.Small,
                    heading ? p.Foreground : p.MutedForeground);
            }

            canvas.Fill(_separator, p.Border);
            canvas.Fill(_footerLine, p.Border);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, 0, 0, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.EndPaint(Handle, &paint);
    }

    private void RedrawAll()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        _titleBar?.Invalidate();
        foreach (OwnerButton button in _buttons)
        {
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }
    }

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };
}
