using Precisio.Core.Settings;

namespace Precisio.App.Ui;

/// <summary>The theme every Precisio window paints with, as chosen in Pengaturan.</summary>
internal static class AppTheme
{
    public static ThemeChoice Choice { get; set; } = ThemeChoice.System;

    /// <summary>
    /// The palette for <see cref="Choice"/>. Read again on <c>WM_SETTINGCHANGE</c>: with "Ikuti Windows" it follows
    /// the app mode the user picks in Windows; Light and Dark ignore it.
    /// </summary>
    public static Palette Palette => Choice switch
    {
        ThemeChoice.Light => Palette.Light,
        ThemeChoice.Dark => Palette.Dark,
        _ => Palette.FromSystem(),
    };
}
