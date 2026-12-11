using Precisio.App.Resources;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

internal enum FieldTone
{
    Normal,
    Warning,
    Error,
}

/// <summary>
/// A field for one Precisio hotkey. Click it (or press Space or Enter on it) and press the new key or
/// combination. The keys come from the keyboard hook, not from this window: the hook would swallow the current
/// hotkeys first, and Windows keeps Win, Alt and other programs' hotkeys from windows altogether. While it
/// captures, no key reaches any program. Clicking anywhere else cancels; Esc is a key like any other here.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class HotkeyField : Window
{
    public const string ClassName = "Precisio.HotkeyField";

    /// <summary>A captured key from the hook: wParam is the virtual key, lParam 1 for down and 0 for up.</summary>
    public const uint CaptureKeyMessage = PInvoke.WM_APP + 20;

    private const uint DLGC_WANTMESSAGE = 0x0004;
    private const ushort VK_BACK = 0x08;
    private const ushort VK_RETURN = 0x0D;
    private const ushort VK_SPACE = 0x20;
    private const ushort VK_DELETE = 0x2E;
    private const int ClearWidth = 28;

    private static bool s_registered;

    private readonly ChordBuilder _builder = new();
    private readonly string _label;
    private readonly bool _clearable;
    private readonly Action<KeyChord?> _changed;
    private readonly Action<HWND?> _setCapture;
    private KeyChord? _chord;
    private bool _capturing;
    private Palette _palette;
    private Fonts _fonts;
    private uint _dpi;

    private HotkeyField(string label, bool clearable, Action<KeyChord?> changed, Action<HWND?> setCapture,
        Palette palette, Fonts fonts, uint dpi)
    {
        _label = label;
        _clearable = clearable;
        _changed = changed;
        _setCapture = setCapture;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
    }

    /// <param name="clearable">Offers ✕ and Delete to clear the hotkey; not for the emergency stop.</param>
    /// <param name="changed">Called with each chord the user sets or clears; not when <see cref="Chord"/> is set.</param>
    /// <param name="setCapture">Starts (this field) and ends (<c>null</c>) sending every key to the field.</param>
    public static HotkeyField Create(HWND parent, int id, string label, KeyChord? chord, bool clearable,
        Action<KeyChord?> changed, Action<HWND?> setCapture, Palette palette, Fonts fonts, uint dpi, WINDOW_STYLE extra)
    {
        if (!s_registered)
        {
            RegisterClass(ClassName, ArrowCursor);
            s_registered = true;
        }

        var field = new HotkeyField(label, clearable, changed, setCapture, palette, fonts, dpi) { _chord = chord };
        field.Create(ClassName, label, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP | extra,
            default, 0, 0, 0, 0, parent, id);
        field.UpdateName();
        return field;
    }

    public HWND Hwnd => Handle;

    /// <summary>The chord shown. Setting it ends a capture in progress and does not call the change callback.</summary>
    public KeyChord? Chord
    {
        get => _chord;
        set
        {
            EndCapture();
            _chord = value;
            UpdateName();
            Invalidate();
        }
    }

    /// <summary>Red frame for a clash, amber for a warning.</summary>
    public FieldTone Tone
    {
        get => _tone;
        set
        {
            _tone = value;
            Invalidate();
        }
    }

    private FieldTone _tone;

    /// <summary>Stops waiting for a key and keeps the chord shown.</summary>
    public void CancelCapture() => EndCapture();

    public void SetTheme(Palette palette, Fonts fonts, uint dpi)
    {
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        Invalidate();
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

            case PInvoke.WM_GETDLGCODE:
                // Space, Enter and Delete are the field's; Tab, Esc and the rest stay with the dialog.
                MSG* msg = (MSG*)lParam.Value;
                return msg is not null && (ushort)msg->wParam.Value is VK_SPACE or VK_RETURN or VK_DELETE or VK_BACK
                    ? (LRESULT)(nint)DLGC_WANTMESSAGE
                    : default;

            case PInvoke.WM_SETFOCUS:
                Invalidate();
                return default;

            case PInvoke.WM_KILLFOCUS:
                EndCapture(); // Clicking elsewhere, or another program taking the focus, cancels.
                Invalidate();
                return default;

            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.SetFocus(Handle);
                if (IsOverClear((short)(lParam.Value & 0xFFFF)))
                {
                    Clear();
                }
                else
                {
                    BeginCapture();
                }

                return default;

            case PInvoke.WM_KEYDOWN:
                switch ((ushort)wParam.Value)
                {
                    case VK_SPACE or VK_RETURN:
                        BeginCapture();
                        break;
                    case VK_DELETE or VK_BACK:
                        Clear();
                        break;
                }

                return default;

            case PInvoke.WM_CHAR:
                return default; // No beep for Space.

            case CaptureKeyMessage when _capturing:
                var key = new Key((ushort)wParam.Value);
                if (lParam.Value != 0)
                {
                    _builder.KeyDown(key);
                }
                else if (_builder.KeyUp(key) is { } chord)
                {
                    EndCapture();
                    _chord = HotkeyBindings.ForHotkey(chord);
                    UpdateName();
                    Invalidate();
                    _changed(_chord);
                }

                return default;

            case PInvoke.WM_DESTROY:
                EndCapture();
                break;
        }

        return base.OnMessage(message, wParam, lParam);
    }

    private void BeginCapture()
    {
        if (_capturing)
        {
            return;
        }

        _builder.Reset();
        _capturing = true;
        _setCapture(Handle);
        UpdateName();
        Invalidate();
    }

    private void EndCapture()
    {
        if (!_capturing)
        {
            return;
        }

        _capturing = false;
        _builder.Reset();
        _setCapture(null);
        UpdateName();
        Invalidate();
    }

    private void Clear()
    {
        if (!_clearable || _chord is null)
        {
            return;
        }

        EndCapture();
        _chord = null;
        UpdateName();
        Invalidate();
        _changed(null);
    }

    private bool ShowsClear => _clearable && _chord is not null && !_capturing;

    private bool IsOverClear(int x)
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        return ShowsClear && x >= client.right - S(ClearWidth);
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private void Invalidate() => PInvoke.InvalidateRect(Handle, (RECT*)null, false);

    /// <summary>Screen readers read the window text: "Rekam macro: F8".</summary>
    private void UpdateName()
    {
        string value = _capturing ? Strings.HotkeyPress : _chord?.ToString() ?? Strings.HotkeyNone;
        PInvoke.SetWindowText(Handle, _label + ": " + value);
    }

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = Math.Max(1, client.right);
        int height = Math.Max(1, client.bottom);
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);
        var canvas = new Canvas(dc);
        try
        {
            PaintField(ref canvas, client);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, 0, 0, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.EndPaint(Handle, in paint);
    }

    private void PaintField(ref Canvas canvas, RECT client)
    {
        Palette p = _palette;
        bool focused = PInvoke.GetFocus() == Handle;
        bool thick = focused || Tone != FieldTone.Normal;
        Rgb border = Tone switch
        {
            FieldTone.Error => p.DestructiveText,
            FieldTone.Warning => p.Warning,
            _ => focused ? p.Ring : p.ControlBorder,
        };

        canvas.Fill(client, p.Background);
        float half = thick ? S(1) : Math.Max(1, S(1)) / 2f;
        RECT frame = client;
        frame.left += (int)half;
        frame.top += (int)half;
        frame.right -= (int)Math.Ceiling(half);
        frame.bottom -= (int)Math.Ceiling(half);
        canvas.StrokeRounded(frame, S(6), thick ? S(2) : Math.Max(1, S(1)), border);

        RECT text = client;
        text.left += S(11);
        text.right -= ShowsClear ? S(ClearWidth) : S(11);
        if (_capturing)
        {
            canvas.Label(Strings.HotkeyPress, text, _fonts.Small, p.MutedForeground);
            return;
        }

        if (_chord is null)
        {
            canvas.Label(Strings.HotkeyNone, text, _fonts.Small, p.MutedForeground);
            return;
        }

        // Keys as small keycaps, like the hints on the buttons.
        int x = text.left;
        int chipHeight = S(20);
        int top = (client.top + client.bottom - chipHeight) / 2;
        foreach (Key key in _chord.Keys)
        {
            int chipWidth = canvas.MeasureWidth(key.Name, _fonts.Tiny) + S(14);
            if (x + chipWidth > text.right)
            {
                break;
            }

            var chip = new RECT { left = x, top = top, right = x + chipWidth, bottom = top + chipHeight };
            canvas.FillRounded(chip, S(4), p.Muted);
            canvas.StrokeRounded(chip, S(4), Math.Max(1, S(1)), p.Border);
            canvas.Label(key.Name, chip, _fonts.Tiny, p.Foreground, DRAW_TEXT_FORMAT.DT_CENTER);
            x = chip.right + S(4);
        }

        if (ShowsClear)
        {
            float cx = client.right - S(ClearWidth) / 2f;
            float cy = (client.top + client.bottom) / 2f;
            float arm = S(4);
            float stroke = Math.Max(1.25f, S(1) * 1.5f);
            canvas.Line(cx - arm, cy - arm, cx + arm, cy + arm, stroke, p.MutedForeground);
            canvas.Line(cx + arm, cy - arm, cx - arm, cy + arm, stroke, p.MutedForeground);
        }
    }
}
