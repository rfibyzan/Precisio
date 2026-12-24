using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Ui;

/// <summary>Places and paints a <see cref="TextField"/>: the EDIT inside a painted frame, the same way in every window.</summary>
internal static unsafe class FieldPainter
{
    /// <summary>Puts the EDIT inside <paramref name="frame"/>, leaving room for the prefix and the suffix.</summary>
    /// <param name="multiline">Fill the frame from the top instead of centring one line.</param>
    public static void Place(TextField field, RECT frame, ref Canvas measure, Fonts fonts, uint dpi, bool multiline = false)
    {
        field.Frame = frame;
        PInvoke.SendMessage(field.Edit, PInvoke.WM_SETFONT, (nuint)(nint)fonts.Body.Value, 0);
        PInvoke.SendMessage(field.Edit, Native.EM_SETMARGINS, Native.EC_LEFTMARGIN | Native.EC_RIGHTMARGIN, 0);

        int S(int pixels) => Scale.By(pixels, dpi);
        (int left, int right, int gap) = Insets(field);
        int prefix = field.Prefix is null ? 0 : measure.MeasureWidth(field.Prefix, fonts.Body) + S(gap);
        int suffix = field.Suffix is null ? 0 : measure.MeasureWidth(field.Suffix, fonts.Body) + S(gap);
        int width = frame.right - frame.left - S(left) - S(right) - prefix - suffix;
        int height = frame.bottom - frame.top;
        if (multiline)
        {
            Place(field.Edit, frame.left + S(left) + prefix, frame.top + S(8), width, height - S(16));
            return;
        }

        int lineHeight = LineHeight(fonts.Body);
        Place(field.Edit, frame.left + S(left) + prefix, frame.top + (height - lineHeight) / 2, width, lineHeight);
    }

    /// <summary>The space left of the prefix, right of the suffix, and between either and the value.</summary>
    private static (int Left, int Right, int Gap) Insets(TextField field) => field.Compact ? (10, 8, 6) : (12, 12, 8);

    /// <summary>The rounded frame: red with an error, the ring colour with focus, faded when disabled.</summary>
    public static void PaintFrame(ref Canvas canvas, TextField field, bool focused, Palette p, Fonts fonts, uint dpi)
    {
        int S(int pixels) => Scale.By(pixels, dpi);
        bool enabled = PInvoke.IsWindowEnabled(field.Edit);
        Rgb border = field.HasError ? p.Destructive : focused ? p.Ring : p.ControlBorder;
        if (!enabled)
        {
            border = border.Over(p.Background, 0.5);
        }

        canvas.FillRounded(field.Frame, S(6), p.Background);
        canvas.StrokeRounded(field.Frame, S(6), focused ? S(2) : Math.Max(1, S(1)), border);

        (int left, int right, _) = Insets(field);
        Rgb muted = enabled ? p.MutedForeground : p.MutedForeground.Over(p.Background, 0.5);
        if (field.Prefix is { } prefix)
        {
            RECT text = field.Frame;
            text.left += S(left);
            canvas.Label(prefix, text, fonts.Body, muted);
        }

        if (field.Suffix is { } suffix)
        {
            RECT text = field.Frame;
            text.right -= S(right);
            canvas.Label(suffix, text, fonts.Body, muted, DRAW_TEXT_FORMAT.DT_RIGHT);
        }
    }

    /// <summary>The answer to <c>WM_CTLCOLOREDIT</c> and <c>WM_CTLCOLORSTATIC</c> for a field's EDIT.</summary>
    public static LRESULT ColorEdit(HDC dc, bool enabled, Palette p)
    {
        PInvoke.SetTextColor(dc, (COLORREF)(enabled ? p.Foreground : p.MutedForeground).ColorRef);
        PInvoke.SetBkColor(dc, (COLORREF)p.Background.ColorRef);
        PInvoke.SetDCBrushColor(dc, (COLORREF)p.Background.ColorRef);
        return (LRESULT)(nint)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.DC_BRUSH).Value;
    }

    public static int LineHeight(HFONT font)
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        HGDIOBJ old = PInvoke.SelectObject(dc, font);
        PInvoke.GetTextMetrics(dc, out TEXTMETRICW metrics);
        PInvoke.SelectObject(dc, old);
        PInvoke.DeleteDC(dc);
        return metrics.tmHeight;
    }

    private static void Place(HWND hwnd, int x, int y, int width, int height) =>
        PInvoke.SetWindowPos(hwnd, default, x, y, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
}
