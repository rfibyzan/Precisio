using Precisio.Core.Input;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Precisio.App.Ui;

/// <summary>
/// Keyboard keys drawn as keycaps, one per key, the same everywhere the app shows a key. A step's icon stands on a blank
/// one, so the icons and keys of a list look alike.
/// </summary>
internal static class Keycaps
{
    private const int Gap = 4;
    private const int TextGap = 8;

    /// <summary>
    /// Draws a title about keys: the keys, then what happens to them ("[Ctrl] [S] Press"). When both don't fit, the
    /// keys give way, so the text always shows.
    /// </summary>
    /// <param name="text">Empty for the keys alone.</param>
    /// <param name="fill">The keycaps' face; it must differ from what is behind them.</param>
    public static void PaintTitle(ref Canvas canvas, IReadOnlyList<Key> keys, string text, RECT rect, int height,
        HFONT keyFont, HFONT textFont, Rgb fill, Rgb ink, Palette palette, uint dpi)
    {
        int textWidth = TextWidth(ref canvas, text, textFont, dpi);
        int end = Paint(ref canvas, keys, rect.left, (rect.top + rect.bottom) / 2, rect.right - textWidth, height, keyFont,
            fill, palette, dpi);
        if (textWidth > 0)
        {
            canvas.Label(text, rect with { left = end + Scale.By(TextGap, dpi) }, textFont, ink);
        }
    }

    /// <summary>The text with the gap before it; 0 without text.</summary>
    private static int TextWidth(ref Canvas canvas, string text, HFONT font, uint dpi) =>
        text.Length == 0 ? 0 : Scale.By(TextGap + 2, dpi) + canvas.MeasureWidth(text, font);

    /// <summary>Draws the keys left to right from <paramref name="x"/>, centred on <paramref name="centerY"/>.</summary>
    /// <param name="right">No key is drawn past this edge; the ones that don't fit become "…".</param>
    /// <returns>The right edge of what was drawn.</returns>
    public static int Paint(ref Canvas canvas, IReadOnlyList<Key> keys, int x, int centerY, int right, int height,
        HFONT font, Rgb fill, Palette palette, uint dpi)
    {
        int top = centerY - height / 2;
        int end = x;
        int ellipsis = canvas.MeasureWidth("…", font);
        bool cut = Measure(ref canvas, keys, height, font, dpi) > right - x;

        // A cut chord always says so: the keys before the … leave it room.
        int limit = cut ? right - ellipsis - Scale.By(Gap, dpi) : right;
        for (int i = 0; i < keys.Count; i++)
        {
            string name = keys[i].Name;
            int width = CapWidth(ref canvas, name, height, font, dpi);
            if (x + width > limit)
            {
                if (x + ellipsis <= right)
                {
                    canvas.Label("…", new RECT { left = x, top = top, right = x + ellipsis, bottom = top + height }, font,
                        palette.Foreground);
                    end = x + ellipsis;
                }

                break;
            }

            PaintCap(ref canvas, name, new RECT { left = x, top = top, right = x + width, bottom = top + height }, font,
                fill, palette, dpi);
            end = x + width;
            x = end + Scale.By(Gap, dpi);
        }

        return end;
    }

    /// <summary>The width <see cref="Paint"/> needs to draw every key.</summary>
    public static int Measure(ref Canvas canvas, IReadOnlyList<Key> keys, int height, HFONT font, uint dpi)
    {
        int width = 0;
        for (int i = 0; i < keys.Count; i++)
        {
            width += CapWidth(ref canvas, keys[i].Name, height, font, dpi) + (i > 0 ? Scale.By(Gap, dpi) : 0);
        }

        return width;
    }

    /// <summary>At least square, like a letter key on a keyboard.</summary>
    private static int CapWidth(ref Canvas canvas, string name, int height, HFONT font, uint dpi) =>
        Math.Max(height, canvas.MeasureWidth(name, font) + Scale.By(14, dpi));

    /// <summary>One keycap with a name on it.</summary>
    public static void PaintCap(ref Canvas canvas, string name, RECT cap, HFONT font, Rgb fill, Palette palette, uint dpi)
    {
        RECT face = PaintBlank(ref canvas, cap, fill, palette, dpi);
        canvas.Label(name, face, font, palette.Foreground, DRAW_TEXT_FORMAT.DT_CENTER);
    }

    /// <summary>
    /// A keycap with nothing on it. The edge shows as a thin outline with a thicker lip below the face, which makes it
    /// read as a key.
    /// </summary>
    /// <returns>The face, where the name or icon goes.</returns>
    public static RECT PaintBlank(ref Canvas canvas, RECT cap, Rgb fill, Palette palette, uint dpi)
    {
        int line = Math.Max(1, Scale.By(1, dpi));
        canvas.FillRounded(cap, Scale.By(5, dpi), palette.KeycapEdge);
        var face = new RECT
        {
            left = cap.left + line,
            top = cap.top + line,
            right = cap.right - line,
            bottom = cap.bottom - line - Scale.By(2, dpi),
        };
        canvas.FillRounded(face, Scale.By(4, dpi), fill);
        return face;
    }
}
