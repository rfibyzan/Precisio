using System.Globalization;
using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Settings;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App;

/// <summary>Layout and painting. All lengths are 96-DPI design pixels passed through <see cref="S"/>.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
internal sealed unsafe partial class MainWindow
{
    private const int ClientWidth = 400;

    /// <summary>One height for every page, with or without a message: the window never changes size.</summary>
    private const int ClientHeight = 662;
    private const int Padding = 16;
    private const int ContentWidth = ClientWidth - 2 * Padding;

    /// <summary>The line below the tabs; the cards begin under it.</summary>
    private const int HeaderBottom = 92;
    private const int IntervalHeight = 158;
    private const int ClickHeight = 158;
    private const int PositionHeight = 94;

    // The bottom of every page with a run button.
    private const int FooterTop = 553;
    private const int RunButtonTop = 570;
    private const int RunButtonHeight = 40;
    private const int StatusTop = 616;
    private const int StatusHeight = 36;
    private const int BadgeHeight = 24;

    private readonly List<TextItem> _texts = [];
    private readonly List<RECT> _cards = [];
    private RECT _tabTrack;
    private RECT _headerLine;
    private RECT _footerLine;
    private RECT _statusRect;

    private enum TextStyle
    {
        Heading,
        Label,
        Body,
        Help,
        Warning,
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private void Layout()
    {
        HDC measureDc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(measureDc);
        try
        {
            LayoutWith(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(measureDc);
        }
    }

    private void LayoutWith(ref Canvas measure)
    {
        _texts.Clear();
        _cards.Clear();
        int left = S(Padding);
        int width = S(ContentWidth);
        int fieldHeight = S(36);
        int smallField = S(104);
        _titleBar!.Layout(S(ClientWidth), _dpi);
        if (_settingsPage is not null)
        {
            // Settings covers everything below the title bar; nothing of the tabs is painted.
            _tabTrack = _headerLine = _footerLine = _statusRect = default;
            return;
        }

        if (_editorPage is not null)
        {
            // The editor covers the tabs; the run buttons and the status row below it stay.
            _tabTrack = _headerLine = default;
            LayoutMacroFooter();
            return;
        }

        // Tabs
        int y = _titleBar.Bottom(_dpi) + S(4);
        _tabTrack = Rect(left, y, width, fieldHeight);
        int segment = (width - S(6)) / 2;
        Place(_tabAutoClicker.Hwnd, Rect(left + S(3), y + S(3), segment, S(30)));
        Place(_tabMacro.Hwnd, Rect(left + S(3) + segment, y + S(3), segment, S(30)));
        _headerLine = Rect(0, S(HeaderBottom), S(ClientWidth), Math.Max(1, S(1)));

        // Inside the cards
        left += S(Card.Inset);
        width -= 2 * S(Card.Inset);
        int right = left + width;
        if (_page == Page.Macro)
        {
            LayoutMacro(ref measure, left, right);
            return;
        }

        // Interval
        int card = HeaderBottom + 1 + Card.Gap;
        y = AddCard(card, IntervalHeight);
        AddText(Strings.Interval, Rect(left, y, width, S(20)), TextStyle.Heading);
        if (_showFastIntervalWarning)
        {
            AddBesideHeading(Strings.WarningFastInterval, right, y, TextStyle.Warning, ref measure);
        }

        y += S(28);
        int column = (width - 3 * S(8)) / 4;
        TextField[] parts = [_hours, _minutes, _seconds, _milliseconds];
        for (int i = 0; i < parts.Length; i++)
        {
            int x = left + i * (column + S(8));
            AddText(parts[i].Name, Rect(x, y, column, S(16)), TextStyle.Label);
            PlaceField(parts[i], Rect(x, y + S(20), column, fieldHeight), ref measure);
        }

        y += S(20) + fieldHeight + S(12);
        int besideField = width - smallField - S(12);
        AddText(Strings.IntervalJitter, Rect(left, y, besideField, S(20)), TextStyle.Body);
        AddText(Strings.IntervalJitterHelp, Rect(left, y + S(20), besideField, S(16)), TextStyle.Help);
        PlaceField(_intervalJitter, Rect(right - smallField, y, smallField, fieldHeight), ref measure);

        // Click: the button, the type, and how often
        card += IntervalHeight + Card.Gap;
        y = AddCard(card, ClickHeight);
        AddText(Strings.Click, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int half = (width - S(12)) / 2;
        AddText(Strings.MouseButton, Rect(left, y, half, S(16)), TextStyle.Label);
        AddText(Strings.ClickType, Rect(left + half + S(12), y, half, S(16)), TextStyle.Label);
        y += S(20);
        Place(_buttonSelect.Hwnd, Rect(left, y, half, fieldHeight));
        Place(_clickTypeSelect.Hwnd, Rect(left + half + S(12), y, half, fieldHeight));
        y += fieldHeight + S(12);
        int afterStopped = PlaceRadio(_repeatUntilStopped, left, y + S(6), ref measure) + S(16);
        int afterCount = PlaceRadio(_repeatCountMode, afterStopped, y + S(6), ref measure);
        PlaceField(_repeatCount, Rect(afterCount + S(8), y, smallField, fieldHeight), ref measure);

        // Position: its choice stands beside the heading
        card += ClickHeight + Card.Gap;
        y = AddCard(card, PositionHeight);
        AddText(Strings.Position, Rect(left, y, width, S(20)), TextStyle.Heading);
        int fixedLeft = right + S(4) - RadioWidth(_positionFixed, ref measure);
        PlaceRadio(_positionFixed, fixedLeft, y - S(2), ref measure);
        PlaceRadio(_positionCursor, fixedLeft - S(12) - RadioWidth(_positionCursor, ref measure), y - S(2), ref measure);
        y += S(32);
        int pickWidth = S(60);
        int jitterWidth = S(84);
        int coordinate = (width - pickWidth - jitterWidth - 3 * S(8)) / 2;
        PlaceField(_x, Rect(left, y, coordinate, fieldHeight), ref measure);
        PlaceField(_y, Rect(left + coordinate + S(8), y, coordinate, fieldHeight), ref measure);
        PlaceField(_positionJitter, Rect(left + 2 * (coordinate + S(8)), y, jitterWidth, fieldHeight), ref measure);
        Place(_pick.Hwnd, Rect(right - pickWidth, y, pickWidth, fieldHeight));
        Place(_start.Hwnd, LayoutFooter());
    }

    /// <summary>Adds a card as wide as the page's content.</summary>
    /// <param name="top">In 96-DPI pixels, as <paramref name="height"/>.</param>
    /// <returns>The top of what is in it.</returns>
    private int AddCard(int top, int height)
    {
        _cards.Add(Rect(S(Padding), S(top), S(ContentWidth), S(height)));
        return S(top + Card.Inset);
    }

    /// <summary>Places the footer's line and the status row, the same on every page.</summary>
    /// <returns>Where the run buttons go.</returns>
    private RECT LayoutFooter()
    {
        _footerLine = Rect(0, S(FooterTop), S(ClientWidth), Math.Max(1, S(1)));
        _statusRect = Rect(S(Padding), S(StatusTop), S(ContentWidth), S(StatusHeight));
        return Rect(S(Padding), S(RunButtonTop), S(ContentWidth), S(RunButtonHeight));
    }

    private (int Width, int Height) WindowSize()
    {
        var rect = new RECT { right = S(ClientWidth), bottom = S(ClientHeight) };
        PInvoke.AdjustWindowRectExForDpi(&rect, Style, false, default, _dpi);
        rect.top = 0; // The title bar is client area: no caption above it.
        return (rect.right - rect.left, rect.bottom - rect.top);
    }

    private void PlaceField(TextField field, RECT frame, ref Canvas measure) =>
        FieldPainter.Place(field, frame, ref measure, _fonts, _dpi);

    /// <summary>Sizes a radio to its label and returns its right edge.</summary>
    private int PlaceRadio(OwnerButton radio, int x, int y, ref Canvas measure)
    {
        int width = RadioWidth(radio, ref measure);
        Place(radio.Hwnd, Rect(x, y, width, S(24)));
        return x + width;
    }

    /// <summary>The circle, the label, and room for the focus ring after it.</summary>
    private int RadioWidth(OwnerButton radio, ref Canvas measure) =>
        S(24) + measure.MeasureWidth(radio.Text, _fonts.Body) + S(4);

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private void AddText(string text, RECT rect, TextStyle style) => _texts.Add(new TextItem(text, rect, style));

    /// <summary>Small text at the right end of a heading's line.</summary>
    /// <param name="y">The top of the heading.</param>
    private void AddBesideHeading(string text, int right, int y, TextStyle style, ref Canvas measure)
    {
        int width = measure.MeasureWidth(text, _fonts.Small) + S(2);
        AddText(text, Rect(right - width, y + S(2), width, S(16)), style);
    }

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);

        // While clicking, only the status line changes, a few times a second: repaint just that strip.
        bool statusOnly = Contains(_statusRect, paint.rcPaint);
        RECT area = statusOnly ? _statusRect : client;
        int width = area.right - area.left;
        int height = area.bottom - area.top;

        // Paint off-screen and copy once, so nothing flickers.
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);

