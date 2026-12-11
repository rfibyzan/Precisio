using Precisio.Core.Hotkeys;
using Precisio.Core.Input;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Precisio.App;

/// <summary>Finds out whether another program registered a hotkey, by trying to register it and letting go.</summary>
internal static class HotkeyProbe
{
    private const int ProbeId = 0xBFFE;

    /// <summary>
    /// Whether <c>RegisterHotKey</c> refuses the chord, which means another program (or Windows) has it. Such a
    /// program stops receiving it while Precisio runs: the hook sees the keys first. Chords of modifiers only are
    /// not hotkeys Windows can register, so they are never reported.
    /// </summary>
    public static bool IsTakenElsewhere(HWND window, KeyChord chord)
    {
        Key main = chord.Keys[^1];
        if (main.IsModifier)
        {
            return false;
        }

        var modifiers = (HOT_KEY_MODIFIERS)HotkeyBindings.RegisterModifiers(chord) | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (!PInvoke.RegisterHotKey(window, ProbeId, modifiers, main.VirtualKey))
        {
            return true;
        }

        PInvoke.UnregisterHotKey(window, ProbeId);
        return false;
    }
}
