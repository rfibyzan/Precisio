using Precisio.Core.Input;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Precisio.App.Ui;

/// <summary>Keyboard keys drawn as small keycaps, one box per key, as in the step list.</summary>
internal static class Keycaps
{
    /// <summary>Draws the keys left to right from <paramref name="x"/>, centred on <paramref name="centerY"/>.</summary>
    /// <param name="right">No key is drawn past this edge; the ones that don't fit become "…".</param>
    /// <returns>The right edge of what was drawn.</returns>
    public static int Paint(ref Canvas canvas, IReadOnlyList<Key> keys, int x, int centerY, int right, int height,
        HFONT font, Rgb fill, Rgb border, Rgb ink, uint dpi)
    {
        int S(int pixels) => Scale.By(pixels, dpi);
        int top = centerY - height / 2;
        int end = x;
        for (int i = 0; i < keys.Count; i++)
        {
            string name = keys[i].Name;
            int width = Math.Max(height, canvas.MeasureWidth(name, font) + S(12));
            if (x + width > right)
            {
                int ellipsis = canvas.MeasureWidth("…", font);
                if (x + ellipsis <= right)
                {
                    canvas.Label("…", new RECT { left = x, top = top, right = x + ellipsis, bottom = top + height }, font, ink);
                    end = x + ellipsis;
                }

                break;
            }

            var cap = new RECT { left = x, top = top, right = x + width, bottom = top + height };
            canvas.FillRounded(cap, S(4), fill);
            canvas.StrokeRounded(cap, S(4), Math.Max(1, S(1)), border);
            canvas.Label(name, cap, font, ink, DRAW_TEXT_FORMAT.DT_CENTER);
            end = cap.right;
            x = cap.right + S(4);
        }

        return end;
    }
}
