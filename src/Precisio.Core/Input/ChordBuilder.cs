namespace Precisio.Core.Input;

/// <summary>
/// Builds a <see cref="KeyChord"/> from key presses for the key capture field: keys are collected while any is
/// down, and the chord is ready once they are all released. Also holds the rules of the "pick from the list"
/// choice, for keys that cannot be captured.
/// </summary>
public sealed class ChordBuilder
{
    private static readonly Key Tab = new(0x09);

    private readonly HashSet<Key> _held = [];
    private readonly List<Key> _captured = [];

    /// <summary>Keys the field cannot capture, or that few keyboards have, in the order the list shows them.</summary>
    public static IReadOnlyList<Key> ListKeys { get; } = BuildListKeys();

    /// <summary>Whether a key that went down in the field is still held.</summary>
    public bool IsCapturing => _held.Count > 0;

    /// <summary>Tab moves the focus and Esc keeps its usual meaning, so the field never captures them.</summary>
    public static bool IsCapturable(Key key) => key != Tab && key != Keys.Escape;

    /// <summary>Adds a key; a key already down (auto-repeat) and keys past <see cref="KeyChord.MaxKeys"/> are not added.</summary>
    public void KeyDown(Key key)
    {
        if (_held.Add(key) && _captured.Count < KeyChord.MaxKeys)
        {
            _captured.Add(key);
        }
    }

    /// <returns>The chord when this was the last key down, otherwise <c>null</c>.</returns>
    public KeyChord? KeyUp(Key key)
    {
        if (!_held.Remove(key) || _held.Count > 0)
        {
            return null;
        }

        var chord = _captured.Count > 0 ? KeyChord.Of([.. _captured]) : null;
        _captured.Clear();
        return chord;
    }

    public void Reset()
    {
        _held.Clear();
        _captured.Clear();
    }

    /// <summary>
    /// A modifier from the list is added to the chord, or removed if it is there and not the only key.
    /// Any other key replaces the main key (the last one that is not a modifier) and keeps the modifiers.
    /// A chord that would grow past <see cref="KeyChord.MaxKeys"/> stays as it is.
    /// </summary>
    public static KeyChord Pick(KeyChord current, Key picked)
    {
        var keys = current.Keys.ToList();
        if (picked.IsModifier)
        {
            if (keys.Contains(picked))
            {
                return keys.Count == 1 ? current : KeyChord.Of([.. keys.Where(k => k != picked)]);
            }

            return keys.Count < KeyChord.MaxKeys ? KeyChord.Of([.. keys, picked]) : current;
        }

        int main = keys.FindLastIndex(k => !k.IsModifier);
        if (main >= 0)
        {
            keys.RemoveAt(main);
            if (!keys.Contains(picked))
            {
                keys.Insert(main, picked);
            }

            return KeyChord.Of([.. keys]);
        }

        return keys.Count < KeyChord.MaxKeys ? KeyChord.Of([.. keys, picked]) : current;
    }

    private static Key[] BuildListKeys()
    {
        ushort[] codes =
        [
            0x75, 0x77, 0x78, 0x1B, 0x09, // F6, F8, F9, Esc, Tab
            0x11, 0x10, 0x12, 0x5B, // Ctrl, Shift, Alt, Win
            0xA2, 0xA3, 0xA0, 0xA1, 0xA4, 0xA5, 0x5C, // left and right modifiers, RightWin
            0x7C, 0x7D, 0x7E, 0x7F, 0x80, 0x81, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, // F13 to F24
            0x13, 0x2C, 0x5D, // Pause, PrintScreen, Menu
        ];
        return [.. codes.Select(code => new Key(code))];
    }
}
