using Precisio.Core.Input;
using Precisio.Core.Macros;

namespace Precisio.Core.Recording;

/// <summary>
/// Turns hook events into steps as they come: each event as the low-level step it is, with a Wait for the time
/// since the step before. Nothing is merged into clicks or typed text, and no move is left out.
/// </summary>
/// <remarks>
/// <para>
/// Waits come from each event's time since the start, rounded once, so they add up to the recording's real length
/// however many there are.
/// </para>
/// <para>
/// Steps are kept as they are made, so a long recording costs no more at the end than along the way. Once
/// <see cref="MaxSteps"/> is reached the recording is full and further events are ignored.
/// </para>
/// </remarks>
public sealed class MacroRecorder
{
    /// <summary>
    /// The most steps a recording holds: as many of the largest step as fit in a file that still opens
    /// (<see cref="Macros.Files.MacroFile.MaxBytes"/>, about 59 MB).
    /// </summary>
    public const int MaxSteps = 350_000;

    private const int WheelDelta = 120;
    private const int SpaceKey = 0x20;
    private const int EnterKey = 0x0D;
    private const int MenuKey = 0x5D;
    private const int F4Key = 0x73;

    private readonly long _start;
    private readonly long _ticksPerSecond;
    private readonly List<MacroStep> _steps = [];

    /// <summary>Buttons and keys seen going down during the recording and not yet up.</summary>
    private readonly HashSet<MouseButton> _buttons = [];
    private readonly HashSet<ushort> _keys = [];

    /// <summary>Microseconds from the start to the last step kept.</summary>
    private long _lastUs;

    /// <summary>Wheel movement short of a whole notch, as touchpads send it.</summary>
    private int _wheel;
    private int _horizontalWheel;

    /// <summary>Index of the last press that can push a button (left click, Space, Enter), or -1.</summary>
    private int _lastPress = -1;

    /// <summary>Index of the last press that opens a context menu (right button, Menu key), or -1.</summary>
    private int _lastMenuPress = -1;

    /// <summary>Index of the last time Alt went down, and of the Alt of the last Alt+F4, or -1.</summary>
    private int _lastAlt = -1;
    private int _lastCloseShortcut = -1;

