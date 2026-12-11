using Precisio.Core.Clicking;
using Precisio.Core.Hotkeys;
using Precisio.Core.Macros;

namespace Precisio.Core.Settings;

public enum ThemeChoice
{
    /// <summary>Follows the app mode chosen in Windows, and changes with it.</summary>
    System,
    Light,
    Dark,
}

public enum AppTab
{
    AutoClicker,
    Macro,
}

/// <summary>A window's top-left corner, in physical screen pixels.</summary>
public readonly record struct WindowPosition(int X, int Y);

/// <summary>Everything Precisio remembers between runs, kept in <c>settings.json</c>.</summary>
public sealed record AppSettings
{
    public static AppSettings Default { get; } = new();

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    public LanguageChoice Language { get; init; } = LanguageChoice.System;

    public bool AlwaysOnTop { get; init; }

    /// <summary>Minimizing the main window hides it in the notification area instead of the taskbar.</summary>
    public bool MinimizeToTray { get; init; }

    /// <summary>The tab the main window opens on.</summary>
    public AppTab Tab { get; init; } = AppTab.AutoClicker;

    /// <summary>Where the main window was; <c>null</c> lets Windows choose.</summary>
    public WindowPosition? MainWindow { get; init; }

    /// <summary>The Auto Clicker tab's fields, as they were left.</summary>
    public AutoClickerForm AutoClicker { get; init; } = new();

    /// <summary>The Macro tab's speed and repetition, as they were left.</summary>
    public MacroPlaybackForm Playback { get; init; } = new();

    public HotkeyBindings Hotkeys { get; init; } = HotkeyBindings.Default;
}
