using Precisio.Core.Clicking;

namespace Precisio.Core.Tests.Fakes;

/// <summary>Returns the given values in order and fails on any unexpected extra draw.</summary>
public sealed class SequenceRandomSource(params double[] values) : IRandomSource
{
    private readonly Queue<double> _values = new(values);

    public double NextDouble() =>
        _values.TryDequeue(out var value)
            ? value
            : throw new InvalidOperationException("Random source drawn more times than the test expected.");
}
