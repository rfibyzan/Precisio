namespace Precisio.Core.Timing;

public interface IClock
{
    /// <summary>Monotonic time since an arbitrary fixed origin.</summary>
    TimeSpan Now { get; }

    /// <summary>Completes once <see cref="Now"/> has reached <paramref name="target"/>; immediately if it already has.</summary>
    Task WaitUntilAsync(TimeSpan target, CancellationToken cancellationToken);
}
