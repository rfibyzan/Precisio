using Precisio.App.Resources;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.GdiPlus;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>What the tray icon shows besides the logo.</summary>
internal enum TrayStatus
{
    Idle,
    Clicking,
    Playing,
    Recording,
}

/// <summary>
/// The notification area icon, there only while the main window is hidden. The icon is drawn here at the size the
/// taskbar wants, in the taskbar's colours, with a dot while something runs; see
/// docs/superpowers/specs/2026-12-12-tray-design.md.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class TrayIcon
{
    private const uint Id = 1;
    private const int PixelFormat32bppArgb = 0x0026200A;

    private readonly HWND _window;
    private readonly uint _callbackMessage;
    private HICON _icon;
    private TrayStatus _status;

    /// <param name="window">Receives <paramref name="callbackMessage"/> for clicks and keys on the icon.</param>
    public TrayIcon(HWND window, uint callbackMessage)
    {
        _window = window;
        _callbackMessage = callbackMessage;
    }

    public bool IsShown { get; private set; }

    /// <summary>Adds the icon; false when the taskbar is not there to take it.</summary>
    public bool Show(TrayStatus status)
    {
        if (IsShown)
        {
            SetStatus(status);
            return true;
        }

        _status = status;
        RenderIcon();
        NOTIFYICONDATAW data = Data();
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data))
        {
            DestroyIcon();
            return false;
        }

        // Version 4: one message per action (NIN_SELECT, NIN_KEYSELECT, WM_CONTEXTMENU) with the anchor point.
        data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, &data);
        IsShown = true;
        return true;
    }

    public void SetStatus(TrayStatus status)
    {
        if (status == _status && !_icon.IsNull)
        {
            return;
        }

        _status = status;
        if (IsShown)
        {
            Modify();
        }
    }

    /// <summary>Draws the icon again: the taskbar's colours or size changed.</summary>
    public void Refresh()
    {
        if (IsShown)
        {
            Modify();
        }
    }

    /// <summary>Explorer restarted and lost the icon: add it again. False when that fails.</summary>
    public bool Restore()
    {
        if (!IsShown)
        {
            return true;
        }

        IsShown = false;
        DestroyIcon(); // Drawn again: the taskbar's size may have changed with it.
        return Show(_status);
    }

    public void Hide()
    {
        if (IsShown)
        {
            NOTIFYICONDATAW data = Data();
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
            IsShown = false;
        }

        DestroyIcon();
    }

    private void Modify()
    {
        HICON old = _icon;
        _icon = default;
        RenderIcon();
        NOTIFYICONDATAW data = Data();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &data);
        if (!old.IsNull)
        {
            PInvoke.DestroyIcon(old);
        }
    }

    private NOTIFYICONDATAW Data()
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _window,
            uID = Id,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP
                | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP,
            uCallbackMessage = _callbackMessage,
            hIcon = _icon,
        };

        string tip = _status switch
        {
            TrayStatus.Clicking => Strings.TrayTipClicking,
            TrayStatus.Playing => Strings.TrayTipPlaying,
            TrayStatus.Recording => Strings.TrayTipRecording,
            _ => Strings.AppTitle,
        };
        Span<char> tipChars = data.szTip.AsSpan();
        tip.AsSpan(0, Math.Min(tip.Length, tipChars.Length - 1)).CopyTo(tipChars);
        return data;
    }

    private void DestroyIcon()
    {
        if (!_icon.IsNull)
        {
            PInvoke.DestroyIcon(_icon);
            _icon = default;
        }
    }

    private void RenderIcon()
    {
        int size = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, PInvoke.GetDpiForSystem());
        _icon = Render(size, _status, TaskbarIsLight());
    }

    /// <summary>
    /// The logo in the taskbar's colours, as the title bar shows it in each mode, with a status dot at the bottom
    /// right while something runs. Drawn into memory of our own, so the gap around the dot can be cut by hand.
    /// </summary>
    private static HICON Render(int size, TrayStatus status, bool lightTaskbar)
    {
        Palette palette = lightTaskbar ? Palette.Light : Palette.Dark;
        var pixels = new uint[size * size];
        fixed (uint* scan0 = pixels)
        {
            GpBitmap* bitmap = null;
            PInvoke.GdipCreateBitmapFromScan0(size, size, size * 4, PixelFormat32bppArgb, (byte*)scan0, &bitmap);
            try
            {
                Draw(bitmap, (ref Canvas canvas) => Logo.Paint(ref canvas, new RECT { right = size, bottom = size },
                    palette.Primary, palette.PrimaryForeground));

                if (status != TrayStatus.Idle)
                {
                    float dot = size * 7 / 32f;
                    float center = size - dot;
                    CutCircle(scan0, size, center, dot + size * 1.5f / 16);
                    Rgb color = status == TrayStatus.Recording ? palette.DestructiveText : palette.Success;
                    Draw(bitmap, (ref Canvas canvas) => canvas.FillCircle(center, center, dot, color));
                }

                HICON icon;
                PInvoke.GdipCreateHICONFromBitmap(bitmap, &icon);
                return icon;
            }
            finally
            {
                PInvoke.GdipDisposeImage((GpImage*)bitmap);
            }
        }
    }

    private delegate void Painter(ref Canvas canvas);

    private static void Draw(GpBitmap* bitmap, Painter paint)
    {
        GpGraphics* graphics = null;
        PInvoke.GdipGetImageGraphicsContext((GpImage*)bitmap, &graphics);
        var canvas = new Canvas(graphics);
        try
        {
            paint(ref canvas);
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Makes a circle transparent, with an anti-aliased edge: the gap that sets the dot off the logo.</summary>
    private static void CutCircle(uint* pixels, int size, float center, float radius)
    {
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - center;
                float dy = y + 0.5f - center;
                float keep = Math.Clamp(MathF.Sqrt(dx * dx + dy * dy) - radius + 0.5f, 0, 1);
                uint pixel = pixels[y * size + x];
                uint alpha = (uint)MathF.Round((pixel >> 24) * keep);
                pixels[y * size + x] = (alpha << 24) | (pixel & 0x00FF_FFFF);
            }
        }
    }

    /// <summary>The taskbar follows Windows' mode, not the apps' mode Precisio's windows follow.</summary>
    private static bool TaskbarIsLight()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int and not 0;
    }
}
