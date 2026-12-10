using Precisio.App.Resources;
using Precisio.App.Ui;
using Precisio.Core.Macros.Editing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

internal sealed unsafe partial class EditorWindow
{
    private const int ClientWidth = 760;
    private const int ClientHeight = 572;
    private const int ToolbarHeight = 58;
    private const int InspectorWidth = 382;
    private const int HeaderHeight = 28;
    private const int ButtonHeight = 36;

    private RECT _toolbarLine;
    private RECT _divider;
    private RECT _header;
    private RECT _inspector;
    private RECT _eyebrow;
    private RECT _title;
    private RECT _separator;

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };

    /// <summary>The window size for the design's client area; also the smallest the user can make it.</summary>
    private (int Width, int Height) MinimumSize()
    {
        var rect = new RECT { right = S(ClientWidth), bottom = S(TitleBar.Height) + S(ClientHeight) };
        PInvoke.AdjustWindowRectExForDpi(&rect, Style, false, default, _dpi);
        rect.top = 0; // The title bar is client area: no caption above it.
        return (rect.right - rect.left, rect.bottom - rect.top);
    }

    private void Layout()
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = client.right;
        int height = client.bottom;

        HDC dc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(dc);
        try
        {
            _titleBar!.Layout(width, _dpi);
            int top = _titleBar.Bottom(_dpi);
            int buttonTop = top + (S(ToolbarHeight) - S(ButtonHeight)) / 2;
            int addWidth = ButtonPainter.Width(ref measure, _add, _fonts, _dpi);
            Place(_add.Hwnd, Rect(S(16), buttonTop, addWidth, S(ButtonHeight)));
            int saveWidth = ButtonPainter.Width(ref measure, _save, _fonts, _dpi);
            Place(_save.Hwnd, Rect(width - S(16) - saveWidth, buttonTop, saveWidth, S(ButtonHeight)));
            _toolbarLine = Rect(0, top + S(ToolbarHeight), width, Math.Max(1, S(1)));

            int paneTop = _toolbarLine.bottom;
            int inspectorLeft = width - S(InspectorWidth);
            _divider = Rect(inspectorLeft - Math.Max(1, S(1)), paneTop, Math.Max(1, S(1)), height - paneTop);

            _header = Rect(S(16), paneTop + S(12), _divider.left - S(32), S(HeaderHeight));
            Place(_list.Handle, Rect(S(16), _header.bottom, _header.right - _header.left,
                Math.Max(0, height - S(12) - _header.bottom)));

            _inspector = Rect(inspectorLeft + S(20), paneTop + S(16), S(InspectorWidth) - S(40), height - paneTop - S(32));
            LayoutInspector(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(dc);
        }

        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    private void LayoutInspector()
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(dc);
        try
        {
            LayoutInspector(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(dc);
        }
    }

    private void LayoutInspector(ref Canvas measure)
    {
        _eyebrow = Rect(_inspector.left, _inspector.top, _inspector.right - _inspector.left, S(16));
        _title = Rect(_inspector.left, _eyebrow.bottom + S(2), _eyebrow.right - _eyebrow.left, S(24));
        _separator = Rect(_inspector.left, _title.bottom + S(20), _eyebrow.right - _eyebrow.left, Math.Max(1, S(1)));

        bool selected = _editor.Selected >= 0;
        int top = _separator.bottom + S(20);
        int duplicateWidth = ButtonPainter.Width(ref measure, _duplicate, _fonts, _dpi);
        Place(_duplicate.Hwnd, Rect(_inspector.left, top, duplicateWidth, S(ButtonHeight)));
        int deleteWidth = ButtonPainter.Width(ref measure, _delete, _fonts, _dpi);
        Place(_delete.Hwnd, Rect(_inspector.left + duplicateWidth + S(8), top, deleteWidth, S(ButtonHeight)));

        var show = selected ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE;
        PInvoke.ShowWindow(_duplicate.Hwnd, show);
        PInvoke.ShowWindow(_delete.Hwnd, show);
    }

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private void RedrawInspector()
    {
        RECT area = _inspector;
        PInvoke.InvalidateRect(Handle, &area, false);
    }

    private void RedrawHeader()
    {
        RECT area = _header;
        PInvoke.InvalidateRect(Handle, &area, false);
    }

    private void RedrawAll()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        _titleBar?.Invalidate();
        foreach (OwnerButton button in _buttons)
        {
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }
    }

    private void Paint()
    {
        HDC target = PInvoke.BeginPaint(Handle, out PAINTSTRUCT paint);
        PInvoke.GetClientRect(Handle, out RECT client);
        int width = Math.Max(1, client.right);
        int height = Math.Max(1, client.bottom);
        HDC dc = PInvoke.CreateCompatibleDC(target);
        HBITMAP bitmap = PInvoke.CreateCompatibleBitmap(target, width, height);
        HGDIOBJ oldBitmap = PInvoke.SelectObject(dc, bitmap);

        var canvas = new Canvas(dc);
        try
        {
            PaintContent(ref canvas, client);
        }
        finally
        {
            canvas.Dispose();
        }

        PInvoke.BitBlt(target, 0, 0, width, height, dc, 0, 0, ROP_CODE.SRCCOPY);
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
        canvas.Fill(_toolbarLine, p.Border);
        canvas.Fill(_divider, p.Border);

        canvas.Label(Strings.EditorSteps, _header, _fonts.BodyStrong, p.Foreground);
        if (_editor.Rows.Count > 0)
        {
            canvas.Label(StepText.Summary(_editor.Steps), _header, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_RIGHT);
        }

        if (_editor.Selected < 0)
        {
            RECT help = _inspector;
            help.bottom = help.top + S(40);
            canvas.Text(Strings.EditorInspectorEmpty, help, _fonts.Small, p.MutedForeground, DRAW_TEXT_FORMAT.DT_WORDBREAK);
            return;
        }

        StepRow row = _editor.Rows[_editor.Selected];
        canvas.Label(Format(Strings.EditorStepNumber, StepText.Group(row.Number)), _eyebrow, _fonts.TinyStrong, p.MutedForeground);
        canvas.Label(InspectorTitle(row), _title, _fonts.Title, p.Foreground);
        canvas.Fill(_separator, p.Border);
    }

    private static string InspectorTitle(StepRow row)
    {
        if (!row.IsBlockEnd)
        {
            return StepText.KindName(StepDefaults.KindOf(row.Step));
        }

        string end = StepText.Title(row);
        return end.Length == 0 ? end : char.ToUpperInvariant(end[0]) + end[1..];
    }
}
