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
        double hover = disabled ? 0 : button.Motion.Hover;
        double check = button.Motion.Check;
        Rgb quiet = pressed ? p.Muted.Over(p.Foreground, 0.92) : p.Muted.Over(p.Background, hover);
        Rgb choiceBorder = p.Foreground.Over(p.ControlBorder, hover);
        canvas.Fill(rect, surface);

        switch (button.Kind)
        {
            case ButtonKind.Segment:
                if (button.Group is { } group && group.TryGetPill(button, out RECT pill))
                {
                    canvas.FillRounded(pill, radius, p.Background);
                }

                // Semibold too: the pill alone is too close to the track's colour to tell the choice by.
                canvas.Label(button.Text, rect, button.Checked ? fonts.BodyStrong : fonts.Body,
                    Fade(button.Checked ? p.Foreground : p.Foreground.Over(p.MutedForeground, hover)), DRAW_TEXT_FORMAT.DT_CENTER);
                break;

            case ButtonKind.Select:
            {
                canvas.FillRounded(rect, radius, quiet);
                canvas.StrokeRounded(rect, radius, Math.Max(1, S(1)), Fade(p.ControlBorder));
                RECT text = rect;
                text.left += S(12);
                text.right -= S(28);
                canvas.Label(button.Text, text, fonts.Body, Fade(p.Foreground));
                PaintChevron(ref canvas, rect.right - S(18), rect, Fade(p.MutedForeground), dpi);
                break;
            }

            case ButtonKind.KeyList:
            {
                // The frame begins in the key field on the left, which draws its own part of it.
                bool ringed = !button.Beside.IsNull && PInvoke.GetFocus() == button.Beside;
                RECT frame = rect with { left = rect.left - S(8) };
                canvas.FillRounded(frame, radius, quiet);
                int line = Math.Max(1, S(1));
                canvas.Fill(rect with { right = rect.left + line }, p.Border);
                canvas.StrokeRounded(frame, radius, ringed ? S(2) : line, ringed ? p.Ring : Fade(p.ControlBorder));
                PaintChevron(ref canvas, (rect.left + rect.right) / 2f, rect, Fade(p.MutedForeground), dpi);
                break;
            }

            case ButtonKind.Dismiss:
            {
                canvas.FillRounded(rect, radius, quiet);
                float cx = (rect.left + rect.right) / 2f;
                float cy = (rect.top + rect.bottom) / 2f;
                float arm = 4.5f * dpi / 96f;
                float stroke = Math.Max(1.25f, S(1) * 1.5f);
                Rgb ink = Fade(p.Foreground.Over(p.MutedForeground, hover));
                canvas.Line(cx - arm, cy - arm, cx + arm, cy + arm, stroke, ink);
                canvas.Line(cx + arm, cy - arm, cx - arm, cy + arm, stroke, ink);
                break;
            }

            case ButtonKind.Radio:
            {
                float cx = rect.left + S(8);
                float cy = (rect.top + rect.bottom) / 2f;
                float thin = Math.Max(1, S(1));
                float thick = Math.Max(1.5f, S(2));
                canvas.StrokeCircle(cx, cy, S(8), thin + (thick - thin) * (float)check, Fade(p.Primary.Over(choiceBorder, check)));
                if (check > 0)
                {
                    canvas.FillCircle(cx, cy, S(4) * (float)check, Fade(p.Primary));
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
                if (check > 0)
                {
                    // The box fills while the mark is drawn: its short arm, then its long one.
                    canvas.FillRounded(box, corner, Fade(p.Primary.Over(p.Background, check)));
                    const float ShortArm = 0.35f;
                    float first = Math.Min(1, (float)check / ShortArm);
                    float second = Math.Max(0, ((float)check - ShortArm) / (1 - ShortArm));
                    float stroke = Math.Max(1.5f, S(1) * 1.75f);
                    float x = box.left;
                    float y = box.top;
                    canvas.Line(x + S(4), y + S(8), x + S(4) + S(3) * first, y + S(8) + S(3) * first, stroke, Fade(p.PrimaryForeground));
                    if (second > 0)
                    {
                        canvas.Line(x + S(7), y + S(11), x + S(7) + S(5) * second, y + S(11) - S(6) * second, stroke, Fade(p.PrimaryForeground));
                    }
                }

                if (check < 1)
                {
                    canvas.StrokeRounded(box, corner, Math.Max(1, S(1)), Fade(p.Primary.Over(choiceBorder, check)));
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

                // Red gets darker: fading it would take the white label below 4.5:1.
                fill = fill.Over(button.Danger ? Rgb.Hex(0x000000) : p.Background, pressed ? 0.8 : 1 - 0.1 * hover);
                canvas.FillRounded(rect, radius, Fade(fill));

                // On red, and on the paler fill of a hovered button, a faded hint falls below 4.5:1.
                Rgb hintInk = button.Danger || pressed ? ink : ink.Over(fill, 0.6 + 0.15 * hover);
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(ink), Fade(hintInk), fonts, dpi);
                break;
            }

            case ButtonKind.Secondary:
            {
                Rgb fill = p.Secondary.Over(p.Foreground, pressed ? 0.9 : 1 - 0.04 * hover);
                canvas.FillRounded(rect, radius, fill);
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(p.Foreground), Fade(p.MutedForeground), fonts, dpi);
                break;
            }

            case ButtonKind.Ghost:
            {
                canvas.FillRounded(rect, radius, quiet);
                Rgb ink = button.Danger ? p.DestructiveText : p.Foreground;
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(ink), Fade(p.MutedForeground), fonts, dpi);
                break;
            }

            case ButtonKind.Outline:
                canvas.FillRounded(rect, radius, quiet);
                canvas.StrokeRounded(rect, radius, Math.Max(1, S(1)), Fade(p.Input));
                PaintCenteredLabel(ref canvas, rect, button.Text, button.Hint, Fade(p.Foreground), Fade(p.MutedForeground), fonts, dpi);
                break;
        }

        if (focusRing)
        {
            canvas.StrokeRounded(rect, radius, S(2), p.Ring);
            if (button.Kind == ButtonKind.Primary)
            {
                // The ring has the fill's colour, or nearly; a gap sets them apart.
                RECT gap = new() { left = rect.left + S(2), top = rect.top + S(2), right = rect.right - S(2), bottom = rect.bottom - S(2) };
                canvas.StrokeRounded(gap, radius - S(2), S(2), surface);
            }
        }
    }

    /// <summary>⌄, 8 px wide, centred on <paramref name="cx"/> and in the height of <paramref name="rect"/>.</summary>
    private static void PaintChevron(ref Canvas canvas, float cx, RECT rect, Rgb ink, uint dpi)
    {
        float cy = (rect.top + rect.bottom) / 2f;
        float arm = Scale.By(4, dpi);
        float stroke = Math.Max(1.25f, Scale.By(1, dpi) * 1.5f);
        canvas.Line(cx - arm, cy - arm / 2, cx, cy + arm / 2, stroke, ink);
        canvas.Line(cx, cy + arm / 2, cx + arm, cy - arm / 2, stroke, ink);
    }

    /// <summary>
    /// The answer to <c>WM_CTLCOLORBTN</c>: what Windows erases a button with before <c>WM_DRAWITEM</c>. Its own light
    /// grey would flash when a button appears, most of all in dark mode.
    /// </summary>
    public static LRESULT EraseColor(HDC dc, ButtonKind? kind, Palette p)
    {
        PInvoke.SetDCBrushColor(dc, (COLORREF)(kind == ButtonKind.Segment ? p.Muted : p.Background).ColorRef);
        return (LRESULT)(nint)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.DC_BRUSH).Value;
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

    /// <summary>The width a button needs for its label and hint, with <paramref name="padding"/> on each side.</summary>
    public static int Width(ref Canvas measure, OwnerButton button, Fonts fonts, uint dpi, int padding = 16)
    {
        int width = measure.MeasureWidth(button.Text, fonts.Body);
        if (button.Hint is { } hint)
        {
            width += Scale.By(8, dpi) + measure.MeasureWidth(hint, fonts.Small);
        }

        return width + Scale.By(2 * padding, dpi);
    }
}
