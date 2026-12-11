using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Precisio.Core.Clicking;
using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Precisio.Core.Macros;

namespace Precisio.Core.Settings;

/// <summary>
/// Reads and writes <c>settings.json</c>. Reading never fails: a file it cannot use gives the defaults, and a value
/// it does not know gives that setting's default, so a damaged or newer file never stops Precisio from starting.
/// </summary>
public static class SettingsFile
{
    public const int CurrentVersion = 1;

    /// <summary>Larger files are not read: a real one is under 2 KB.</summary>
    public const long MaxBytes = 1024 * 1024;

    /// <summary>The fields hold nine characters (<c>EM_SETLIMITTEXT</c>), so restored numbers must fit in them.</summary>
    private const long MaxDigits = 999_999_999;
    private const long MinCoordinate = -99_999_999;

    private static readonly SettingsJsonContext s_json = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

        // Keep chords such as "Ctrl+F6" readable. Safe: the output is a local file, never HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private static readonly (ThemeChoice Value, string Name)[] s_themes =
        [(ThemeChoice.System, "system"), (ThemeChoice.Light, "light"), (ThemeChoice.Dark, "dark")];

    private static readonly (LanguageChoice Value, string Name)[] s_languages =
        [(LanguageChoice.System, "system"), (LanguageChoice.Indonesian, "id"), (LanguageChoice.English, "en")];

    private static readonly (AppTab Value, string Name)[] s_tabs =
        [(AppTab.AutoClicker, "autoClicker"), (AppTab.Macro, "macro")];

    private static readonly (MouseButton Value, string Name)[] s_buttons =
        [(MouseButton.Left, "left"), (MouseButton.Right, "right"), (MouseButton.Middle, "middle")];

    private static readonly (ClickType Value, string Name)[] s_clickTypes =
        [(ClickType.Single, "single"), (ClickType.Double, "double")];

    private static readonly (RepeatMode Value, string Name)[] s_repeats =
        [(RepeatMode.UntilStopped, "untilStopped"), (RepeatMode.Count, "count")];

    private static readonly (PositionMode Value, string Name)[] s_positions =
        [(PositionMode.Cursor, "cursor"), (PositionMode.Fixed, "fixed")];

    private static readonly (PlaybackRepeatMode Value, string Name)[] s_playbackRepeats =
    [
        (PlaybackRepeatMode.Count, "count"), (PlaybackRepeatMode.UntilStopped, "untilStopped"),
        (PlaybackRepeatMode.ForDuration, "forDuration"),
    ];

    public static string Write(AppSettings settings)
    {
        AutoClickerForm a = settings.AutoClicker;
        MacroPlaybackForm p = settings.Playback;
        var file = new SettingsDto
        {
            Version = CurrentVersion,
            Theme = NameOf(s_themes, settings.Theme),
            Language = NameOf(s_languages, settings.Language),
            AlwaysOnTop = settings.AlwaysOnTop,
            MinimizeToTray = settings.MinimizeToTray,
            Tab = NameOf(s_tabs, settings.Tab),
            MainWindow = settings.MainWindow is { } at ? new PositionDto { X = at.X, Y = at.Y } : null,
            AutoClicker = new AutoClickerDto
            {
                Hours = Digits(a.Hours),
                Minutes = Digits(a.Minutes),
                Seconds = Digits(a.Seconds),
                Milliseconds = Digits(a.Milliseconds),
                IntervalJitterMs = Digits(a.IntervalJitter),
                Button = NameOf(s_buttons, a.Button),
                ClickType = NameOf(s_clickTypes, a.ClickType),
                Repeat = NameOf(s_repeats, a.RepeatMode),
                RepeatCount = Digits(a.RepeatCount),
                Position = NameOf(s_positions, a.PositionMode),
                X = Coordinate(a.X),
                Y = Coordinate(a.Y),
                PositionJitterPx = Digits(a.PositionJitter),
            },
            Macro = new MacroDto
            {
                Speed = p.Speed,
                Repeat = NameOf(s_playbackRepeats, p.RepeatMode),
                RepeatCount = Digits(p.RepeatCount),
                DurationMinutes = Digits(p.DurationMinutes),
            },
            Hotkeys = new HotkeysDto
            {
                StartStop = settings.Hotkeys.StartStop?.ToString() ?? "",
                Record = settings.Hotkeys.Record?.ToString() ?? "",
                Play = settings.Hotkeys.Play?.ToString() ?? "",
                Emergency = settings.Hotkeys.Emergency.ToString(),
            },
        };

        return JsonSerializer.Serialize(file, s_json.SettingsDto);
    }

