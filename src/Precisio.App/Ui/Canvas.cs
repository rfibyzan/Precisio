using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Graphics.GdiPlus;

namespace Precisio.App.Ui;

/// <summary>
/// Draws on a device context: GDI for flat fills and ClearType text, GDI+ for anti-aliased rounded shapes.
/// Lengths passed in are already in physical pixels.
/// </summary>
internal unsafe ref struct Canvas
{
    private readonly HDC _dc;
    private GpGraphics* _graphics;

    public Canvas(HDC dc)
    {
        _dc = dc;
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
    }

    /// <summary>
    /// Draws shapes on a GDI+ image, keeping its transparency, which GDI would lose. Takes over
    /// <paramref name="graphics"/>. Shapes only: <see cref="Fill"/> and text need a device context.
    /// </summary>
    public Canvas(GpGraphics* graphics)
    {
        _dc = default;
        Configure(graphics);
        _graphics = graphics;
    }

    public void Fill(RECT rect, Rgb color)
    {
        EndShapes();
        PInvoke.SetDCBrushColor(_dc, (COLORREF)color.ColorRef);
        PInvoke.FillRect(_dc, &rect, (HBRUSH)(void*)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.DC_BRUSH));
    }

    public void FillRounded(RECT rect, float radius, Rgb color)
    {
        GpPath* path = RoundedPath(rect, radius, inset: 0);
        GpSolidFill* brush = null;
        PInvoke.GdipCreateSolidFill(color.Argb, &brush);
        PInvoke.GdipFillPath(Graphics, (GpBrush*)brush, path);
        PInvoke.GdipDeleteBrush((GpBrush*)brush);
        PInvoke.GdipDeletePath(path);
    }

    /// <summary>A rounded shape whose colour runs from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
    public void FillRoundedGradient(RECT rect, float radius, Rgb top, Rgb bottom)
    {
        GpPath* path = RoundedPath(rect, radius, inset: 0);
        PointF from = new() { X = rect.left, Y = rect.top };
        PointF to = new() { X = rect.left, Y = rect.bottom };
        GpLineGradient* brush = null;

        // Flipped tiling: past either end the colour goes on from that end instead of jumping to the other.
        PInvoke.GdipCreateLineBrush(&from, &to, top.Argb, bottom.Argb, WrapMode.WrapModeTileFlipXY, &brush);
        PInvoke.GdipFillPath(Graphics, (GpBrush*)brush, path);
        PInvoke.GdipDeleteBrush((GpBrush*)brush);
        PInvoke.GdipDeletePath(path);
    }

    /// <summary>Fills only the part of a rounded shape that lies inside <paramref name="part"/>.</summary>
    public void FillRoundedPart(RECT rect, float radius, RECT part, Rgb color)
    {
        PInvoke.GdipSetClipRectI(Graphics, part.left, part.top, part.right - part.left, part.bottom - part.top,
            CombineMode.CombineModeReplace);
        FillRounded(rect, radius, color);
        PInvoke.GdipResetClip(Graphics);
    }

    /// <summary>Strokes inside <paramref name="rect"/>, like a CSS border.</summary>
    public void StrokeRounded(RECT rect, float radius, float width, Rgb color)
    {
        GpPath* path = RoundedPath(rect, radius - width / 2, inset: width / 2);
        GpPen* pen = Pen(color, width);
        PInvoke.GdipDrawPath(Graphics, pen, path);
        PInvoke.GdipDeletePen(pen);
        PInvoke.GdipDeletePath(path);
    }

    public void FillCircle(float centerX, float centerY, float radius, Rgb color)
    {
        GpSolidFill* brush = null;
        PInvoke.GdipCreateSolidFill(color.Argb, &brush);
        PInvoke.GdipFillEllipse(Graphics, (GpBrush*)brush, centerX - radius, centerY - radius, radius * 2, radius * 2);
        PInvoke.GdipDeleteBrush((GpBrush*)brush);
    }

    public void StrokeCircle(float centerX, float centerY, float radius, float width, Rgb color)
    {
        GpPen* pen = Pen(color, width);
        float r = radius - width / 2;
        PInvoke.GdipDrawEllipse(Graphics, pen, centerX - r, centerY - r, r * 2, r * 2);
        PInvoke.GdipDeletePen(pen);
    }

    /// <summary>A filled triangle with corners rounded by <paramref name="soft"/>, which goes beyond the points.</summary>
    public void FillTriangle(float x1, float y1, float x2, float y2, float x3, float y3, float soft, Rgb color)
    {
        GpPath* path = null;
        PInvoke.GdipCreatePath(FillMode.FillModeAlternate, &path);
        PInvoke.GdipAddPathLine(path, x1, y1, x2, y2);
        PInvoke.GdipAddPathLine(path, x2, y2, x3, y3);
        PInvoke.GdipClosePathFigure(path);
        GpSolidFill* brush = null;
        PInvoke.GdipCreateSolidFill(color.Argb, &brush);
        PInvoke.GdipFillPath(Graphics, (GpBrush*)brush, path);
        PInvoke.GdipDeleteBrush((GpBrush*)brush);
        GpPen* pen = Pen(color, soft * 2);
        PInvoke.GdipDrawPath(Graphics, pen, path);
        PInvoke.GdipDeletePen(pen);
        PInvoke.GdipDeletePath(path);
    }

    /// <summary>Part of the ellipse in <paramref name="bounds"/>; angles in degrees, clockwise from 3 o'clock.</summary>
    public void Arc(RECT bounds, float startDegrees, float sweepDegrees, float width, Rgb color) =>
        Arc(bounds.left, bounds.top, bounds.right - bounds.left, bounds.bottom - bounds.top, startDegrees, sweepDegrees, width, color);

    /// <summary>Part of the ellipse in a box that need not lie on whole pixels.</summary>
    public void Arc(float left, float top, float boxWidth, float boxHeight, float startDegrees, float sweepDegrees, float width, Rgb color)
    {
        GpPen* pen = Pen(color, width);
        PInvoke.GdipDrawArc(Graphics, pen, left, top, boxWidth, boxHeight, startDegrees, sweepDegrees);
        PInvoke.GdipDeletePen(pen);
    }

    public void Line(float x1, float y1, float x2, float y2, float width, Rgb color)
    {
        GpPen* pen = Pen(color, width);
        PInvoke.GdipDrawLine(Graphics, pen, x1, y1, x2, y2);
        PInvoke.GdipDeletePen(pen);
    }

    public void Text(string text, RECT rect, HFONT font, Rgb color, DRAW_TEXT_FORMAT format)
    {
        EndShapes();
        HGDIOBJ old = PInvoke.SelectObject(_dc, font);
        PInvoke.SetTextColor(_dc, (COLORREF)color.ColorRef);
        fixed (char* chars = text)
        {
            PInvoke.DrawText(_dc, chars, text.Length, &rect, format | DRAW_TEXT_FORMAT.DT_NOPREFIX);
        }

        PInvoke.SelectObject(_dc, old);
    }

    /// <summary>Single-line text, vertically centred in <paramref name="rect"/>.</summary>
    public void Label(string text, RECT rect, HFONT font, Rgb color, DRAW_TEXT_FORMAT align = DRAW_TEXT_FORMAT.DT_LEFT) =>
        Text(text, rect, font, color, align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);

    public readonly int MeasureWidth(string text, HFONT font)
    {
        HGDIOBJ old = PInvoke.SelectObject(_dc, font);
        SIZE size;
        fixed (char* chars = text)
        {
            PInvoke.GetTextExtentPoint32W(_dc, chars, text.Length, &size);
        }

        PInvoke.SelectObject(_dc, old);
        return size.cx;
    }

    /// <summary>Height of <paramref name="text"/> wrapped to <paramref name="width"/>.</summary>
    public readonly int MeasureHeight(string text, HFONT font, int width)
    {
        HGDIOBJ old = PInvoke.SelectObject(_dc, font);
        var rect = new RECT { right = width };
        fixed (char* chars = text)
        {
            PInvoke.DrawText(_dc, chars, text.Length, &rect,
                DRAW_TEXT_FORMAT.DT_CALCRECT | DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_NOPREFIX);
        }

        PInvoke.SelectObject(_dc, old);
        return rect.bottom - rect.top;
    }

    /// <summary>Flushes GDI+ drawing so GDI can draw on the same device context.</summary>
    public void EndShapes()
    {
        if (_graphics is not null)
        {
            PInvoke.GdipDeleteGraphics(_graphics);
            _graphics = null;
        }
    }

    public void Dispose() => EndShapes();

    private GpGraphics* Graphics
    {
        get
        {
            if (_graphics is null)
            {
                GpGraphics* graphics = null;
                PInvoke.GdipCreateFromHDC(_dc, &graphics);
                Configure(graphics);
                _graphics = graphics;
            }

            return _graphics;
        }
    }

    private static void Configure(GpGraphics* graphics)
    {
        PInvoke.GdipSetSmoothingMode(graphics, SmoothingMode.SmoothingModeAntiAlias);
        PInvoke.GdipSetPixelOffsetMode(graphics, PixelOffsetMode.PixelOffsetModeHalf);
    }

    private static GpPen* Pen(Rgb color, float width)
    {
        GpPen* pen = null;
        PInvoke.GdipCreatePen1(color.Argb, width, Unit.UnitPixel, &pen);
        PInvoke.GdipSetPenLineCap197819(pen, LineCap.LineCapRound, LineCap.LineCapRound, DashCap.DashCapRound);
        PInvoke.GdipSetPenLineJoin(pen, LineJoin.LineJoinRound);
        return pen;
    }

    private static GpPath* RoundedPath(RECT rect, float radius, float inset)
    {
        float left = rect.left + inset;
        float top = rect.top + inset;
        float right = rect.right - inset;
        float bottom = rect.bottom - inset;
        float d = Math.Max(0, Math.Min(radius * 2, Math.Min(right - left, bottom - top)));

        GpPath* path = null;
        PInvoke.GdipCreatePath(FillMode.FillModeAlternate, &path);
        if (d <= 0)
        {
            PInvoke.GdipAddPathArc(path, left, top, 0, 0, 180, 90);
            PInvoke.GdipAddPathArc(path, right, top, 0, 0, 270, 90);
            PInvoke.GdipAddPathArc(path, right, bottom, 0, 0, 0, 90);
            PInvoke.GdipAddPathArc(path, left, bottom, 0, 0, 90, 90);
        }
        else
        {
            PInvoke.GdipAddPathArc(path, left, top, d, d, 180, 90);
            PInvoke.GdipAddPathArc(path, right - d, top, d, d, 270, 90);
            PInvoke.GdipAddPathArc(path, right - d, bottom - d, d, d, 0, 90);
            PInvoke.GdipAddPathArc(path, left, bottom - d, d, d, 90, 90);
        }

        PInvoke.GdipClosePathFigure(path);
        return path;
    }
}

/// <summary>GDI+ has to be started once per process before any GDI+ call.</summary>
internal static unsafe class GdiPlus
{
    private static nuint s_token;

    public static void Start()
    {
        var input = new GdiplusStartupInput { GdiplusVersion = 1 };
        nuint token;
        Status status = PInvoke.GdiplusStartup(&token, &input, null);
        if (status != Status.Ok)
        {
            throw new InvalidOperationException($"GDI+ failed to start: {status}.");
        }

        s_token = token;
    }

    public static void Stop() => PInvoke.GdiplusShutdown(s_token);
}
