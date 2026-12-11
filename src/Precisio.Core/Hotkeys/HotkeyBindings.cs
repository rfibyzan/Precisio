using Precisio.Core.Input;

// Plain loops instead of LINQ here: Select into Key made Native AOT add Select iterators for many types (~150 KB).

namespace Precisio.Core.Hotkeys;

/// <summary>
/// The chord of each Precisio hotkey. Any but the emergency stop may be cleared (<c>null</c>): there must always be
/// a way to stop.
/// </summary>
public sealed record HotkeyBindings(KeyChord? StartStop, KeyChord? Record, KeyChord? Play, KeyChord Emergency)
{
    private const int MainKeyGroup = 4;

    public static HotkeyBindings Default { get; } = new(
        KeyChord.Of(Keys.F6), KeyChord.Of(Keys.F8), KeyChord.Of(Keys.F9), KeyChord.Of(Keys.Escape));

    public static IReadOnlyList<HotkeyAction> Actions { get; } =
        [HotkeyAction.StartStop, HotkeyAction.Record, HotkeyAction.Play, HotkeyAction.Emergency];

    public KeyChord? this[HotkeyAction action] => action switch
    {
        HotkeyAction.StartStop => StartStop,
        HotkeyAction.Record => Record,
        HotkeyAction.Play => Play,
        _ => Emergency,
    };

    /// <exception cref="ArgumentNullException">Clearing the emergency stop.</exception>
    public HotkeyBindings With(HotkeyAction action, KeyChord? chord) => action switch
    {
        HotkeyAction.StartStop => this with { StartStop = chord },
        HotkeyAction.Record => this with { Record = chord },
        HotkeyAction.Play => this with { Play = chord },
        _ => this with { Emergency = chord ?? throw new ArgumentNullException(nameof(chord), "The emergency stop cannot be cleared.") },
    };

    /// <summary>The hotkeys that are set, for <see cref="HotkeyFilter"/>.</summary>
    public IReadOnlyDictionary<HotkeyAction, KeyChord> ToDictionary()
    {
        var bindings = new Dictionary<HotkeyAction, KeyChord>();
        foreach (HotkeyAction action in Actions)
        {
            if (this[action] is { } chord)
            {
                bindings[action] = chord;
            }
        }

        return bindings;
    }

    /// <summary>
    /// The actions that would fire on the same presses, as <see cref="HotkeyFilter"/> matches them: the same main
    /// key with the same modifier groups, or, for the emergency stop, with at least its modifiers.
    /// </summary>
    public IReadOnlySet<HotkeyAction> Conflicts()
    {
        var conflicts = new HashSet<HotkeyAction>();
        foreach (HotkeyAction action in Actions)
        {
            if (ConflictsOf(action).Count > 0)
            {
                conflicts.Add(action);
            }
        }

        return conflicts;
    }

    /// <summary>The other actions that would fire on the same presses as <paramref name="action"/>.</summary>
    public IReadOnlyList<HotkeyAction> ConflictsOf(HotkeyAction action)
    {
        if (this[action] is not { } chord)
        {
            return [];
        }

        var conflicts = new List<HotkeyAction>();
        foreach (HotkeyAction other in Actions)
        {
            if (other != action && this[other] is { } otherChord && Overlap(action, chord, other, otherChord))
            {
                conflicts.Add(other);
            }
        }

        return conflicts;
    }

    /// <summary>
    /// Whether, as a hotkey, the chord takes a key people type or edit with: a typing key alone, or a modifier
    /// alone, which every shortcut with it would lose. Hotkeys are swallowed in every program while Precisio runs.
    /// </summary>
    public static bool BlocksTyping(KeyChord chord)
    {
        Key main = chord.Keys[^1];
        if (main.IsModifier)
        {
            return true;
        }

        return chord.Keys.Count == 1 && IsTypingKey(main.VirtualKey);
    }

    /// <summary>
    /// What a captured chord means as a hotkey: its modifiers, without a side (the filter takes either), and its
    /// last other key, the one the filter fires on. A chord of modifiers only stays as it is: the filter fires on
    /// the very key that was pressed last.
    /// </summary>
    public static KeyChord ForHotkey(KeyChord captured)
    {
        var keys = new List<Key>();
        Key? main = null;
        foreach (Key key in captured.Keys)
        {
            if (!key.IsModifier)
            {
                main = key;
            }
            else if (!keys.Contains(Sideless(key)))
            {
                keys.Add(Sideless(key));
            }
        }

        if (main is not { } last)
        {
            return captured;
        }

        keys.Add(last);
        return KeyChord.Of([.. keys]);
    }

    private static Key Sideless(Key modifier) => modifier.ModifierGroup switch
    {
        0 => Keys.Ctrl,
        1 => Keys.Shift,
        2 => Keys.Alt,
        3 => new Key(0x5B), // Win
        _ => modifier,
    };

    /// <summary>The <c>MOD_*</c> flags of the modifiers before the main key, for <c>RegisterHotKey</c>.</summary>
    public static uint RegisterModifiers(KeyChord chord)
    {
        uint flags = 0;
        for (int i = 0; i < chord.Keys.Count - 1; i++)
        {
            flags |= chord.Keys[i].ModifierGroup switch
            {
                0 => 0x2u, // MOD_CONTROL
                1 => 0x4u, // MOD_SHIFT
                2 => 0x1u, // MOD_ALT
                3 => 0x8u, // MOD_WIN
                _ => 0u,
            };
        }

        return flags;
    }

    private static bool Overlap(HotkeyAction actionA, KeyChord a, HotkeyAction actionB, KeyChord b)
    {
        if (a.Keys[^1].VirtualKey != b.Keys[^1].VirtualKey)
        {
            return false;
        }

        int modifiersA = Modifiers(a);
        int modifiersB = Modifiers(b);
        if (actionA == HotkeyAction.Emergency)
        {
            return (modifiersB & modifiersA) == modifiersA;
        }

        if (actionB == HotkeyAction.Emergency)
        {
            return (modifiersA & modifiersB) == modifiersB;
        }

        return modifiersA == modifiersB;
    }

    private static int Modifiers(KeyChord chord)
    {
        int mask = 0;
        for (int i = 0; i < chord.Keys.Count - 1; i++)
        {
            int group = chord.Keys[i].ModifierGroup;
            if (group < MainKeyGroup)
            {
                mask |= 1 << group;
            }
        }

        return mask;
    }

    private static bool IsTypingKey(ushort vk) => vk is
        0x08 or 0x09 or 0x0D or 0x1B or 0x20 // Backspace, Tab, Enter, Esc, Space
        or (>= 0x21 and <= 0x28) // Page Up, Page Down, End, Home, arrows
        or 0x2D or 0x2E // Insert, Delete
        or (>= 0x30 and <= 0x39) or (>= 0x41 and <= 0x5A) // digits, letters
        or (>= 0x60 and <= 0x6F) // number pad
        or (>= 0xBA and <= 0xC0) or (>= 0xDB and <= 0xDF) or 0xE2; // punctuation
}
