using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Precisio.App.Ui;

/// <summary>The handful of Segoe UI faces the UI uses, created for one DPI.</summary>
internal sealed unsafe class Fonts : IDisposable
{
    private const string PreferredFace = "Segoe UI Variable Text";
    private const string FallbackFace = "Segoe UI";
    private const int Regular = 400;
    private const int Semibold = 600;

    private static string? s_face;

    public Fonts(uint dpi)
    {
        Dpi = dpi;
        Body = Create(14, Regular, dpi);
        BodyStrong = Create(14, Semibold, dpi);
        Small = Create(12, Regular, dpi);
        SmallStrong = Create(12, Semibold, dpi);
        Tiny = Create(11, Regular, dpi);
        TinyStrong = Create(11, Semibold, dpi);
        Title = Create(16, Semibold, dpi);
    }

    public uint Dpi { get; }

    /// <summary>14 px: values, button labels, radio labels.</summary>
    public HFONT Body { get; }

    /// <summary>14 px semibold: section headings.</summary>
    public HFONT BodyStrong { get; }

    /// <summary>12 px: field labels, help text, status line.</summary>
    public HFONT Small { get; }

    public HFONT SmallStrong { get; }

    /// <summary>11 px: keyboard key chips.</summary>
    public HFONT Tiny { get; }

    /// <summary>11 px semibold: small capital labels ("LANGKAH 5").</summary>
    public HFONT TinyStrong { get; }

    /// <summary>16 px semibold: the editor inspector's title.</summary>
    public HFONT Title { get; }

    public void Dispose()
    {
        foreach (HFONT font in new[] { Body, BodyStrong, Small, SmallStrong, Tiny, TinyStrong, Title })
        {
            PInvoke.DeleteObject(font);
        }
    }

    private static HFONT Create(int pixels, int weight, uint dpi)
    {
        var font = new LOGFONTW
        {
            lfHeight = -Scale.By(pixels, dpi),
            lfWeight = weight,
            lfCharSet = FONT_CHARSET.DEFAULT_CHARSET,
            lfQuality = FONT_QUALITY.CLEARTYPE_QUALITY,
        };
        font.lfFaceName = Face();
        return PInvoke.CreateFontIndirect(&font);
    }

    /// <summary>
    /// Segoe UI Variable ships with Windows 11; Windows 10 only has Segoe UI. GDI silently substitutes a
    /// different font for a missing face, so check once which one exists.
    /// </summary>
    private static string Face()
    {
        if (s_face is not null)
        {
            return s_face;
        }

        var probe = new LOGFONTW { lfHeight = -12, lfCharSet = FONT_CHARSET.DEFAULT_CHARSET };
        probe.lfFaceName = PreferredFace;
        HFONT font = PInvoke.CreateFontIndirect(&probe);
        HDC dc = PInvoke.CreateCompatibleDC(default);
        HGDIOBJ old = PInvoke.SelectObject(dc, font);
        Span<char> name = stackalloc char[32];
        int length = PInvoke.GetTextFace(dc, name);
        PInvoke.SelectObject(dc, old);
        PInvoke.DeleteDC(dc);
        PInvoke.DeleteObject(font);

        string actual = length > 0 ? new string(name[..(length - 1)]) : string.Empty;
        s_face = string.Equals(actual, PreferredFace, StringComparison.OrdinalIgnoreCase) ? PreferredFace : FallbackFace;
        return s_face;
    }
}

internal static class Scale
{
    /// <summary>Converts a length in 96-DPI design pixels to physical pixels at <paramref name="dpi"/>, rounding.</summary>
    public static int By(int pixels, uint dpi) => (int)((pixels * (long)dpi + 48) / 96);
}
