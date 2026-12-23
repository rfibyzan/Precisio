namespace Precisio.Core.Windowing;

/// <summary>
/// A value on its way from one number to another. It only answers what the value is at a given time, so the window
/// decides when to paint, and a tween that is over costs nothing.
/// </summary>
public readonly struct Tween
{
    private readonly double _from;
    private readonly double _to;
    private readonly long _startUs;
    private readonly long _durationUs;

    private Tween(double from, double to, long startUs, long durationUs)
    {
        _from = from;
        _to = to;
        _startUs = startUs;
        _durationUs = durationUs;
    }

    /// <summary>A value that stays where it is.</summary>
    public static Tween At(double value) => new(value, value, 0, 0);

    /// <summary>Heads for <paramref name="target"/> from wherever the value is now, so reversing midway never jumps.</summary>
    public Tween To(double target, long nowUs, long durationUs) => new(ValueAt(nowUs), target, nowUs, durationUs);

    public bool IsMovingAt(long nowUs) => nowUs - _startUs < _durationUs;

    public double ValueAt(long nowUs) =>
        IsMovingAt(nowUs) ? _from + (_to - _from) * SmoothOut((double)(nowUs - _startUs) / _durationUs) : _to;

    /// <summary>The curve <c>cubic-bezier(0.22, 1, 0.36, 1)</c>: fast at first, then settling.</summary>
    /// <param name="time">How much of the duration has passed, 0 to 1.</param>
    public static double SmoothOut(double time)
    {
        if (time <= 0)
        {
            return 0;
        }

        if (time >= 1)
        {
            return 1;
        }

        // The curve gives time and value for a parameter; time only grows with it, so halving finds the parameter.
        double low = 0;
        double high = 1;
        for (int i = 0; i < 20; i++)
        {
            double middle = (low + high) / 2;
            if (Bezier(0.22, 0.36, middle) < time)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return Bezier(1, 1, (low + high) / 2);
    }

    private static double Bezier(double first, double second, double s)
    {
        double rest = 1 - s;
        return 3 * rest * rest * s * first + 3 * rest * s * s * second + s * s * s;
    }
}
