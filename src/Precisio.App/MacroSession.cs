using Precisio.Core.Macros;
using Precisio.Win32;

namespace Precisio.App;

/// <summary>
/// One macro playback on its own thread, like <see cref="ClickerSession"/>: <see cref="HighResolutionClock"/>
/// blocks while it waits, and the UI thread only reads progress.
/// </summary>
internal sealed class MacroSession
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly MacroPlayer _player;
    private readonly Thread _thread;
    private int _pass;
    private int _completedPasses;

    private MacroSession(Macro macro, PlaybackOptions options, HighResolutionClock clock, Action finished)
    {
        Macro = macro;
        _player = new MacroPlayer(new SendInputSimulator(), clock);
        _thread = new Thread(() => Run(macro, options, clock, finished))
        {
            IsBackground = true,
            Name = "Precisio macro player",
            // Wake up on time even when other programs keep the CPU busy.
            Priority = ThreadPriority.AboveNormal,
        };
    }

    /// <summary>The pass playing now (from 1), or the last one that played. Safe to read from any thread.</summary>
    public int Pass
    {
        get
        {
            if (_player.Position is { } position)
            {
                Volatile.Write(ref _pass, position.Iteration);
            }

            return Volatile.Read(ref _pass);
        }
    }

    /// <summary>The macro this session plays: a snapshot, unchanged by edits made while it plays.</summary>
    public Macro Macro { get; }

    /// <summary>The step about to run or running, or <c>null</c>. Safe to read from any thread.</summary>
    public PlaybackPosition? Position => _player.Position;

    /// <summary>Whole passes that finished. Read after the session finishes.</summary>
    public int CompletedPasses => Volatile.Read(ref _completedPasses);

    /// <summary>Why playback ended early, or <c>null</c> if it finished or was stopped. Read after it finishes.</summary>
    public Exception? Failure { get; private set; }

    /// <param name="finished">Called on the player thread when playback ends for any reason.</param>
    public static MacroSession Start(Macro macro, PlaybackOptions options, Action finished)
    {
        var session = new MacroSession(macro, options, new HighResolutionClock(), finished);
        session._thread.Start();
        return session;
    }

    public void Stop() => _cancellation.Cancel();

    /// <summary>Stops and waits briefly, so held keys are released and nothing is sent after the window closes.</summary>
    public void StopAndWait()
    {
        Stop();
        _thread.Join(TimeSpan.FromSeconds(1));
    }

    private void Run(Macro macro, PlaybackOptions options, HighResolutionClock clock, Action finished)
    {
        try
        {
            // The clock completes its waits synchronously, so this runs entirely on this thread.
            int completed = _player.RunAsync(macro, options, _cancellation.Token).GetAwaiter().GetResult();
            Volatile.Write(ref _completedPasses, completed);
            // A short macro can finish before the UI ever reads the position.
            Volatile.Write(ref _pass, Math.Max(Pass, completed));
        }
        catch (Exception exception)
        {
            Failure = exception;
        }
        finally
        {
            clock.Dispose();
            finished();
        }
    }
}