    public static AppSettings Read(string json)
    {
        SettingsDto? file;
        try
        {
            file = JsonSerializer.Deserialize(json, s_json.SettingsDto);
        }
        catch (JsonException)
        {
            return AppSettings.Default;
        }

        if (file is null)
        {
            return AppSettings.Default;
        }

        // Any version is read as far as it is understood: a newer file keeps the settings this version knows.
        var autoDefaults = new AutoClickerForm();
        var playbackDefaults = new MacroPlaybackForm();
        AutoClickerDto a = file.AutoClicker ?? new AutoClickerDto();
        MacroDto p = file.Macro ?? new MacroDto();
        return new AppSettings
        {
            Theme = ValueOf(s_themes, file.Theme, ThemeChoice.System),
            Language = ValueOf(s_languages, file.Language, LanguageChoice.System),
            AlwaysOnTop = file.AlwaysOnTop ?? false,
            MinimizeToTray = file.MinimizeToTray ?? false,
            Tab = ValueOf(s_tabs, file.Tab, AppTab.AutoClicker),
            MainWindow = file.MainWindow is { X: { } x, Y: { } y } ? new WindowPosition(x, y) : null,
            AutoClicker = new AutoClickerForm
            {
                Hours = Text(a.Hours, 0, autoDefaults.Hours),
                Minutes = Text(a.Minutes, 0, autoDefaults.Minutes),
                Seconds = Text(a.Seconds, 0, autoDefaults.Seconds),
                Milliseconds = Text(a.Milliseconds, 0, autoDefaults.Milliseconds),
                IntervalJitter = Text(a.IntervalJitterMs, 0, autoDefaults.IntervalJitter),
                Button = ValueOf(s_buttons, a.Button, autoDefaults.Button),
                ClickType = ValueOf(s_clickTypes, a.ClickType, autoDefaults.ClickType),
                RepeatMode = ValueOf(s_repeats, a.Repeat, autoDefaults.RepeatMode),
                RepeatCount = Text(a.RepeatCount, 0, autoDefaults.RepeatCount),
                PositionMode = ValueOf(s_positions, a.Position, autoDefaults.PositionMode),
                X = Text(a.X, MinCoordinate, autoDefaults.X),
                Y = Text(a.Y, MinCoordinate, autoDefaults.Y),
                PositionJitter = Text(a.PositionJitterPx, 0, autoDefaults.PositionJitter),
            },
            Playback = new MacroPlaybackForm
            {
                Speed = p.Speed is { } speed && MacroPlaybackForm.SpeedPresets.Contains(speed) ? speed : playbackDefaults.Speed,
                RepeatMode = ValueOf(s_playbackRepeats, p.Repeat, playbackDefaults.RepeatMode),
                RepeatCount = Text(p.RepeatCount, 0, playbackDefaults.RepeatCount),
                DurationMinutes = Text(p.DurationMinutes, 0, playbackDefaults.DurationMinutes),
            },
            Hotkeys = ReadHotkeys(file.Hotkeys),
        };
    }

    /// <summary>
    /// Each hotkey that is missing or names an unknown key keeps its default. Hotkeys that would fire on the same
    /// keys all go back to the defaults: there is no telling which one the user meant.
    /// </summary>
    private static HotkeyBindings ReadHotkeys(HotkeysDto? file)
    {
        if (file is null)
        {
            return HotkeyBindings.Default;
        }

        HotkeyBindings defaults = HotkeyBindings.Default;
        KeyChord? Chord(string? text, KeyChord? fallback, bool clearable)
        {
            if (text is null)
            {
                return fallback;
            }

            if (text.Length == 0)
            {
                return clearable ? null : fallback;
            }

            return KeyChord.TryParse(text, out KeyChord? chord) ? HotkeyBindings.ForHotkey(chord!) : fallback;
        }

        var bindings = new HotkeyBindings(
            Chord(file.StartStop, defaults.StartStop, clearable: true),
            Chord(file.Record, defaults.Record, clearable: true),
            Chord(file.Play, defaults.Play, clearable: true),
            Chord(file.Emergency, defaults.Emergency, clearable: false)!);
        return bindings.Conflicts().Count == 0 ? bindings : defaults;
    }

    /// <summary>A field that holds digits only; anything else is not saved, and comes back as the default.</summary>
    private static long? Digits(string text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) && value <= MaxDigits
            ? value
            : null;

    private static long? Coordinate(string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value)
        && value is >= MinCoordinate and <= MaxDigits
            ? value
            : null;

    private static string Text(long? value, long min, string fallback) =>
        value is { } number && number >= min && number <= MaxDigits
            ? number.ToString(CultureInfo.InvariantCulture)
            : fallback;

    private static string NameOf<T>((T Value, string Name)[] names, T value)
        where T : struct, Enum =>
        Array.Find(names, n => n.Value.Equals(value)).Name ?? names[0].Name;

    private static T ValueOf<T>((T Value, string Name)[] names, string? name, T fallback)
        where T : struct, Enum
    {
        foreach ((T value, string known) in names)
        {
            if (known == name)
            {
                return value;
            }
        }

        return fallback;
    }
}
