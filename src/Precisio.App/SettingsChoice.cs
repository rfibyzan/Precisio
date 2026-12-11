using Precisio.Core.Hotkeys;
using Precisio.Core.Settings;

namespace Precisio.App;

/// <summary>What Pengaturan shows and, after Simpan, hands back.</summary>
internal sealed record SettingsChoice(ThemeChoice Theme, LanguageChoice Language, bool AlwaysOnTop, bool MinimizeToTray,
    HotkeyBindings Hotkeys);
