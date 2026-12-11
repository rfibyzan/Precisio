using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>
/// Precisio's logo: a rounded square with a ring and a dot. The title bar and the tray icon draw it here;
/// tools/logo/New-PrecisioIcon.ps1 draws the same shape into the <c>.ico</c>.
/// </summary>
internal static class Logo
{
    /// <summary>The design's size: the other lengths are in these units.</summary>
    private const float Units = 18;

    /// <summary>Paints the logo filling <paramref name="box"/>, a square.</summary>
    public static void Paint(ref Canvas canvas, RECT box, Rgb tile, Rgb mark)
    {
        float size = box.right - box.left;
        float unit = size / Units;

        // Below 18 px the mark keeps its 18 px size and the ring is 2 px thick: thinner turns grey.
        float markUnit = Math.Max(1, unit);
        float ring = size < Units ? 2 : 1.5f * unit;

        canvas.FillRounded(box, 5 * unit, tile);
        float centerX = box.left + size / 2;
        float centerY = box.top + size / 2;
        canvas.StrokeCircle(centerX, centerY, 4.5f * markUnit, ring, mark);
        canvas.FillCircle(centerX, centerY, markUnit, mark);
    }
}