    /// <param name="startTimestamp">When recording began, in the events' clock.</param>
    /// <param name="ticksPerSecond">The frequency of that clock (<c>Stopwatch.Frequency</c>).</param>
    public MacroRecorder(long startTimestamp, long ticksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerSecond);
        _start = startTimestamp;
        _ticksPerSecond = ticksPerSecond;
    }

    public int StepCount => _steps.Count;

    /// <summary>Whether the recording reached <see cref="MaxSteps"/>; events are ignored from then on.</summary>
    public bool IsFull { get; private set; }

    public void Add(RecordedEvent e)
    {
        if (IsFull || e.IsFromPrecisio)
        {
            return;
        }

        List<MacroStep> actions = Actions(e);
        if (actions.Count == 0)
        {
            if (e.Kind is RecordedKind.Wheel or RecordedKind.HorizontalWheel)
            {
                Commit(e); // A fraction of a notch: keep it for the next.
            }

            return;
        }

        long at = Math.Max(_lastUs, ToMicroseconds(e.Timestamp));
        long gap = at - _lastUs;
        long waits = (gap + MacroStep.MaxDurationUs - 1) / MacroStep.MaxDurationUs;
        if (_steps.Count + waits + actions.Count > MaxSteps)
        {
            IsFull = true;
            return;
        }

        bool altHeld = _keys.Any(IsAlt);
        Commit(e);
        for (long left = gap; left > 0; left -= MacroStep.MaxDurationUs)
        {
            _steps.Add(new WaitStep(Math.Min(left, MacroStep.MaxDurationUs)));
        }

        if (PushesButton(e))
        {
            _lastPress = _steps.Count;
        }
        else if (OpensMenu(e))
        {
            _lastMenuPress = _steps.Count;
        }
        else if (e.Kind == RecordedKind.KeyDown && IsAlt((ushort)e.Data) && !altHeld)
        {
            _lastAlt = _steps.Count; // Held down it repeats; the first one counts.
        }
        else if (e.Kind == RecordedKind.KeyDown && e.Data == F4Key && altHeld)
        {
            _lastCloseShortcut = _lastAlt;
        }

        _steps.AddRange(actions);
        _lastUs = at;
    }

    /// <summary>The steps recorded so far, with no Wait after the last.</summary>
    /// <param name="cut">What to leave out at the end: the presses that stopped the recording.</param>
    public StepList Finish(RecordingCut cut)
    {
        int count = cut switch
        {
            RecordingCut.MenuOpen when _lastMenuPress >= 0 => _lastMenuPress,
            RecordingCut.MenuOpen or RecordingCut.LastPress when _lastPress >= 0 => _lastPress,
            RecordingCut.WindowClose when Math.Max(_lastPress, _lastCloseShortcut) is >= 0 and var close => close,
            _ => _steps.Count,
        };
        while (count > 0 && _steps[count - 1] is WaitStep)
        {
            count--;
        }

        return new StepList(_steps.Take(count));
    }

    /// <summary>The steps <paramref name="e"/> makes, without changing any state yet.</summary>
    private List<MacroStep> Actions(RecordedEvent e)
    {
        switch (e.Kind)
        {
            case RecordedKind.Move:
                return [new MoveStep(e.At)];
            case RecordedKind.ButtonDown:
                return [new MouseButtonStep((MouseButton)e.Data, ButtonAction.Down, e.At)];
            case RecordedKind.ButtonUp:
                return _buttons.Contains((MouseButton)e.Data)
                    ? [new MouseButtonStep((MouseButton)e.Data, ButtonAction.Up, e.At)]
                    : [];
            case RecordedKind.KeyDown:
                return [new KeyStep(KeyChord.Of(new Key((ushort)e.Data)), KeyAction.Down)];
            case RecordedKind.KeyUp:
                return _keys.Contains((ushort)e.Data)
                    ? [new KeyStep(KeyChord.Of(new Key((ushort)e.Data)), KeyAction.Up)]
                    : [];
            default:
                bool horizontal = e.Kind == RecordedKind.HorizontalWheel;
                int total = (horizontal ? _horizontalWheel : _wheel) + e.Data;
                int notches = Math.Abs(total / WheelDelta);
                ScrollDirection direction = (horizontal, total > 0) switch
                {
                    (false, true) => ScrollDirection.Up,
                    (false, false) => ScrollDirection.Down,
                    (true, true) => ScrollDirection.Right,
                    (true, false) => ScrollDirection.Left,
                };

                var steps = new List<MacroStep>();
                for (int left = notches; left > 0; left -= ScrollStep.MaxTicks)
                {
                    steps.Add(new ScrollStep(direction, Math.Min(left, ScrollStep.MaxTicks), e.At));
                }

                return steps;
        }
    }

    /// <summary>Updates what is held and the wheel remainder for an event whose steps are kept.</summary>
    private void Commit(RecordedEvent e)
    {
        switch (e.Kind)
        {
            case RecordedKind.ButtonDown:
                _buttons.Add((MouseButton)e.Data);
                break;
            case RecordedKind.ButtonUp:
                _buttons.Remove((MouseButton)e.Data);
                break;
            case RecordedKind.KeyDown:
                _keys.Add((ushort)e.Data);
                break;
            case RecordedKind.KeyUp:
                _keys.Remove((ushort)e.Data);
                break;
            case RecordedKind.Wheel:
                _wheel = (_wheel + e.Data) % WheelDelta;
                break;
            case RecordedKind.HorizontalWheel:
                _horizontalWheel = (_horizontalWheel + e.Data) % WheelDelta;
                break;
        }
    }

    private static bool PushesButton(RecordedEvent e) => e.Kind switch
    {
        RecordedKind.ButtonDown => e.Data == (int)MouseButton.Left,
        RecordedKind.KeyDown => e.Data is SpaceKey or EnterKey,
        _ => false,
    };

    private static bool IsAlt(ushort key) => key is 0x12 or 0xA4 or 0xA5;

    private static bool OpensMenu(RecordedEvent e) => e.Kind switch
    {
        RecordedKind.ButtonDown => e.Data == (int)MouseButton.Right,
        RecordedKind.KeyDown => e.Data == MenuKey,
        _ => false,
    };

    private long ToMicroseconds(long timestamp)
    {
        long ticks = Math.Max(0, timestamp - _start);
        return (long)((Int128)ticks * 1_000_000 / _ticksPerSecond);
    }
}
