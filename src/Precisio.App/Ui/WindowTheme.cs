using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace Precisio.App.Ui;

/// <summary>Keeps a window's title bar and theme in step with the palette.</summary>
internal static unsafe class WindowTheme
{
    public static void ApplyTitleBar(HWND hwnd, Palette palette)
    {
        BOOL dark = palette.IsDark;
        PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, (uint)sizeof(BOOL));
    }

    /// <summary>Whether a <c>WM_SETTINGCHANGE</c> says the user switched between light and dark mode.</summary>
    public static bool IsColorSchemeChange(LPARAM lParam) =>
        lParam.Value != 0 && new string((char*)lParam.Value) == "ImmersiveColorSet";
}
