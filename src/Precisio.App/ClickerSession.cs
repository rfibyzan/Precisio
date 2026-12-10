using System.Diagnostics;
using Precisio.Core.Clicking;
using Precisio.Core.Input;
using Precisio.Win32;

namespace Precisio.App;

/// <summary>
/// One auto clicker run on its own thread. <see cref="HighResolutionClock"/> blocks while it waits, so the run
/// gets a dedicated thread instead of the thread pool, and the UI thread only reads progress.
/// </summary>
internal sealed class ClickerSession
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly CountingInputSimulator _input = new(new SendInputSimulator());
    private readonly Stopwatch _elapsed = new();
    private readonly Thread _thread;

    private ClickerSession(AutoClickerSettings settings, Action finished)
    {
        _thread = new Thread(() => Run(settings, finished))
        {
            IsBackground = true,
            Name = "Precisio auto clicker",
            // Wake up on time even when other programs keep the CPU busy.
            Priority = ThreadPriority.AboveNormal,
        };
    }

    public int Clicks => _input.Count;

    public TimeSpan Elapsed => _elapsed.Elapsed;

    /// <summary>Why the run ended early, or <c>null</c> if it finished or was stopped. Read after it finishes.</summary>
    public Exception? Failure { get; private set; }

    /// <param name="finished">Called on the clicker thread when the run ends for any reason.</param>
    public static ClickerSession Start(AutoClickerSettings settings, Action finished)
    {
        var session = new ClickerSession(settings, finished);
        session._elapsed.Start();
        session._thread.Start();
        return session;
    }

    public void Stop() => _cancellation.Cancel();

    /// <summary>Stops and waits briefly for the thread, so no click is sent after the window closes.</summary>
    public void StopAndWait()
    {
        Stop();
        _thread.Join(TimeSpan.FromSeconds(1));
    }

    private void Run(AutoClickerSettings settings, Action finished)
    {
        try
        {
            using var clock = new HighResolutionClock();
            var clicker = new AutoClicker(_input, clock, new SystemRandomSource());

            // The clock completes its waits synchronously, so this runs entirely on this thread.
            clicker.RunAsync(settings, _cancellation.Token).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            Failure = exception;
        }
        finally
        {
            _elapsed.Stop();
            finished();
        }
    }
}
