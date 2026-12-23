using Precisio.App.Resources;
using Precisio.App.Ui;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Precisio.App;

/// <summary>Layout and painting of the Macro tab, after "Macro / Siap (ID)" and "Macro / Kosong (ID)".</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class MainWindow
{
    private RECT _fileCard;
    private RECT _speedTrack;
    private RECT _macroWarningBanner;

    /// <param name="y">The top of the page, below the tabs.</param>
    private void LayoutMacro(ref Canvas measure, int y)
    {
        int left = S(Padding);
        int width = S(ContentWidth);
        int right = left + width;
        int fieldHeight = S(36);
        int smallField = S(104);
        int gap = S(8);

        // Recording: the file card, then its buttons.
        AddText(Strings.Recording, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int cardHeight = S(62);
        if (_document.Macro.Steps.Count == 0)
        {
            // The help on how to start takes as many lines as it needs.
            int textWidth = width - S(12 + 36 + 12 + 12);
            cardHeight = Math.Max(cardHeight, S(11 + 20 + 2 + 11) + measure.MeasureHeight(MacroMetaText(), _fonts.Small, textWidth));
        }

        _fileCard = Rect(left, y, width, cardHeight);
        y += cardHeight + S(12);
        PlaceRow([_macroNew, _macroOpen, _macroSave, _macroEdit], left, right, y, fieldHeight, gap, ref measure);
        y += fieldHeight + S(20);

        _separator = Rect(left, y, width, Math.Max(1, S(1)));
        y += S(21);

        // Speed: heading with help on the right, then the presets.
        int helpWidth = measure.MeasureWidth(Strings.SpeedHelp, _fonts.Small) + S(2);
        AddText(Strings.Speed, Rect(left, y, width - helpWidth - S(12), S(20)), TextStyle.Heading);
        AddText(Strings.SpeedHelp, Rect(right - helpWidth, y + S(2), helpWidth, S(16)), TextStyle.Help);
        y += S(28);
        _speedTrack = Rect(left, y, width, fieldHeight);
        int inner = width - S(6);
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            int start = left + S(3) + inner * i / _speedButtons.Length;
            int end = left + S(3) + inner * (i + 1) / _speedButtons.Length;
            Place(_speedButtons[i].Hwnd, Rect(start, y + S(3), end - start, S(30)));
        }

        y += fieldHeight + S(20);

        // Repeat: one row per mode, each with its own field.
        AddText(Strings.Repeat, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int afterCount = PlaceRadio(_playCountMode, left, y + S(6), ref measure);
        PlaceField(_playCount, Rect(afterCount + gap, y, smallField, fieldHeight), ref measure);
        y += fieldHeight + S(2);
        PlaceRadio(_playForeverMode, left, y + S(6), ref measure);
        y += fieldHeight + S(2);
        int afterFor = PlaceRadio(_playForMode, left, y + S(6), ref measure);
        PlaceField(_playMinutes, Rect(afterFor + gap, y, smallField, fieldHeight), ref measure);
        y += fieldHeight + S(20);

        // Footer
        _footerLine = Rect(0, y, S(ClientWidth), Math.Max(1, S(1)));
        y += S(17);
        _macroWarningBanner = default;
        if (_macroWarning is { } warning)
        {
            int height = BannerHeight(warning, width, ref measure);
            _macroWarningBanner = Rect(left, y, width, height);
            y += height + S(12);
        }

        _messageBanner = default;
        if (_message is { } message)
        {
            int height = BannerHeight(message.Text(), width, ref measure);
            _messageBanner = Rect(left, y, width, height);
            y += height + S(12);
        }

        // Rekam and Putar share the row, as in "Macro / Siap".
        int half = (width - gap) / 2;
        Place(_record.Hwnd, Rect(left, y, half, S(40)));
        Place(_play.Hwnd, Rect(left + half + gap, y, width - half - gap, S(40)));
        y += S(40) + S(12);
        _statusRect = Rect(left, y, width, S(24));
        y += S(24) + S(16);
        _clientHeight = y;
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
        PaintFileCard(ref canvas, _fileCard);
        if (_macroWarning is { } warning)
        {
            PaintBanner(ref canvas, _macroWarningBanner, warning, Tone.Warning);
        }
    }

    private void PaintFileCard(ref Canvas canvas, RECT card)
    {
        Palette p = _palette;
        canvas.StrokeRounded(card, S(8), Math.Max(1, S(1)), p.Border);

        // A page with a folded corner and two lines of text.
        int box = S(36);
        RECT icon = Rect(card.left + S(12), card.top + (card.bottom - card.top - box) / 2, box, box);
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

        RECT title = card;
        title.left = icon.right + S(12);
        title.right -= S(12);
        title.top += S(11);
        title.bottom = title.top + S(20);
        canvas.Label(MacroTitleText(), title, _fonts.Body, p.Foreground);

        RECT meta = title;
        meta.top = title.bottom + S(2);
        if (_document.Macro.Steps.Count == 0)
        {
            meta.bottom = card.bottom;
            canvas.Text(MacroMetaText(), meta, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_WORDBREAK);
            return;
        }

        meta.bottom = meta.top + S(18);
        canvas.Label(MacroMetaText(), meta, _fonts.Small, p.MutedForeground);
    }
}
