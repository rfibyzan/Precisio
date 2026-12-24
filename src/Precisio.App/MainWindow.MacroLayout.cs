using Precisio.App.Resources;
using Precisio.App.Ui;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Precisio.App;

/// <summary>Layout and painting of the Macro tab, after "Macro / Ready" and "Macro / Empty".</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class MainWindow
{
    private const int RecordingHeight = 156;
    private const int SpeedHeight = 90;
    private const int RepetitionHeight = 166;

    private RECT _fileRow;
    private RECT _speedTrack;

    /// <param name="left">The left edge of what is in the cards.</param>
    private void LayoutMacro(ref Canvas measure, int left, int right)
    {
        int width = right - left;
        int fieldHeight = S(36);
        int smallField = S(104);
        int gap = S(8);

        // Recording: the file, then its buttons.
        int card = HeaderBottom + 1 + Card.Gap;
        int y = AddCard(card, RecordingHeight);
        AddText(Strings.Recording, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        _fileRow = Rect(left, y, width, S(54));
        PlaceRow([_macroNew, _macroOpen, _macroSave, _macroEdit], left, right, _fileRow.bottom + S(12), fieldHeight, gap, ref measure);

        // Speed: heading with help on the right, then the presets.
        card += RecordingHeight + Card.Gap;
        y = AddCard(card, SpeedHeight);
        AddText(Strings.Speed, Rect(left, y, width, S(20)), TextStyle.Heading);
        AddBesideHeading(Strings.SpeedHelp, right, y, TextStyle.Help, ref measure);
        y += S(28);
        _speedTrack = Rect(left, y, width, fieldHeight);
        int inner = width - S(6);
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            int start = left + S(3) + inner * i / _speedButtons.Length;
            int end = left + S(3) + inner * (i + 1) / _speedButtons.Length;
            Place(_speedButtons[i].Hwnd, Rect(start, y + S(3), end - start, S(30)));
        }

        // Repeat: one row per mode, each with its own field.
        card += SpeedHeight + Card.Gap;
        y = AddCard(card, RepetitionHeight);
        AddText(Strings.Repeat, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int afterCount = PlaceRadio(_playCountMode, left, y + S(6), ref measure);
        PlaceField(_playCount, Rect(afterCount + gap, y, smallField, fieldHeight), ref measure);
        y += fieldHeight + S(2);
        PlaceRadio(_playForeverMode, left, y + S(6), ref measure);
        y += fieldHeight + S(2);
        int afterFor = PlaceRadio(_playForMode, left, y + S(6), ref measure);
        PlaceField(_playMinutes, Rect(afterFor + gap, y, smallField, fieldHeight), ref measure);

        LayoutMacroFooter();
    }

    /// <summary>Record and Play share the row, on the Macro tab as in the editor.</summary>
    private void LayoutMacroFooter()
    {
        RECT row = LayoutFooter();
        int gap = S(8);
        int half = (row.right - row.left - gap) / 2;
        Place(_record.Hwnd, row with { right = row.left + half });
        Place(_play.Hwnd, row with { left = row.left + half + gap });
    }

    /// <summary>Lays buttons out in one row: each as wide as its label, plus an equal share of what is left.</summary>
    private void PlaceRow(OwnerButton[] row, int left, int right, int y, int height, int gap, ref Canvas measure)
    {
        var widths = new int[row.Length];
        int spare = right - left - gap * (row.Length - 1);
        for (int i = 0; i < row.Length; i++)
        {
            widths[i] = measure.MeasureWidth(row[i].Text, _fonts.Body);
            spare -= widths[i];
        }

        int x = left;
        for (int i = 0; i < row.Length; i++)
        {
            int width = i == row.Length - 1 ? right - x : widths[i] + spare / row.Length;
            Place(row[i].Hwnd, Rect(x, y, width, height));
            x += width + gap;
        }
    }

    private void PaintMacroContent(ref Canvas canvas)
    {
        Palette p = _palette;
        canvas.FillRounded(_speedTrack, S(8), p.Muted);
        PaintFile(ref canvas, _fileRow);
    }

    /// <summary>The macro's file name and length, or how to get one.</summary>
    private void PaintFile(ref Canvas canvas, RECT row)
    {
        Palette p = _palette;

        // A page with a folded corner and two lines of text.
        int box = S(36);
        RECT icon = Rect(row.left, row.top + (row.bottom - row.top - box) / 2, box, box);
        canvas.FillRounded(icon, S(6), p.Muted);
        float stroke = Math.Max(1.25f, S(1) * 1.5f);
        float pageLeft = icon.left + S(11);
        float pageTop = icon.top + S(9);
        float pageRight = icon.right - S(11);
        float pageBottom = icon.bottom - S(9);
        float fold = S(5);
        Rgb ink = p.Foreground;
        canvas.Line(pageLeft, pageTop, pageRight - fold, pageTop, stroke, ink);
        canvas.Line(pageRight - fold, pageTop, pageRight, pageTop + fold, stroke, ink);
        canvas.Line(pageRight, pageTop + fold, pageRight, pageBottom, stroke, ink);
        canvas.Line(pageRight, pageBottom, pageLeft, pageBottom, stroke, ink);
        canvas.Line(pageLeft, pageBottom, pageLeft, pageTop, stroke, ink);
        float lineLeft = pageLeft + S(3);
        float lineRight = pageRight - S(3);
        float middle = (pageTop + pageBottom) / 2 + S(1);
        canvas.Line(lineLeft, middle, lineRight, middle, stroke, ink);
        canvas.Line(lineLeft, middle + S(4), lineRight - S(2), middle + S(4), stroke, ink);

        bool empty = _document.Macro.Steps.Count == 0;
        RECT title = row;
        title.left = icon.right + S(12);
        title.top += empty ? 0 : S(8);
        title.bottom = title.top + S(20);
        canvas.Label(MacroTitleText(), title, _fonts.Body, p.Foreground);

        RECT meta = title;
        meta.top = title.bottom + S(2);
        if (empty)
        {
            // Two lines. A long Record hotkey would need a third; the Record button names it as well.
            meta.bottom = row.bottom;
            string help = MacroMetaText();
            bool fits = canvas.MeasureHeight(help, _fonts.Small, meta.right - meta.left) <= meta.bottom - meta.top;
            canvas.Text(fits ? help : Strings.MacroNoneHelpNoHotkey, meta, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_WORDBREAK);
            return;
        }

        meta.bottom = meta.top + S(18);
        canvas.Label(MacroMetaText(), meta, _fonts.Small, p.MutedForeground);
    }
}
