using Precisio.Core.Timing;

namespace Precisio.Core.Tests.Fakes;

/// <summary>Clock whose waits complete instantly by jumping time forward to the target.</summary>
public sealed class FakeClock(TimeSpan start) : IClock
{
    public TimeSpan Now { get; private set; } = start;

    /// <summary>Extra time every wait costs, like a real clock that always wakes a little late.</summary>
    public TimeSpan TimePerWait { get; set; }

    public void Advance(TimeSpan by) => Now += by;

    public Task WaitUntilAsync(TimeSpan target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (target > Now)
        {
            Now = target;
        }

        Now += TimePerWait;
        return Task.CompletedTask;
    }
}
