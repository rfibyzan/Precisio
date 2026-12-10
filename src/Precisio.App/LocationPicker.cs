using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>
/// "Pick on screen": dims every monitor, shows the cursor position next to a crosshair, and reports the
/// point the user clicks in physical virtual-screen pixels. Right click, Esc or switching away cancels.
/// </summary>
/// <remarks>Needs Windows 10 version 1809: per-monitor DPI APIs. <see cref="Program"/> checks before creating it.</remarks>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class LocationPicker : Window
{
    private const string ClassName = "Precisio.LocationPicker";
    private const byte DimAlpha = 96;
    private static bool s_registered;

    private readonly Action<ScreenPoint?> _done;
    private readonly CoordinateLabel _label;
    private bool _finished;

    private LocationPicker(Action<ScreenPoint?> done)
    {
        _done = done;
        _label = new CoordinateLabel();
    }

    /// <param name="done">Gets the picked point, or <c>null</c> if the user cancelled.</param>
    public static void Show(Action<ScreenPoint?> done)
    {
        if (!s_registered)
        {
            RegisterClass(ClassName, PInvoke.LoadCursor(default, PInvoke.IDC_CROSS));
            CoordinateLabel.Register();
            s_registered = true;
        }

        var picker = new LocationPicker(done);
        picker.Create(ClassName, string.Empty,
            WINDOW_STYLE.WS_POPUP,
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_LAYERED,
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
        PInvoke.SetLayeredWindowAttributes(picker.Handle, default, DimAlpha, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        PInvoke.ShowWindow(picker.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(picker.Handle);

        picker._label.CreateAbove();
        picker.Track();
    }

    protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_ERASEBKGND:
                return (LRESULT)1;
            case PInvoke.WM_PAINT:
                PaintDim();
                return default;
            case PInvoke.WM_MOUSEMOVE:
                Track();
                return default;
            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.GetCursorPos(out System.Drawing.Point point);
                Finish(new ScreenPoint(point.X, point.Y));
                return default;
            case PInvoke.WM_RBUTTONDOWN:
                Finish(null);
                return default;
            case PInvoke.WM_KEYDOWN when wParam.Value == 0x1B: // VK_ESCAPE
                Finish(null);
                return default;
            case PInvoke.WM_ACTIVATE when (wParam.Value & 0xFFFF) == 0: // WA_INACTIVE
                Finish(null);
                return default;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private void PaintDim()
    {
        HDC dc = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        using (var canvas = new Canvas(dc))
        {
            canvas.Fill(paint.rcPaint, Rgb.Hex(0x09090B));
        }

        PInvoke.EndPaint(Handle, &paint);
    }

    private void Track()
    {
        PInvoke.GetCursorPos(out System.Drawing.Point point);
        _label.MoveNear(point);
    }

    private void Finish(ScreenPoint? point)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        _label.Destroy();
        PInvoke.DestroyWindow(Handle);
        _done(point);
    }

    /// <summary>The small "x, y · hint" tag that follows the cursor. Clicks pass through it.</summary>
    private sealed class CoordinateLabel : Window
    {
        private const string LabelClass = "Precisio.CoordinateLabel";
        private static readonly Rgb Fill = Rgb.Hex(0x18181B);
        private static readonly Rgb Text = Rgb.Hex(0xFAFAFA);
        private static readonly Rgb Hint = Rgb.Hex(0xA1A1AA);

        private System.Drawing.Point _cursor;
        private Fonts? _fonts;

        public static void Register() => RegisterClass(LabelClass, ArrowCursor);

        public void CreateAbove()
        {
            Create(LabelClass, string.Empty,
                WINDOW_STYLE.WS_POPUP,
                WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
                    | WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT,
                0, 0, 1, 1);
            PInvoke.SetLayeredWindowAttributes(Handle, default, 255, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
            int corners = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUNDSMALL;
            PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(int));
        }

        public void MoveNear(System.Drawing.Point cursor)
        {
            _cursor = cursor;
            HMONITOR monitor = PInvoke.MonitorFromPoint(cursor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
            PInvoke.GetMonitorInfo(monitor, &info);

            uint dpi = PInvoke.GetDpiForWindow(Handle);
            if (_fonts?.Dpi != dpi)
            {
                _fonts?.Dispose();
                _fonts = new Fonts(dpi);
            }

            (int width, int height) = Measure(dpi);
            int gap = Scale.By(16, dpi);
            RECT work = info.rcWork;

            // Below-right of the crosshair, flipped to the other side near a monitor edge.
            int x = cursor.X + gap + width <= work.right ? cursor.X + gap : cursor.X - gap - width;
            int y = cursor.Y + gap + height <= work.bottom ? cursor.Y + gap : cursor.Y - gap - height;

            PInvoke.SetWindowPos(Handle, HWND.HWND_TOPMOST, x, y, width, height,
                SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
            PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        }

        public void Destroy()
        {
            PInvoke.DestroyWindow(Handle);
            _fonts?.Dispose();
            _fonts = null;
        }

        protected override LRESULT OnMessage(uint message, WPARAM wParam, LPARAM lParam)
        {
            switch (message)
            {
                case PInvoke.WM_ERASEBKGND:
                    return (LRESULT)1;
                case PInvoke.WM_PAINT:
                    Paint();
                    return default;
                case PInvoke.WM_NCHITTEST:
                    return (LRESULT)(-1); // HTTRANSPARENT
            }

            return base.OnMessage(message, wParam, lParam);
        }

        private string CoordinateText => $"{_cursor.X}, {_cursor.Y}";

        private (int Width, int Height) Measure(uint dpi)
        {
            HDC dc = PInvoke.CreateCompatibleDC(default);
            var canvas = new Canvas(dc);
            int width = Scale.By(10, dpi) + canvas.MeasureWidth(CoordinateText, _fonts!.SmallStrong)
                + Scale.By(8, dpi) + canvas.MeasureWidth(Strings.PickHint, _fonts.Small) + Scale.By(10, dpi);
            canvas.Dispose();
            PInvoke.DeleteDC(dc);
            return (width, Scale.By(26, dpi));
        }

        private void Paint()
        {
            HDC dc = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
            PInvoke.GetClientRect(Handle, out RECT client);
            uint dpi = PInvoke.GetDpiForWindow(Handle);
            using (var canvas = new Canvas(dc))
            {
                canvas.Fill(client, Fill);
                RECT text = client;
                text.left += Scale.By(10, dpi);
                canvas.Label(CoordinateText, text, _fonts!.SmallStrong, Text);
                text.left += canvas.MeasureWidth(CoordinateText, _fonts.SmallStrong) + Scale.By(8, dpi);
                canvas.Label(Strings.PickHint, text, _fonts.Small, Hint);
            }

            PInvoke.EndPaint(Handle, &paint);
        }
    }
}
