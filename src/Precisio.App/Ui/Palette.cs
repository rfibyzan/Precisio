namespace Precisio.App.Ui;

/// <summary>An opaque sRGB colour.</summary>
internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>GDI <c>COLORREF</c>: 0x00BBGGRR.</summary>
    public uint ColorRef => (uint)(R | (G << 8) | (B << 16));

    /// <summary>GDI+ ARGB: 0xAARRGGBB, fully opaque.</summary>
    public uint Argb => 0xFF00_0000u | (uint)(R << 16) | (uint)(G << 8) | B;

    /// <summary>This colour drawn at <paramref name="opacity"/> over <paramref name="under"/>.</summary>
    public Rgb Over(Rgb under, double opacity) => new(
        Mix(R, under.R, opacity),
        Mix(G, under.G, opacity),
        Mix(B, under.B, opacity));

    private static byte Mix(byte top, byte bottom, double opacity) =>
        (byte)Math.Round(top * opacity + bottom * (1 - opacity));
}

/// <summary>
/// Colour tokens from the design (zinc with a blue accent, docs/design/Precisio-UI.figcraft). <c>Page</c> is what cards
/// lie on; <c>Card</c> also fills the title bar, the footer and the menus; <c>Field</c> is the inside of a field, select,
/// radio or checkbox; <c>Raised</c> is the chosen segment's pill; <c>AccentMuted</c> fills a selected step;
/// <c>Rail</c> is the line beside a block's steps.
/// </summary>
internal sealed record Palette(
    Rgb Page,
    Rgb Card,
    Rgb Field,
    Rgb Raised,
    Rgb Foreground,
    Rgb Primary,
    Rgb PrimaryForeground,
    Rgb AccentMuted,
    Rgb Secondary,
    Rgb Muted,
    Rgb MutedForeground,
    Rgb Border,
    Rgb Input,
    Rgb ControlBorder,
    Rgb KeycapEdge,
    Rgb Rail,
    Rgb Ring,
    Rgb Destructive,
    Rgb DestructiveForeground,
    Rgb DestructiveText,
    Rgb Success,
    Rgb SuccessMuted,
    Rgb Warning,
    Rgb WarningMuted,
    bool IsDark)
{
    public static readonly Palette Light = new(
        Page: Rgb.Hex(0xF4F4F5),
        Card: Rgb.Hex(0xFFFFFF),
        Field: Rgb.Hex(0xFFFFFF),
        Raised: Rgb.Hex(0xFFFFFF),
        Foreground: Rgb.Hex(0x09090B),
        Primary: Rgb.Hex(0x2563EB),
        PrimaryForeground: Rgb.Hex(0xFFFFFF),
        AccentMuted: Rgb.Hex(0xEFF4FE),
        Secondary: Rgb.Hex(0xF4F4F5),
        Muted: Rgb.Hex(0xF4F4F5),
        MutedForeground: Rgb.Hex(0x6E6E77),
        Border: Rgb.Hex(0xE4E4E7),
        Input: Rgb.Hex(0xE4E4E7),
        ControlBorder: Rgb.Hex(0x8A8A93),
        KeycapEdge: Rgb.Hex(0xD4D4D8),
        Rail: Rgb.Hex(0xD4D4D8),
        Ring: Rgb.Hex(0x18181B),
        Destructive: Rgb.Hex(0xDC2626),
        DestructiveForeground: Rgb.Hex(0xFAFAFA),
        DestructiveText: Rgb.Hex(0xB91C1C),
        Success: Rgb.Hex(0x15803D),
        SuccessMuted: Rgb.Hex(0xF0FDF4),
        Warning: Rgb.Hex(0xB45309),
        WarningMuted: Rgb.Hex(0xFFFBEB),
        IsDark: false);

    public static readonly Palette Dark = new(
        Page: Rgb.Hex(0x09090B),
        Card: Rgb.Hex(0x18181B),
        Field: Rgb.Hex(0x09090B),
        Raised: Rgb.Hex(0x3F3F46),
        Foreground: Rgb.Hex(0xFAFAFA),
        Primary: Rgb.Hex(0x60A5FA),
        PrimaryForeground: Rgb.Hex(0x09090B),
        AccentMuted: Rgb.Hex(0x1D2838),
        Secondary: Rgb.Hex(0x27272A),
        Muted: Rgb.Hex(0x27272A),
        MutedForeground: Rgb.Hex(0xA1A1AA),
        Border: Rgb.Hex(0x27272A),
        Input: Rgb.Hex(0x3F3F46),
        ControlBorder: Rgb.Hex(0x71717A),
        KeycapEdge: Rgb.Hex(0x52525B),
        Rail: Rgb.Hex(0x52525B),
        Ring: Rgb.Hex(0xD4D4D8),
        Destructive: Rgb.Hex(0xDC2626),
        DestructiveForeground: Rgb.Hex(0xFAFAFA),
        DestructiveText: Rgb.Hex(0xF87171),
        Success: Rgb.Hex(0x4ADE80),
        SuccessMuted: Rgb.Hex(0x052E16),
        Warning: Rgb.Hex(0xFBBF24),
        WarningMuted: Rgb.Hex(0x422006),
        IsDark: true);

    /// <summary>Follows the "app mode" the user picked in Windows Settings › Personalisation › Colours.</summary>
    public static Palette FromSystem()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int and 0 ? Dark : Light;
    }
}
