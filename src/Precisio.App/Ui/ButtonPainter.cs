using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;

namespace Precisio.App.Ui;

/// <summary>Paints an <see cref="OwnerButton"/> for <c>WM_DRAWITEM</c>, the same way in every window.</summary>
internal static unsafe class ButtonPainter
{
    public static void Draw(DRAWITEMSTRUCT* item, OwnerButton button, Palette palette, Fonts fonts, uint dpi)
    {
        RECT bounds = item->rcItem;
        int width = bounds.right - bounds.left;
        int height = bounds.bottom - bounds.top;
        HDC dc = PInvoke.CreateCompatibleDC(item->hDC);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(item->hDC, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);

        uint state = (uint)item->itemState;
        var canvas = new Canvas(dc);
        try
        {
            Paint(ref canvas, button, new RECT { right = width, bottom = height }, state, palette, fonts, dpi);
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

    private static void Paint(ref Canvas canvas, OwnerButton button, RECT rect, uint state, Palette p, Fonts fonts, uint dpi)
    {
        int S(int pixels) => Scale.By(pixels, dpi);
        bool pressed = (state & Native.ODS_SELECTED) != 0;
        bool disabled = (state & Native.ODS_DISABLED) != 0;
        bool focusRing = (state & Native.ODS_FOCUS) != 0 && (state & Native.ODS_NOFOCUSRECT) == 0;
        Rgb surface = button.Kind == ButtonKind.Segment ? p.Muted : p.Background;
        Rgb Fade(Rgb color) => disabled ? color.Over(surface, 0.5) : color;
        float radius = S(6);
        canvas.Fill(rect, surface);

        switch (button.Kind)
        {
            case ButtonKind.Segment:
                if (button.Checked)
                {
                    canvas.FillRounded(rect, radius, p.Background);
                }

                canvas.Label(button.Text, rect, fonts.Body,
                    Fade(button.Checked ? p.Foreground : p.MutedForeground), DRAW_TEXT_FORMAT.DT_CENTER);
                break;

            case ButtonKind.Select:
            {
                canvas.FillRounded(rect, radius, pressed ? p.Muted : p.Background);
                canvas.StrokeRounded(rect, radius, Math.Max(1, S(1)), Fade(p.ControlBorder));
                RECT text = rect;
                text.left += S(12);
                text.right -= S(36);
                canvas.Label(button.Text, text, fonts.Body, Fade(p.Foreground));
                float cx = rect.right - S(18);
                float cy = (rect.top + rect.bottom) / 2f;
                float arm = S(4);
                float stroke = Math.Max(1.25f, S(1) * 1.5f);
                canvas.Line(cx - arm, cy - arm / 2, cx, cy + arm / 2, stroke, Fade(p.MutedForeground));
                canvas.Line(cx, cy + arm / 2, cx + arm, cy - arm / 2, stroke, Fade(p.MutedForeground));
                break;
            }

            case ButtonKind.Radio:
            {
                float cx = rect.left + S(8);
                float cy = (rect.top + rect.bottom) / 2f;
                if (button.Checked)
                {
                    canvas.StrokeCircle(cx, cy, S(8), Math.Max(1.5f, S(2)), Fade(p.Primary));
                    canvas.FillCircle(cx, cy, S(4), Fade(p.Primary));
                }
                else
                {
                    canvas.StrokeCircle(cx, cy, S(8), Math.Max(1, S(1)), Fade(p.ControlBorder));
                }

                RECT text = rect;
                text.left += S(24);
                canvas.Label(button.Text, text, fonts.Body, Fade(p.Foreground));
                radius = S(4);
                break;
            }

            case ButtonKind.Checkbox:
            {
                int size = S(16);
                int top = (rect.top + rect.bottom - size) / 2;
                var box = new RECT { left = rect.left, top = top, right = rect.left + size, bottom = top + size };
                float corner = S(4);
                if (button.Checked)
                {
                    canvas.FillRounded(box, corner, Fade(p.Primary));
                    float stroke = Math.Max(1.5f, S(1) * 1.75f);
                    float x = box.left;
                    float y = box.top;
                    canvas.Line(x + S(4), y + S(8), x + S(7), y + S(11), stroke, Fade(p.PrimaryForeground));
                    canvas.Line(x + S(7), y + S(11), x + S(12), y + S(5), stroke, Fade(p.PrimaryForeground));
                }
                else
                {
                    canvas.StrokeRounded(box, corner, Math.Max(1, S(1)), Fade(p.ControlBorder));
                }

                RECT text = rect;
                text.left += S(24);
                canvas.Label(button.Text, text, fonts.Body, Fade(p.Foreground));
                radius = S(4);
                break;
            }

            case ButtonKind.Primary:
            {
                Rgb fill = button.Danger ? p.Destructive : p.Primary;
                Rgb ink = button.Danger ? p.DestructiveForeground : p.PrimaryForeground;
                if (pressed)
                {
                    fill = fill.Over(p.Background, 0.85);
                }

                canvas.FillRounded(rect, radius, Fade(fill));
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(ink), Fade(ink.Over(fill, 0.6)), fonts, dpi);
                break;
            }

            case ButtonKind.Secondary:
            {
                Rgb fill = pressed ? p.Secondary.Over(p.Foreground, 0.9) : p.Secondary;
                canvas.FillRounded(rect, radius, fill);
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(p.Foreground), Fade(p.MutedForeground), fonts, dpi);
                break;
            }

            case ButtonKind.Ghost:
            {
                if (pressed)
                {
                    canvas.FillRounded(rect, radius, p.Muted);
                }

                Rgb ink = button.Danger ? p.DestructiveText : p.Foreground;
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(ink), Fade(p.MutedForeground), fonts, dpi);
                break;
            }

            case ButtonKind.Outline:
                canvas.FillRounded(rect, radius, pressed ? p.Muted : p.Background);
                canvas.StrokeRounded(rect, radius, Math.Max(1, S(1)), Fade(p.Input));
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(p.Foreground), Fade(p.MutedForeground), fonts, dpi);
                break;
        }

        if (focusRing)
        {
            canvas.StrokeRounded(rect, radius, S(2), p.Ring);
        }
    }

    private static void PaintCenteredLabel(ref Canvas canvas, RECT rect, string text, string? hint, Rgb ink, Rgb hintInk, Fonts fonts, uint dpi)
    {
        int S(int pixels) => Scale.By(pixels, dpi);
        int textWidth = canvas.MeasureWidth(text, fonts.Body);
        int hintWidth = hint is null ? 0 : S(8) + canvas.MeasureWidth(hint, fonts.Small);
        int x = rect.left + (rect.right - rect.left - textWidth - hintWidth) / 2;
        RECT label = rect;
        label.left = x;
        label.right = x + textWidth + S(2);
        canvas.Label(text, label, fonts.Body, ink);
        if (hint is not null)
        {
            RECT hintRect = rect;
            hintRect.left = label.right - S(2) + S(8);
            canvas.Label(hint, hintRect, fonts.Small, hintInk);
        }
    }

    /// <summary>The width a button needs for its label and hint, with 16 px padding on each side.</summary>
    public static int Width(ref Canvas measure, OwnerButton button, Fonts fonts, uint dpi)
    {
        int width = measure.MeasureWidth(button.Text, fonts.Body);
        if (button.Hint is { } hint)
        {
            width += Scale.By(8, dpi) + measure.MeasureWidth(hint, fonts.Small);
        }

        return width + Scale.By(32, dpi);
    }
}
