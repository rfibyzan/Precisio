using Precisio.App.Ui;
using Precisio.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Precisio.App.Editor;

internal sealed unsafe partial class EditorPage
{
    private const int SidePadding = 16;
    private const int ToolbarHeight = 56;
    private const int ToolbarButtonTop = 10;
    private const int ButtonHeight = 36;

    private RECT _toolbarLine;

    /// <summary>The top of the panel, where its line is, whether it is open or not.</summary>
    private int _panelTop;

    private int S(int pixels) => Scale.By(pixels, _dpi);

    private static RECT Rect(int x, int y, int width, int height) =>
        new() { left = x, top = y, right = x + width, bottom = y + height };

    /// <summary>Places the toolbar, the panel if it is open, and the list in what is left.</summary>
    private void Layout()
    {
        PInvoke.GetClientRect(Handle, out RECT client);
        HDC dc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(dc);
        try
        {
            int addWidth = ButtonPainter.Width(ref measure, _add, _fonts, _dpi);
            Place(_add.Hwnd, Rect(S(SidePadding), S(ToolbarButtonTop), addWidth, S(ButtonHeight)));
            int saveWidth = ButtonPainter.Width(ref measure, _save, _fonts, _dpi);
            Place(_save.Hwnd, Rect(client.right - S(SidePadding) - saveWidth, S(ToolbarButtonTop), saveWidth, S(ButtonHeight)));

            _toolbarLine = Rect(0, S(ToolbarHeight), client.right, Math.Max(1, S(1)));
            _panelTop = client.bottom - S(StepPanelLayout.Height);
            int listBottom = _panelOpen ? _panelTop : client.bottom;
            Place(_list.Handle, new RECT { top = _toolbarLine.bottom, right = client.right, bottom = listBottom });
            LayoutPanel(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(dc);
        }

        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
    }

    /// <summary>Places the panel's controls again, after a choice or a step that needs others.</summary>
    private void LayoutPanel()
    {
        HDC dc = PInvoke.CreateCompatibleDC(default);
        var measure = new Canvas(dc);
        try
        {
            LayoutPanel(ref measure);
        }
        finally
        {
            measure.Dispose();
            PInvoke.DeleteDC(dc);
        }

        RedrawPanel();
    }

    private static void Place(HWND hwnd, RECT rect) =>
        PInvoke.SetWindowPos(hwnd, default, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    private void RedrawPanel()
    {
        PInvoke.GetClientRect(Handle, out RECT area);
        area.top = _panelTop;
        PInvoke.InvalidateRect(Handle, &area, false);
    }

    private void RedrawAll()
    {
        PInvoke.InvalidateRect(Handle, (RECT*)null, false);
        foreach (OwnerButton button in _buttons)
        {
            PInvoke.InvalidateRect(button.Hwnd, (RECT*)null, false);
        }

        foreach (TextField field in _fields)
        {
            PInvoke.InvalidateRect(field.Edit, (RECT*)null, true);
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
            canvas.Fill(client, _palette.Background);
            canvas.Fill(_toolbarLine, _palette.Border);
            if (_panelOpen)
            {
                PaintPanel(ref canvas, client);
            }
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
}
