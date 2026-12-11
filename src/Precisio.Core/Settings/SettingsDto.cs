using System.Text.Json.Serialization;

namespace Precisio.Core.Settings;

// The file's JSON shape. Enum values are strings and numbers are nullable, so SettingsFile can replace each
// unknown or missing value with its default instead of rejecting the file. Source-generated for Native AOT.

internal sealed class SettingsDto
{
    public int? Version { get; set; }

    public string? Theme { get; set; }

    public string? Language { get; set; }

    public bool? AlwaysOnTop { get; set; }

    public bool? MinimizeToTray { get; set; }

    public string? Tab { get; set; }

    public PositionDto? MainWindow { get; set; }

    public AutoClickerDto? AutoClicker { get; set; }

    public MacroDto? Macro { get; set; }

    public HotkeysDto? Hotkeys { get; set; }
}

/// <summary>Chords as "Ctrl+F6"; an empty string is a cleared hotkey, a missing one the default.</summary>
internal sealed class HotkeysDto
{
    public string? StartStop { get; set; }

    public string? Record { get; set; }

    public string? Play { get; set; }

    public string? Emergency { get; set; }
}

internal sealed class PositionDto
{
    public int? X { get; set; }

    public int? Y { get; set; }
}

internal sealed class AutoClickerDto
{
    public long? Hours { get; set; }

    public long? Minutes { get; set; }

    public long? Seconds { get; set; }

    public long? Milliseconds { get; set; }

    public long? IntervalJitterMs { get; set; }

    public string? Button { get; set; }

    public string? ClickType { get; set; }

    public string? Repeat { get; set; }

    public long? RepeatCount { get; set; }

    public string? Position { get; set; }

    public long? X { get; set; }

    public long? Y { get; set; }

    public long? PositionJitterPx { get; set; }
}

internal sealed class MacroDto
{
    public double? Speed { get; set; }

    public string? Repeat { get; set; }

    public long? RepeatCount { get; set; }

    public long? DurationMinutes { get; set; }
}

[JsonSerializable(typeof(SettingsDto))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
