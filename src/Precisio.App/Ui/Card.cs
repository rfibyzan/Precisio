using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>The cards that group the settings of a page. Lengths are 96-DPI pixels.</summary>
internal static class Card
{
    /// <summary>From the card's edge to its content: the border and the padding.</summary>
    public const int Inset = 13;

    /// <summary>Between two cards, and between the first one and what is above it.</summary>
    public const int Gap = 12;

    public static void Paint(ref Canvas canvas, RECT card, Palette palette, uint dpi)
    {
        canvas.FillRounded(card, Scale.By(8, dpi), palette.Card);
        canvas.StrokeRounded(card, Scale.By(8, dpi), Math.Max(1, Scale.By(1, dpi)), palette.Border);
    }
}
