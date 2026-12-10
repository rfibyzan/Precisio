using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using Precisio.Core.Timing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Precisio.Win32;

/// <summary>
/// Stopwatch-based clock that sleeps on a high-resolution waitable timer: the thread uses no CPU while it
/// waits and wakes within about half a millisecond of the target.
/// </summary>
/// <remarks>
/// <see cref="WaitUntilAsync"/> blocks the calling thread and returns a completed task, so run the clicker or
/// player on a dedicated thread, never on the UI thread. One instance serves one thread at a time.
/// On Windows older than 10 version 1803 the high-resolution timer does not exist; the clock then raises the
/// system timer resolution to 1 ms for its lifetime instead.
/// </remarks>
public sealed class HighResolutionClock : IClock, IDisposable
{
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private readonly SafeFileHandle _timer;
    private readonly bool _raisedTimerResolution;
    private bool _disposed;

    public HighResolutionClock()
    {
        const uint access = 0x001F_0003; // TIMER_ALL_ACCESS

        _timer = PInvoke.CreateWaitableTimerEx(null, (string?)null, PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, access);
        if (_timer.IsInvalid)
        {
            _timer.Dispose();
            _timer = PInvoke.CreateWaitableTimerEx(null, (string?)null, 0, access);
            if (_timer.IsInvalid)
            {
                throw new Win32Exception();
            }

            PInvoke.timeBeginPeriod(1);
            _raisedTimerResolution = true;
        }
    }

    public TimeSpan Now => _stopwatch.Elapsed;

    public unsafe Task WaitUntilAsync(TimeSpan target, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // The cancellation handle is only allocated when a wait is actually needed.
        Span<HANDLE> handles = stackalloc HANDLE[2];
        bool handlesReady = false;
        bool timerRef = false, cancelRef = false;
        SafeWaitHandle? cancelHandle = null;

        try
        {
            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }

                TimeSpan remaining = target - Now;
                if (remaining <= TimeSpan.Zero)
                {
                    return Task.CompletedTask;
                }

                if (!handlesReady)
                {
                    cancelHandle = cancellationToken.WaitHandle.SafeWaitHandle;
                    _timer.DangerousAddRef(ref timerRef);
                    cancelHandle.DangerousAddRef(ref cancelRef);
                    handles[0] = (HANDLE)_timer.DangerousGetHandle();
                    handles[1] = (HANDLE)cancelHandle.DangerousGetHandle();
                    handlesReady = true;
                }

                // A negative due time is relative, in 100 ns units, which is what TimeSpan ticks are.
                long dueTime = -remaining.Ticks;
                if (!PInvoke.SetWaitableTimer(handles[0], &dueTime, 0, null, null, false))
                {
                    throw new Win32Exception();
                }

                WAIT_EVENT result = PInvoke.WaitForMultipleObjects(handles, false, PInvoke.INFINITE);
                if (result == WAIT_EVENT.WAIT_FAILED)
                {
                    throw new Win32Exception();
                }

                // Loop: the timer can fire a hair before the stopwatch agrees, and the wait may have been cancelled.
            }
        }
        finally
        {
            if (timerRef)
            {
                _timer.DangerousRelease();
            }

            if (cancelRef)
            {
                cancelHandle!.DangerousRelease();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Dispose();
        if (_raisedTimerResolution)
        {
            PInvoke.timeEndPeriod(1);
        }
    }
}
