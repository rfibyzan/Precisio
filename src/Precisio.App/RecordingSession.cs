using System.Collections.Concurrent;
using System.Diagnostics;
using Precisio.Core.Hotkeys;
using Precisio.Core.Macros;
using Precisio.Core.Recording;
using Precisio.Win32;

namespace Precisio.App;

/// <summary>
/// One recording: the mouse hook, installed only for now, and the keyboard events the main window's hook passes
/// on. Hook threads only queue events; the UI thread turns them into steps a few times a second.
/// </summary>
internal sealed class RecordingSession
{
    private readonly ConcurrentQueue<RecordedEvent> _events = new();
    private readonly MacroRecorder _recorder;
    private readonly MouseHook _mouse;
    private readonly long _start;
    private volatile bool _stopped;

    /// <exception cref="System.ComponentModel.Win32Exception">Windows refused the mouse hook.</exception>
    public RecordingSession()
    {
        _start = Stopwatch.GetTimestamp();
        _recorder = new MacroRecorder(_start, Stopwatch.Frequency);
        _mouse = new MouseHook(Queue);
    }

    public int StepCount => _recorder.StepCount;

    /// <summary>Whether the recording reached its limit; the window stops it then.</summary>
    public bool IsFull => _recorder.IsFull;

    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_start);

    /// <summary>A key the hotkeys did not take. Runs on the keyboard hook's thread: queue it and return.</summary>
    public void OnKey(KeyboardEvent e) =>
        Queue(RecordedEvent.Key(e.Timestamp, e.Key, e.IsDown) with { IsFromPrecisio = e.IsFromPrecisio });

    /// <summary>Turns the queued events into steps. UI thread.</summary>
    public void Drain()
    {
        while (_events.TryDequeue(out RecordedEvent e))
        {
            _recorder.Add(e);
        }
    }

    /// <summary>Removes the mouse hook and returns what was recorded. UI thread.</summary>
    /// <param name="cut">What to leave out at the end: the presses that stopped the recording.</param>
    public StepList Stop(RecordingCut cut)
    {
        _stopped = true;
        _mouse.Dispose();
        Drain();
        return _recorder.Finish(cut);
    }

    private void Queue(RecordedEvent e)
    {
        if (!_stopped)
        {
            _events.Enqueue(e);
        }
    }
}