        var canvas = new Canvas(dc);
        try
        {
            if (statusOnly)
            {
                PaintStatus(ref canvas, Rect(0, 0, width, height));
            }
            else
            {
                PaintContent(ref canvas, client);
            }
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, area.left, area.top, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
        PInvoke.SelectObject(dc, oldBitmap);
        PInvoke.DeleteObject(bitmap);
        PInvoke.DeleteDC(dc);
        PInvoke.EndPaint(Handle, &paint);
    }

    private void PaintContent(ref Canvas canvas, RECT client)
    {
        Palette p = _palette;
        canvas.Fill(client, p.Card);
        _titleBar!.Paint(ref canvas, client.right, p, _fonts, _dpi);
        if (_settingsPage is not null)
        {
            return; // The page paints itself.
        }

        if (_editorPage is null)
        {
            PaintTab(ref canvas);
        }

        canvas.Fill(_footerLine, p.Border);
        PaintStatus(ref canvas, _statusRect);
    }

    private void PaintTab(ref Canvas canvas)
    {
        Palette p = _palette;
        canvas.FillRounded(_tabTrack, S(8), p.Muted);
        canvas.Fill(_headerLine with { bottom = _footerLine.top }, p.Page);
        canvas.Fill(_headerLine, p.Border);
        foreach (RECT card in _cards)
        {
            Card.Paint(ref canvas, card, p, _dpi);
        }

        foreach (TextItem item in _texts)
        {
            (HFONT font, Rgb color) = item.Style switch
            {
                TextStyle.Heading => (_fonts.BodyStrong, p.Foreground),
                TextStyle.Body => (_fonts.Body, p.Foreground),
                TextStyle.Warning => (_fonts.Small, p.Warning),
                _ => (_fonts.Small, p.MutedForeground),
            };
            canvas.Label(item.Text, item.Rect, font, color);
        }

        HWND focus = PInvoke.GetFocus();
        foreach (TextField field in _fields)
        {
            if (field.Page == _page)
            {
                FieldPainter.PaintFrame(ref canvas, field, focus == field.Edit, _palette, _fonts, _dpi);
            }
        }

        if (_page == Page.Macro)
        {
            PaintMacroContent(ref canvas);
        }
    }

