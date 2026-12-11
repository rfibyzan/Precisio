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
/// <param name="Captured">A hotkey field is capturing: the event is for it.</param>
public readonly record struct HotkeyDecision(HotkeyAction? Action, bool Swallow, bool Captured = false)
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
/// <see cref="Handle"/> runs on the hook's thread; <see cref="EmergencyArmed"/>, <see cref="Capturing"/>,
/// <see cref="SetBindings"/> and <see cref="ShouldHonorRegisteredEmergency"/> may be used from another.
/// </remarks>
public sealed class HotkeyFilter
{
    private const int MainKeyGroup = 4;

    /// <summary>How far a <c>WM_HOTKEY</c> may trail the key press that caused it.</summary>
    private const uint OwnPressWindowMs = 300;

    private Table _table;
    private bool _emergencyArmed;
    private bool _capturing;

    /// <summary>Tick time of the last emergency-key press Precisio sent itself, or -1 for none.</summary>
    private long _lastOwnEmergencyPress = -1;

    private readonly IKeyState _keyState;

    /// <summary>Physical keys seen going down and not yet up.</summary>
    private readonly HashSet<ushort> _held = [];

    /// <summary>Keys whose press fired a hotkey: their repeats and their release are swallowed as well.</summary>
    private readonly HashSet<ushort> _swallowed = [];

    public HotkeyFilter(IReadOnlyDictionary<HotkeyAction, KeyChord> bindings, IKeyState keyState)
    {
        _keyState = keyState;
        _table = new Table(bindings);
    }

    public static IReadOnlyDictionary<HotkeyAction, KeyChord> Defaults { get; } = HotkeyBindings.Default.ToDictionary();

    /// <summary>Replaces the hotkeys; the next key event already uses the new ones.</summary>
    public void SetBindings(IReadOnlyDictionary<HotkeyAction, KeyChord> bindings) =>
        Volatile.Write(ref _table, new Table(bindings));

    /// <summary>
    /// Whether a hotkey field is choosing a hotkey: every physical key goes to it, is swallowed, and fires nothing
    /// but an armed emergency stop.
    /// </summary>
    public bool Capturing
    {
        get => Volatile.Read(ref _capturing);
        set => Volatile.Write(ref _capturing, value);
    }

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
        Table table = Volatile.Read(ref _table);
        if (e.IsFromPrecisio)
        {
            if (e.IsDown && e.Key.VirtualKey == table.EmergencyKey)
            {
                Interlocked.Exchange(ref _lastOwnEmergencyPress, e.Time);
            }

            return HotkeyDecision.Pass;
        }

        ushort vk = e.Key.VirtualKey;
        bool capturing = Capturing;
        if (!e.IsDown)
        {
            _held.Remove(vk);
            return _swallowed.Remove(vk) ? new HotkeyDecision(null, Swallow: true, Captured: capturing) : HotkeyDecision.Pass;
        }

        if (capturing)
        {
            // The emergency stop keeps working; anything else is the hotkey being chosen. Remembered as swallowed,
            // so its release stays hidden even if the capture ends first.
            if (EmergencyArmed && Match(table, e.Key) is HotkeyAction.Emergency)
            {
                _swallowed.Add(vk);
                return new HotkeyDecision(HotkeyAction.Emergency, Swallow: true);
            }

            _swallowed.Add(vk);
            return new HotkeyDecision(null, Swallow: true, Captured: true);
        }

        // A swallowed key never reaches the Windows key state, so only its release, seen here, ends it. If the hook
        // misses that release (secure desktop, lock screen), the next press is taken for a repeat: one press lost.
        if (_swallowed.Contains(vk))
        {
            return new HotkeyDecision(null, Swallow: true);
        }

        if (Match(table, e.Key) is { } action)
        {
            _swallowed.Add(vk);
            return new HotkeyDecision(action, Swallow: true);
        }

        _held.Add(vk);
        return HotkeyDecision.Pass;
    }

    private HotkeyAction? Match(Table table, Key key)
    {
        int held = -1;
        foreach ((HotkeyAction action, Key main, int modifiers) in table.Bindings)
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

    /// <summary>The hotkeys in the form the hook matches them; replaced whole, so the hook never sees half a change.</summary>
    private sealed class Table(IReadOnlyDictionary<HotkeyAction, KeyChord> bindings)
    {
        public (HotkeyAction Action, Key Main, int Modifiers)[] Bindings { get; } = bindings
            .Select(b => (b.Key, b.Value.Keys[^1], ModifierMask(b.Value.Keys.Take(b.Value.Keys.Count - 1))))
            .ToArray();

        public ushort? EmergencyKey { get; } = bindings.TryGetValue(HotkeyAction.Emergency, out KeyChord? emergency)
            ? emergency.Keys[^1].VirtualKey
            : null;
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
