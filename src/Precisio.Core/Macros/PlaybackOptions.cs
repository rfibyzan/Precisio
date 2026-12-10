namespace Precisio.Core.Macros;

/// <summary>How often to play a whole macro in one session.</summary>
public abstract record PlaybackRepeat
{
    public static readonly PlaybackRepeat Endless = new Forever();

    private PlaybackRepeat()
    {
    }

    public sealed record Times(int Count) : PlaybackRepeat
    {
        public int Count { get; } = Count >= 1 ? Count : throw new ArgumentOutOfRangeException(nameof(Count));
    }

    /// <summary>Until stopped.</summary>
    public sealed record Forever : PlaybackRepeat;

    /// <summary>Until <see cref="Duration"/> has passed; stops mid-macro if it runs out there.</summary>
    public sealed record For(TimeSpan Duration) : PlaybackRepeat
    {
        public TimeSpan Duration { get; } = Duration > TimeSpan.Zero ? Duration : throw new ArgumentOutOfRangeException(nameof(Duration));
    }
}

/// <param name="Speed">0.25 to 100; 2 plays twice as fast. Scales every duration in the macro.</param>
public sealed record PlaybackOptions(double Speed, PlaybackRepeat Repeat)
{
    public const double MinSpeed = 0.25;
    public const double MaxSpeed = 100;

    public static readonly PlaybackOptions Once = new(1, new PlaybackRepeat.Times(1));

    public double Speed { get; } = Speed is >= MinSpeed and <= MaxSpeed ? Speed : throw new ArgumentOutOfRangeException(nameof(Speed));

    public PlaybackRepeat Repeat { get; } = Repeat ?? throw new ArgumentNullException(nameof(Repeat));
}

/// <summary>Which pass of the macro is playing (from 1) and which step in it.</summary>
public sealed record PlaybackPosition(int Iteration, StepPath Path);
