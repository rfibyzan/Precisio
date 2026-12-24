using Precisio.App.Resources;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>
/// A field that records a key or a combination: click it (or press Space or Enter on it), press the keys, and the
/// chord is set once they are all released. Then it stops listening until it is clicked again. Tab and Esc keep their
/// usual meaning. It draws the left part of its frame; the ▾ that lists every key draws the right end
/// (<see cref="ListButton"/>).
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe class KeyCaptureField : Window
{
    public const string ClassName = "Precisio.KeyCapture";

    private const uint DLGC_WANTALLKEYS = 0x0004;
    private const uint DLGC_WANTCHARS = 0x0080;
    private const ushort VK_TAB = 0x09;
    private const ushort VK_RETURN = 0x0D;
    private const ushort VK_ESCAPE = 0x1B;
    private const ushort VK_SPACE = 0x20;

    /// <summary>Set in a key message's lParam when the key was already down: an auto-repeat.</summary>
    private const nint RepeatBit = 1 << 30;

    private readonly ChordBuilder _builder = new();
    private readonly Func<string> _label;
    private readonly Action<KeyChord> _changed;
    private KeyChord? _chord;
    private bool _capturing;
    private Palette _palette;
    private Fonts _fonts;
    private uint _dpi;

    private KeyCaptureField(Func<string> label, Action<KeyChord> changed, Palette palette, Fonts fonts, uint dpi)
    {
        _label = label;
        _changed = changed;
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
    }

    public static void Register() => RegisterClass(ClassName, ArrowCursor);

    /// <param name="changed">Called with each chord the user records; not when <see cref="Chord"/> is set.</param>
    /// <param name="label">The field's name for screen readers, read again by <see cref="Relabel"/>.</param>
    public static KeyCaptureField Create(HWND parent, int id, Func<string> label, Action<KeyChord> changed,
        Palette palette, Fonts fonts, uint dpi)
    {
        var field = new KeyCaptureField(label, changed, palette, fonts, dpi);
        field.Create(ClassName, label(), WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP,
            default, 0, 0, 0, 0, parent, id);
        return field;
    }

    public HWND Hwnd => Handle;

    /// <summary>The <see cref="ButtonKind.KeyList"/> at the field's right end, drawn again whenever the field is.</summary>
    public HWND ListButton { get; set; }

    /// <summary>Whether the field is waiting for keys: from a click, Space, or Enter until one chord is recorded.</summary>
    public bool Capturing => _capturing;

    /// <summary>The chord shown. Setting it drops a capture in progress and does not call the change callback.</summary>
    public KeyChord? Chord
    {
        get => _chord;
        set
        {
            _builder.Reset();
            _capturing = false;
            _chord = value;
            UpdateName();
            Redraw();
        }
    }

    /// <summary>Stops waiting for keys, keeping the chord shown before.</summary>
    public void CancelCapture()
    {
        if (_capturing)
        {
            EndCapture();
        }
    }

    public void SetTheme(Palette palette, Fonts fonts, uint dpi)
    {
        _palette = palette;
        _fonts = fonts;
        _dpi = dpi;
        Redraw();
    }

    /// <summary>Names the field and repaints it in the language shown now.</summary>
    public void Relabel()
    {
        UpdateName();
        Redraw();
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
                // Tab and Esc go to the dialog manager: focus moves on, and the field never traps the keyboard.
                MSG* msg = (MSG*)lParam.Value;
                if (msg is not null && (ushort)msg->wParam.Value is VK_TAB or VK_ESCAPE)
                {
                    return default;
                }

                return (LRESULT)(nint)(DLGC_WANTALLKEYS | DLGC_WANTCHARS);

            case PInvoke.WM_SETFOCUS:
                Redraw();
                return default;

            case PInvoke.WM_KILLFOCUS:
                // A capture cut short, for example by Win+R opening Run, changes nothing.
                EndCapture();
                return default;

            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.SetFocus(Handle);
                BeginCapture();
                return default;

            case PInvoke.WM_KEYDOWN:
            case PInvoke.WM_SYSKEYDOWN:
                var down = new Key((ushort)wParam.Value);
                if (!_capturing)
                {
                    // Space and Enter start listening, as a click does; the keys that follow are the chord.
                    if (message == PInvoke.WM_KEYDOWN && down.VirtualKey is VK_SPACE or VK_RETURN)
                    {
                        BeginCapture();
                    }
                }
                else if ((lParam.Value & RepeatBit) == 0 && ChordBuilder.IsCapturable(down))
                {
                    // Repeats are left out: holding the Enter that started listening must not record Enter.
                    _builder.KeyDown(down);
                }

                return default;

            case PInvoke.WM_KEYUP:
            case PInvoke.WM_SYSKEYUP:
                if (_capturing && _builder.KeyUp(new Key((ushort)wParam.Value)) is { } chord)
                {
                    _chord = chord;
                    EndCapture();
                    _changed(chord);
                }

                return default;

            // Not passed on: Alt and F10 would open the window menu, and characters would beep.
            case PInvoke.WM_CHAR:
            case PInvoke.WM_SYSCHAR:
                return default;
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
        Redraw();
    }

    private void EndCapture()
    {
        _builder.Reset();
        _capturing = false;
        UpdateName();
        Redraw();
    }

    private void Redraw()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        if (!ListButton.IsNull)
        {
            PInvoke.InvalidateRect(ListButton, (RECT*)null, false);
        }
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    /// <summary>Screen readers read the window text: "Tombol atau kombinasi: Ctrl+S".</summary>
    private void UpdateName() =>
        PInvoke.SetWindowText(Handle, _chord is null ? _label() : _label() + ": " + _chord);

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
        canvas.Fill(client, p.Background);

        // The frame goes on under the ▾, which draws its right end.
        RECT frame = client with { right = client.right + S(8) };
        canvas.StrokeRounded(frame, S(6), focused ? S(2) : Math.Max(1, S(1)), focused ? p.Ring : p.ControlBorder);

        RECT content = client with { left = client.left + S(10), right = client.right - S(6) };
        if (_capturing)
        {
            canvas.Label(Strings.KeyCaptureListening, content, _fonts.Body, p.MutedForeground);
        }
        else if (_chord is not null)
        {
            Keycaps.Paint(ref canvas, _chord.Keys, content.left, (client.top + client.bottom) / 2, content.right, S(22),
                _fonts.SmallStrong, p.Muted, p, _dpi);
        }
    }
}