    /// <summary>
    /// What the status row says instead of how far the last run got: what is wrong in the editor's fields, the last
    /// message, or else what the macro has to be warned about. <c>null</c> without any, and during a run, when the row
    /// shows the key that stops it.
    /// </summary>
    private Message? StatusMessage() =>
        IsRunning ? null
        : _editorPage?.Error is { } error ? new Message(() => error, Tone.Error)
        : _message ?? (_page == Page.Macro ? _macroWarning : null);

    /// <summary>A warning sign and at most two lines of text.</summary>
    private void PaintMessage(ref Canvas canvas, RECT strip, Message message)
    {
        Rgb ink = message.Tone == Tone.Warning ? _palette.Warning : _palette.DestructiveText;

        // A triangle with an exclamation mark.
        float size = S(14);
        float iconLeft = strip.left;
        float iconTop = (strip.top + strip.bottom - size) / 2;
        float stroke = Math.Max(1.25f, S(1) * 1.5f);
        canvas.Line(iconLeft + size / 2, iconTop, iconLeft + size, iconTop + size, stroke, ink);
        canvas.Line(iconLeft + size, iconTop + size, iconLeft, iconTop + size, stroke, ink);
        canvas.Line(iconLeft, iconTop + size, iconLeft + size / 2, iconTop, stroke, ink);
        canvas.Line(iconLeft + size / 2, iconTop + size * 0.4f, iconLeft + size / 2, iconTop + size * 0.65f, stroke, ink);
        canvas.FillCircle(iconLeft + size / 2, iconTop + size * 0.82f, stroke * 0.6f, ink);

        string text = message.Text();
        RECT lines = strip;
        lines.left += S(14 + 8);
        int spare = strip.bottom - strip.top - canvas.MeasureHeight(text, _fonts.Small, lines.right - lines.left);
        lines.top += Math.Max(0, spare / 2);
        canvas.Text(text, lines, _fonts.Small, ink,
            DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_EDITCONTROL | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);
    }

