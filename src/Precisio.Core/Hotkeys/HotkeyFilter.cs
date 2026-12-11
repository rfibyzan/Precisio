using Precisio.Core.Input;

namespace Precisio.Core.Hotkeys;

public enum HotkeyAction
{
    StartStop,
    Record,
    Play,
    Emergency,
}

/// <summary>One key event as a low-level keyboard hook sees it.</summary>
/// <param name="IsFromPrecisio">The event carries <see cref="InputTag"/>: Precisio sent it itself.</param>
/// <param name="Time">When the event happened, in milliseconds of the system tick (the clock of <c>GetMessageTime</c>).</param>
/// <param name="Timestamp">When the hook saw it, in <c>Stopwatch</c> ticks, for recording.</param>
public readonly record struct KeyboardEvent(Key Key, bool IsDown, bool IsFromPrecisio, uint Time = 0, long Timestamp = 0);

/// <param name="Action">The hotkey this event fires, if any.</param>
/// <param name="Swallow">Keep the event from reaching other programs.</param>
public readonly record struct HotkeyDecision(HotkeyAction? Action, bool Swallow)
{
    public static HotkeyDecision Pass => default;
}

/// <summary>Whether Windows considers a key down right now, whoever pressed it.</summary>
public interface IKeyState
{
    bool IsDown(Key key);
}

/// <summary>
/// Decides, for each keyboard event, whether it fires one of Precisio's hotkeys and whether other programs see it.
/// </summary>
/// <remarks>
/// Only the physical keyboard counts: input Precisio sent itself never fires a hotkey and never changes what this
/// filter thinks is held, so a macro that presses Esc or holds Shift cannot stop itself or block the emergency stop.
/// <see cref="Handle"/> runs on the hook's thread; <see cref="EmergencyArmed"/> and
/// <see cref="ShouldHonorRegisteredEmergency"/> may be used from another.
/// </remarks>
public sealed class HotkeyFilter
{
    private const int MainKeyGroup = 4;

    /// <summary>How far a <c>WM_HOTKEY</c> may trail the key press that caused it.</summary>
    private const uint OwnPressWindowMs = 300;

    private readonly ushort? _emergencyKey;
    private bool _emergencyArmed;

    /// <summary>Tick time of the last emergency-key press Precisio sent itself, or -1 for none.</summary>
    private long _lastOwnEmergencyPress = -1;

    private readonly (HotkeyAction Action, Key Main, int Modifiers)[] _bindings;
    private readonly IKeyState _keyState;

    /// <summary>Physical keys seen going down and not yet up.</summary>
    private readonly HashSet<ushort> _held = [];

    /// <summary>Keys whose press fired a hotkey: their repeats and their release are swallowed as well.</summary>
    private readonly HashSet<ushort> _swallowed = [];

    public HotkeyFilter(IReadOnlyDictionary<HotkeyAction, KeyChord> bindings, IKeyState keyState)
    {
        _keyState = keyState;
        _bindings = bindings
            .Select(b => (b.Key, b.Value.Keys[^1], ModifierMask(b.Value.Keys.Take(b.Value.Keys.Count - 1))))
            .ToArray();
        _emergencyKey = bindings.TryGetValue(HotkeyAction.Emergency, out KeyChord? emergency)
            ? emergency.Keys[^1].VirtualKey
            : null;
    }

    public static IReadOnlyDictionary<HotkeyAction, KeyChord> Defaults { get; } = new Dictionary<HotkeyAction, KeyChord>
    {
        [HotkeyAction.StartStop] = KeyChord.Of(Keys.F6),
        [HotkeyAction.Record] = KeyChord.Of(Keys.F8),
        [HotkeyAction.Play] = KeyChord.Of(Keys.F9),
        [HotkeyAction.Emergency] = KeyChord.Of(Keys.Escape),
    };

    /// <summary>Whether the emergency hotkey is active. It is armed only while something runs.</summary>
    public bool EmergencyArmed
    {
        get => Volatile.Read(ref _emergencyArmed);
        set => Volatile.Write(ref _emergencyArmed, value);
    }

    /// <summary>
    /// Whether a <c>WM_HOTKEY</c> for the emergency key, registered as a fallback, should stop everything.
    /// </summary>
    /// <remarks>
    /// The hook cannot see keys while an elevated window is in front, but <c>RegisterHotKey</c> can. It also fires for
    /// the Esc a macro presses, which the hook did see: that one must not stop the macro.
    /// </remarks>
    /// <param name="messageTime">The message's <c>GetMessageTime</c>.</param>
    public bool ShouldHonorRegisteredEmergency(uint messageTime)
    {
        if (!EmergencyArmed)
        {
            return false;
        }

        long own = Interlocked.Read(ref _lastOwnEmergencyPress);
        return own < 0 || unchecked(messageTime - (uint)own) > OwnPressWindowMs;
    }

    public HotkeyDecision Handle(KeyboardEvent e)
    {
        if (e.IsFromPrecisio)
        {
            if (e.IsDown && e.Key.VirtualKey == _emergencyKey)
            {
                Interlocked.Exchange(ref _lastOwnEmergencyPress, e.Time);
            }

            return HotkeyDecision.Pass;
        }

        ushort vk = e.Key.VirtualKey;
        if (!e.IsDown)
        {
            _held.Remove(vk);
            return _swallowed.Remove(vk) ? new HotkeyDecision(null, Swallow: true) : HotkeyDecision.Pass;
        }

        // A swallowed key never reaches the Windows key state, so only its release, seen here, ends it. If the hook
        // misses that release (secure desktop, lock screen), the next press is taken for a repeat: one press lost.
        if (_swallowed.Contains(vk))
        {
            return new HotkeyDecision(null, Swallow: true);
        }

        if (Match(e.Key) is { } action)
        {
            _swallowed.Add(vk);
            return new HotkeyDecision(action, Swallow: true);
        }

        _held.Add(vk);
        return HotkeyDecision.Pass;
    }

    private HotkeyAction? Match(Key key)
    {
        int held = -1;
        foreach ((HotkeyAction action, Key main, int modifiers) in _bindings)
        {
            if (main.VirtualKey != key.VirtualKey || (action == HotkeyAction.Emergency && !EmergencyArmed))
            {
                continue;
            }

            if (held < 0)
            {
                held = HeldModifiers();
            }

            // The emergency stop must work whatever else the user is holding; the others match exactly, like
            // RegisterHotKey, so Ctrl+F6 in another program is not taken for F6.
            bool matches = action == HotkeyAction.Emergency ? (held & modifiers) == modifiers : held == modifiers;
            if (matches)
            {
                return action;
            }
        }

        return null;
    }

    /// <summary>Modifier groups held on the physical keyboard, forgetting any whose release the hook missed.</summary>
    private int HeldModifiers()
    {
        _held.RemoveWhere(vk => !_keyState.IsDown(new Key(vk)));
        return ModifierMask(_held.Select(vk => new Key(vk)));
    }

    private static int ModifierMask(IEnumerable<Key> keys)
    {
        int mask = 0;
        foreach (Key key in keys)
        {
            if (key.ModifierGroup < MainKeyGroup)
            {
                mask |= 1 << key.ModifierGroup;
            }
        }

        return mask;
    }
}
