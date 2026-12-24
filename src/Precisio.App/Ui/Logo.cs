using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>
/// Precisio's logo: on a blue tile, a "P" with a square corner and an open bowl, and a target's dot inside the bowl. The
/// title bar and the tray icon draw it here; tools/logo/New-PrecisioIcon.ps1 draws the same shape into the <c>.ico</c>.
/// </summary>
internal static class Logo
{
    // The logo's own colours, the same in light and dark mode.
    private static readonly Rgb s_tileTop = Rgb.Hex(0x3B82F6);
    private static readonly Rgb s_tileBottom = Rgb.Hex(0x1D4ED8);
    private static readonly Rgb s_mark = Rgb.Hex(0xFFFFFF);

    /// <summary>
    /// Paints the logo filling <paramref name="box"/>, a square. The design is 256 units wide; every edge of the "P" is
    /// rounded to whole pixels, so its strokes stay sharp at 16 px.
    /// </summary>
    public static void Paint(ref Canvas canvas, RECT box)
    {
        int size = box.right - box.left;
        float unit = size / 256f;
        int Pixels(float units) => (int)MathF.Round(units * unit);

        canvas.FillRoundedGradient(box, 62 * unit, s_tileTop, s_tileBottom);

        int stroke = Math.Max(2, Pixels(24));
        int width = 2 * Pixels(69);
        int height = 2 * Pixels(90);
        int bowl = 2 * Pixels(62);
        int left = box.left + (size - width) / 2;
        int top = box.top + (size - height) / 2;

        // The middle of each stroke.
        float half = stroke / 2f;
        float stem = left + half;
        float upper = top + half;
        float lower = top + bowl - half;
        float radius = (lower - upper) / 2;
        float turn = left + width - half - radius;
        float open = left + stroke + Math.Max(1, Pixels(18)) + half;

        canvas.Line(stem, top + height - half, stem, upper, stroke, s_mark);
        canvas.Line(stem, upper, turn, upper, stroke, s_mark);
        canvas.Arc(turn - radius, upper, 2 * radius, 2 * radius, 270, 180, stroke, s_mark);
        canvas.Line(turn, lower, Math.Min(open, turn), lower, stroke, s_mark);
        canvas.FillCircle(left + width / 2f, top + bowl / 2f, Math.Max(1, Pixels(18)), s_mark);
    }
}