    private void PaintStatus(ref Canvas canvas, RECT strip)
    {
        Palette p = _palette;
        canvas.Fill(strip, p.Card);
        if (StatusMessage() is { } message)
        {
            PaintMessage(ref canvas, strip, message);
            return;
        }

        RECT row = strip;
        row.top += (strip.bottom - strip.top - S(BadgeHeight)) / 2;
        row.bottom = row.top + S(BadgeHeight);

        // The tabs are locked during a run, so the tab in front is the one running.
        bool running = IsRunning;
        bool recording = _recording is not null;
        string badge = recording ? Strings.StatusRecording : running ? Strings.StatusRunning : Strings.StatusReady;
        (Rgb badgeFill, Rgb badgeInk, Rgb dot) = recording
            ? (p.Destructive.Over(p.Card, p.IsDark ? 0.2 : 0.08), p.DestructiveText, p.DestructiveText)
            : running
            ? (p.SuccessMuted, p.Success, p.Success)
            : (p.Secondary, p.Foreground, p.MutedForeground);
        int badgeWidth = S(10) + S(6) + S(6) + canvas.MeasureWidth(badge, _fonts.SmallStrong) + S(10);
        RECT badgeRect = Rect(row.left, row.top, badgeWidth, row.bottom - row.top);
        canvas.FillRounded(badgeRect, (badgeRect.bottom - badgeRect.top) / 2f, badgeFill);
        float centerY = (row.top + row.bottom) / 2f;
        canvas.FillCircle(row.left + S(10) + S(3), centerY, S(3), dot);
        RECT badgeText = badgeRect;
        badgeText.left += S(10) + S(6) + S(6);
        canvas.Label(badge, badgeText, _fonts.SmallStrong, badgeInk);

        // Right: "Emergency stop [Esc]"; while recording, which sends nothing and leaves Esc to record, the record
        // hotkey, or nothing when that is cleared (the Stop button is the way then).
        KeyChord? stopKey = recording ? _bindings.Record : _bindings.Emergency;
        RECT emergency = Rect(row.right, row.top, 0, row.bottom - row.top);
        if (stopKey is not null)
        {
            string stopLabel = recording ? Strings.StopRecordingHint : Strings.EmergencyStop;
            int keysLeft = row.right - Keycaps.Measure(ref canvas, stopKey.Keys, S(20), _fonts.Tiny, _dpi);
            Keycaps.Paint(ref canvas, stopKey.Keys, keysLeft, (row.top + row.bottom) / 2, row.right, S(20), _fonts.Tiny,
                p.Muted, p, _dpi);
            int emergencyWidth = canvas.MeasureWidth(stopLabel, _fonts.Small);
            emergency = Rect(keysLeft - S(8) - emergencyWidth, row.top, emergencyWidth, row.bottom - row.top);
            canvas.Label(stopLabel, emergency, _fonts.Small, p.MutedForeground);
        }

        // Middle: "1,284 clicks · 00:00:06", or in the editor "7 steps · 00:12".
        RECT progress = row;
        progress.left = badgeRect.right + S(12);
        progress.right = emergency.left - S(12);
        string text = _editorPage is not null && !running ? StepText.Summary(_document.Macro.Steps)
            : _page == Page.Macro ? MacroProgressText()
            : ProgressText();
        canvas.Label(text, progress, _fonts.Small, p.MutedForeground);
    }

    private string ProgressText()
    {
        ClickerSession? session = _session ?? _lastSession;
        int clicks = session?.Clicks ?? 0;

        string text = string.Format(CultureInfo.InvariantCulture, Plural.Pick(clicks, Strings.ClickCountOne, Strings.ClickCount),
            GroupThousands(clicks));
        if (session is not null)
        {
            TimeSpan elapsed = session.Elapsed;
            text += $" · {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }

        return text;
    }

    private void DrawButton(DRAWITEMSTRUCT* item)
    {
        if (_buttons.Find(b => b.Hwnd == item->hwndItem) is { } button)
        {
            ButtonPainter.Draw(item, button, _palette, _fonts, _dpi);
        }
    }

    private sealed record TextItem(string Text, RECT Rect, TextStyle Style);
}
