using Precisio.Core.Input;

namespace Precisio.Core.Clicking;

public enum ClickType
{
    Single,
    Double,
}

public sealed record AutoClickerSettings
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(1);
    public static readonly TimeSpan RecommendedMinimumInterval = TimeSpan.FromMilliseconds(10);

    public required TimeSpan Interval { get; init; }

    public MouseButton Button { get; init; } = MouseButton.Left;

    public ClickType ClickType { get; init; } = ClickType.Single;

    /// <summary>How many times to click, or <c>null</c> to click until stopped.</summary>
    public int? RepeatCount { get; init; }

    /// <summary>Where to click, or <c>null</c> to click wherever the cursor is.</summary>
    public ScreenPoint? FixedPosition { get; init; }

    /// <summary>Each click lands up to this much earlier or later than its scheduled time.</summary>
    public TimeSpan IntervalJitter { get; init; } = TimeSpan.Zero;

    /// <summary>Each click lands up to this many pixels away from <see cref="FixedPosition"/> on each axis.</summary>
    public int PositionJitter { get; init; }

    public bool IsBelowRecommendedInterval => Interval < RecommendedMinimumInterval;

    /// <exception cref="ArgumentException">A setting is out of range; the parameter name says which.</exception>
    public void Validate()
    {
        if (Interval < MinimumInterval)
        {
            throw new ArgumentException("Interval must be at least 1 ms.", nameof(Interval));
        }

        if (RepeatCount is < 1)
        {
            throw new ArgumentException("Repeat count must be at least 1, or unset to click until stopped.", nameof(RepeatCount));
        }

        if (IntervalJitter < TimeSpan.Zero)
        {
            throw new ArgumentException("Interval jitter cannot be negative.", nameof(IntervalJitter));
        }

        // Two neighbouring clicks can each move by the jitter toward each other.
        if (IntervalJitter * 2 >= Interval)
        {
            throw new ArgumentException("Interval jitter must be less than half the interval.", nameof(IntervalJitter));
        }

        if (PositionJitter < 0)
        {
            throw new ArgumentException("Position jitter cannot be negative.", nameof(PositionJitter));
        }

        if (PositionJitter > 0 && FixedPosition is null)
        {
            throw new ArgumentException("Position jitter needs a fixed position; it would otherwise move the user's cursor.", nameof(PositionJitter));
        }
    }
}
