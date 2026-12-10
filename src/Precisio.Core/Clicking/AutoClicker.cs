using Precisio.Core.Input;
using Precisio.Core.Timing;

namespace Precisio.Core.Clicking;

public interface IRandomSource
{
    /// <summary>A value in [0, 1).</summary>
    double NextDouble();
}

public sealed class SystemRandomSource : IRandomSource
{
    public double NextDouble() => Random.Shared.NextDouble();
}

public sealed class AutoClicker(IInputSimulator input, IClock clock, IRandomSource random)
{
    /// <summary>Clicks according to <paramref name="settings"/> until the repeat count is reached or cancellation.</summary>
    /// <returns>The number of clicks performed (a double click counts once).</returns>
    /// <remarks>
    /// Click <c>i</c> is scheduled at <c>anchor + i * interval</c>, never relative to the previous click, so time
    /// spent waking up and sending input does not accumulate. If the schedule falls more than one interval behind
    /// (the machine stalled), the anchor moves to now instead of firing the missed clicks in a burst.
    /// </remarks>
    public async Task<int> RunAsync(AutoClickerSettings settings, CancellationToken cancellationToken)
    {
        settings.Validate();

        int clicksPerEvent = settings.ClickType == ClickType.Double ? 2 : 1;
        TimeSpan anchor = clock.Now;
        long index = 0;
        int done = 0;

        try
        {
            while (settings.RepeatCount is not { } limit || done < limit)
            {
                TimeSpan target = anchor + Scaled(settings.Interval, index) + NextIntervalOffset(settings);
                await clock.WaitUntilAsync(target, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                input.Click(settings.Button, clicksPerEvent, NextPosition(settings));
                done++;
                index++;

                if (clock.Now - (anchor + Scaled(settings.Interval, index)) > settings.Interval)
                {
                    anchor = clock.Now;
                    index = 0;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        return done;
    }

    private static TimeSpan Scaled(TimeSpan interval, long count) => TimeSpan.FromTicks(interval.Ticks * count);

    private TimeSpan NextIntervalOffset(AutoClickerSettings settings) =>
        settings.IntervalJitter == TimeSpan.Zero
            ? TimeSpan.Zero
            : TimeSpan.FromTicks((long)Math.Round(Spread() * settings.IntervalJitter.Ticks));

    private ScreenPoint? NextPosition(AutoClickerSettings settings)
    {
        if (settings.FixedPosition is not { } position || settings.PositionJitter == 0)
        {
            return settings.FixedPosition;
        }

        int dx = (int)Math.Round(Spread() * settings.PositionJitter);
        int dy = (int)Math.Round(Spread() * settings.PositionJitter);
        return new ScreenPoint(position.X + dx, position.Y + dy);
    }

    /// <summary>A random value in [-1, 1).</summary>
    private double Spread() => random.NextDouble() * 2 - 1;
}
