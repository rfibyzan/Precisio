using System.Globalization;
using Precisio.App.Resources;
using Precisio.App.Ui;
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
    private const int Padding = 16;
    private const int ContentWidth = ClientWidth - 2 * Padding;

    private readonly List<TextItem> _texts = [];
    private RECT _tabTrack;
    private RECT _separator;
    private RECT _footerLine;
    private RECT _statusRect;
    private RECT _warningBanner;
    private RECT _messageBanner;
    private int _clientHeight;

    private enum TextStyle
    {
        Heading,
        Label,
        Body,
        Help,
    }

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private void Layout(bool resizeWindow)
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

        if (resizeWindow)
        {
            (int width, int height) = WindowSize();
            PInvoke.SetWindowPos(Handle, default, 0, 0, width, height,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }
    }

    private void LayoutWith(ref Canvas measure)
    {
        _texts.Clear();
        int left = S(Padding);
        int width = S(ContentWidth);
        int right = left + width;
        int fieldHeight = S(36);
        int smallField = S(104);
        _titleBar!.Layout(S(ClientWidth), _dpi);
        int y = _titleBar.Bottom(_dpi) + S(16);

        // Tabs
        _tabTrack = Rect(left, y, width, fieldHeight);
        int segment = (width - S(6)) / 2;
        Place(_tabAutoClicker.Hwnd, Rect(left + S(3), y + S(3), segment, S(30)));
        Place(_tabMacro.Hwnd, Rect(left + S(3) + segment, y + S(3), segment, S(30)));
        y += fieldHeight + S(20);

        if (_page == Page.Macro)
        {
            LayoutMacro(ref measure, y);
            return;
        }

        // Interval
        AddText(Strings.Interval, Rect(left, y, width, S(20)), TextStyle.Heading);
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

        _warningBanner = default;
        if (_showFastIntervalWarning)
        {
            int height = BannerHeight(Strings.WarningFastInterval, width, ref measure);
            _warningBanner = Rect(left, y, width, height);
            y += height + S(12);
        }

        int besideField = width - smallField - S(12);
        AddText(Strings.IntervalJitter, Rect(left, y, besideField, S(20)), TextStyle.Body);
        AddText(Strings.IntervalJitterHelp, Rect(left, y + S(20), besideField, S(16)), TextStyle.Help);
        PlaceField(_intervalJitter, Rect(right - smallField, y, smallField, fieldHeight), ref measure);
        y += fieldHeight + S(16);

        _separator = Rect(left, y, width, Math.Max(1, S(1)));
        y += S(17);

        // Button and click type
        int half = (width - S(12)) / 2;
        AddText(Strings.MouseButton, Rect(left, y, half, S(16)), TextStyle.Label);
        AddText(Strings.ClickType, Rect(left + half + S(12), y, half, S(16)), TextStyle.Label);
        y += S(20);
        Place(_buttonSelect.Hwnd, Rect(left, y, half, fieldHeight));
        Place(_clickTypeSelect.Hwnd, Rect(left + half + S(12), y, half, fieldHeight));
        y += fieldHeight + S(20);

        // Repeat
        AddText(Strings.Repeat, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int x2 = PlaceRadio(_repeatUntilStopped, left, y + S(6), ref measure) + S(20);
        int afterCount = PlaceRadio(_repeatCountMode, x2, y + S(6), ref measure);
        PlaceField(_repeatCount, Rect(afterCount + S(8), y, smallField, fieldHeight), ref measure);
        y += fieldHeight + S(20);

        // Position
        AddText(Strings.Position, Rect(left, y, width, S(20)), TextStyle.Heading);
        y += S(28);
        int x4 = PlaceRadio(_positionCursor, left, y, ref measure) + S(20);
        PlaceRadio(_positionFixed, x4, y, ref measure);
        y += S(24) + S(8);
        int pickWidth = S(64);
        int jitterWidth = S(84);
        int coordinate = (width - pickWidth - jitterWidth - 3 * S(8)) / 2;
        PlaceField(_x, Rect(left, y, coordinate, fieldHeight), ref measure);
        PlaceField(_y, Rect(left + coordinate + S(8), y, coordinate, fieldHeight), ref measure);
        PlaceField(_positionJitter, Rect(left + 2 * (coordinate + S(8)), y, jitterWidth, fieldHeight), ref measure);
        Place(_pick.Hwnd, Rect(right - pickWidth, y, pickWidth, fieldHeight));
        y += fieldHeight + S(20);

        // Footer
        _footerLine = Rect(0, y, S(ClientWidth), Math.Max(1, S(1)));
        y += S(17);
        _messageBanner = default;
        if (_message is { } message)
        {
            int height = BannerHeight(message.Text, width, ref measure);
            _messageBanner = Rect(left, y, width, height);
            y += height + S(12);
        }

        Place(_start.Hwnd, Rect(left, y, width, S(40)));
        y += S(40) + S(12);
        _statusRect = Rect(left, y, width, S(24));
        y += S(24) + S(16);
        _clientHeight = y;
    }

    private (int Width, int Height) WindowSize()
    {
        var rect = new RECT { right = S(ClientWidth), bottom = _clientHeight };
        PInvoke.AdjustWindowRectExForDpi(&rect, Style, false, default, _dpi);
        rect.top = 0; // The title bar is client area: no caption above it.
        return (rect.right - rect.left, rect.bottom - rect.top);
    }

    private void PlaceField(TextField field, RECT frame, ref Canvas measure)
    {
        field.Frame = frame;
        PInvoke.SendMessage(field.Edit, PInvoke.WM_SETFONT, (nuint)(nint)_fonts.Body.Value, 0);
        PInvoke.SendMessage(field.Edit, Native.EM_SETMARGINS, Native.EC_LEFTMARGIN | Native.EC_RIGHTMARGIN, 0);

        int suffix = field.Suffix is null ? 0 : measure.MeasureWidth(field.Suffix, _fonts.Body) + S(8);
        int lineHeight = LineHeight(_fonts.Body);
        int height = frame.bottom - frame.top;
        Place(field.Edit, Rect(
            frame.left + S(12),
            frame.top + (height - lineHeight) / 2,
            frame.right - frame.left - S(24) - suffix,
            lineHeight));
    }

    /// <summary>Sizes a radio to its label and returns its right edge.</summary>
    private int PlaceRadio(OwnerButton radio, int x, int y, ref Canvas measure)
    {
        int width = S(24) + measure.MeasureWidth(radio.Text, _fonts.Body) + S(4);
        Place(radio.Hwnd, Rect(x, y, width, S(24)));
        return x + width;
    }

    private int BannerHeight(string text, int width, ref Canvas measure) =>
        measure.MeasureHeight(text, _fonts.Small, width - S(12 + 16 + 8 + 12)) + 2 * S(10);

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private void AddText(string text, RECT rect, TextStyle style) => _texts.Add(new TextItem(text, rect, style));

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };

    private int LineHeight(HFONT font)
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        HGDIOBJ old = PInvoke.SelectObject(dc, font);
        PInvoke.GetTextMetrics(dc, out TEXTMETRICW metrics);
        PInvoke.SelectObject(dc, old);
        PInvoke.DeleteDC(dc);
        return metrics.tmHeight;
    }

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
        canvas.Fill(client, p.Background);
        _titleBar!.Paint(ref canvas, client.right, p, _fonts, _dpi);
        canvas.FillRounded(_tabTrack, S(8), p.Muted);

        foreach (TextItem item in _texts)
        {
            (HFONT font, Rgb color) = item.Style switch
            {
                TextStyle.Heading => (_fonts.BodyStrong, p.Foreground),
                TextStyle.Body => (_fonts.Body, p.Foreground),
                TextStyle.Help => (_fonts.Small, p.MutedForeground),
                _ => (_fonts.Small, p.MutedForeground),
            };
            canvas.Label(item.Text, item.Rect, font, color);
        }

        HWND focus = PInvoke.GetFocus();
        foreach (TextField field in _fields)
        {
            if (field.Page == _page)
            {
                PaintFieldFrame(ref canvas, field, focus == field.Edit);
            }
        }

        if (_page == Page.Macro)
        {
            PaintMacroContent(ref canvas);
        }
        else if (_showFastIntervalWarning)
        {
            PaintBanner(ref canvas, _warningBanner, Strings.WarningFastInterval, Tone.Warning);
        }

        canvas.Fill(_separator, p.Border);
        canvas.Fill(_footerLine, p.Border);

        if (_message is { } message)
        {
            PaintBanner(ref canvas, _messageBanner, message.Text, message.Tone);
        }

        PaintStatus(ref canvas, _statusRect);
    }

    private void PaintFieldFrame(ref Canvas canvas, TextField field, bool focused)
    {
        Palette p = _palette;
        bool enabled = PInvoke.IsWindowEnabled(field.Edit);
        Rgb border = field.HasError ? p.Destructive : focused ? p.Ring : p.ControlBorder;
        if (!enabled)
        {
            border = border.Over(p.Background, 0.5);
        }

        canvas.FillRounded(field.Frame, S(6), p.Background);
        canvas.StrokeRounded(field.Frame, S(6), focused ? S(2) : Math.Max(1, S(1)), border);

        if (field.Suffix is { } suffix)
        {
            RECT text = field.Frame;
            text.right -= S(12);
            Rgb color = enabled ? p.MutedForeground : p.MutedForeground.Over(p.Background, 0.5);
            canvas.Label(suffix, text, _fonts.Body, color, DRAW_TEXT_FORMAT.DT_RIGHT);
        }
    }

    private void PaintBanner(ref Canvas canvas, RECT rect, string text, Tone tone)
    {
        Palette p = _palette;
        (Rgb fill, Rgb ink) = tone == Tone.Warning
            ? (p.WarningMuted, p.Warning)
            : (p.Destructive.Over(p.Background, p.IsDark ? 0.2 : 0.08), p.DestructiveText);
        canvas.FillRounded(rect, S(6), fill);

        // Warning sign: a triangle with an exclamation mark.
        float size = S(14);
        float iconLeft = rect.left + S(12);
        float iconTop = rect.top + S(10) + S(1);
        float stroke = Math.Max(1.25f, S(1) * 1.5f);
        canvas.Line(iconLeft + size / 2, iconTop, iconLeft + size, iconTop + size, stroke, ink);
        canvas.Line(iconLeft + size, iconTop + size, iconLeft, iconTop + size, stroke, ink);
        canvas.Line(iconLeft, iconTop + size, iconLeft + size / 2, iconTop, stroke, ink);
        canvas.Line(iconLeft + size / 2, iconTop + size * 0.4f, iconLeft + size / 2, iconTop + size * 0.65f, stroke, ink);
        canvas.FillCircle(iconLeft + size / 2, iconTop + size * 0.82f, stroke * 0.6f, ink);

        RECT textRect = rect;
        textRect.left += S(12 + 16 + 8);
        textRect.right -= S(12);
        textRect.top += S(10);
        textRect.bottom -= S(10);
        canvas.Text(text, textRect, _fonts.Small, ink, DRAW_TEXT_FORMAT.DT_WORDBREAK);
    }

    private void PaintStatus(ref Canvas canvas, RECT row)
    {
        Palette p = _palette;
        canvas.Fill(row, p.Background);

        // The tabs are locked during a run, so the tab in front is the one running.
        bool running = IsRunning;
        string badge = running ? Strings.StatusRunning : Strings.StatusReady;
        (Rgb badgeFill, Rgb badgeInk, Rgb dot) = running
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

        // Right: "Emergency stop [Esc]".
        const string key = "Esc";
        int keyWidth = canvas.MeasureWidth(key, _fonts.Tiny) + S(12);
        RECT keyRect = Rect(row.right - keyWidth, row.top + S(2), keyWidth, S(20));
        canvas.FillRounded(keyRect, S(4), p.Muted);
        canvas.StrokeRounded(keyRect, S(4), Math.Max(1, S(1)), p.Border);
        canvas.Label(key, keyRect, _fonts.Tiny, p.MutedForeground, DRAW_TEXT_FORMAT.DT_CENTER);
        int emergencyWidth = canvas.MeasureWidth(Strings.EmergencyStop, _fonts.Small);
        RECT emergency = Rect(keyRect.left - S(8) - emergencyWidth, row.top, emergencyWidth, row.bottom - row.top);
        canvas.Label(Strings.EmergencyStop, emergency, _fonts.Small, p.MutedForeground);

        // Middle: "1.284 klik · 00:00:06".
        RECT progress = row;
        progress.left = badgeRect.right + S(12);
        progress.right = emergency.left - S(12);
        canvas.Label(_page == Page.Macro ? MacroProgressText() : ProgressText(), progress, _fonts.Small, p.MutedForeground);
    }

    private string ProgressText()
    {
        ClickerSession? session = _session ?? _lastSession;
        int clicks = session?.Clicks ?? 0;

        string text = string.Format(CultureInfo.InvariantCulture, Strings.ClickCount, GroupThousands(clicks));
        if (session is not null)
        {
            TimeSpan elapsed = session.Elapsed;
            text += $" · {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }

        return text;
    }

    private LRESULT ColorEdit(HDC dc, bool enabled)
    {
        Palette p = _palette;
        PInvoke.SetTextColor(dc, (COLORREF)(enabled ? p.Foreground : p.MutedForeground).ColorRef);
        PInvoke.SetBkColor(dc, (COLORREF)p.Background.ColorRef);
        PInvoke.SetDCBrushColor(dc, (COLORREF)p.Background.ColorRef);
        return (LRESULT)(nint)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.DC_BRUSH).Value;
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
