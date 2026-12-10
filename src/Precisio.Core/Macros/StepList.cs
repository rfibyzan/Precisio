using System.Collections;
using System.Collections.Immutable;

namespace Precisio.Core.Macros;

/// <summary>An immutable list of steps that compares element by element, so macros compare by content.</summary>
public sealed class StepList : IReadOnlyList<MacroStep>, IEquatable<StepList>
{
    public static readonly StepList Empty = new([]);

    private readonly ImmutableArray<MacroStep> _steps;

    public StepList(IEnumerable<MacroStep> steps)
    {
        _steps = [.. steps];
        if (_steps.Any(s => s is null))
        {
            throw new ArgumentException("A step list cannot contain null.", nameof(steps));
        }
    }

    public static StepList Of(params MacroStep[] steps) => steps.Length == 0 ? Empty : new StepList(steps);

    public int Count => _steps.Length;

    public MacroStep this[int index] => _steps[index];

    public IEnumerator<MacroStep> GetEnumerator() => ((IEnumerable<MacroStep>)_steps).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(StepList? other) => other is not null && _steps.SequenceEqual(other._steps);

    public override bool Equals(object? obj) => Equals(obj as StepList);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (MacroStep step in _steps)
        {
            hash.Add(step);
        }

        return hash.ToHashCode();
    }
}

/// <summary>A sequence of steps, played from the top. Files store it with a format version.</summary>
public sealed record Macro(StepList Steps)
{
    /// <summary>How deeply blocks may nest; the top level is depth 0.</summary>
    public const int MaxDepth = 8;

    public StepList Steps { get; } = Steps ?? throw new ArgumentNullException(nameof(Steps));
}

/// <summary>Where a step sits: its index in each enclosing list, from the top level down.</summary>
public readonly struct StepPath(ImmutableArray<int> indices) : IEquatable<StepPath>
{
    public ImmutableArray<int> Indices { get; } = indices.IsDefault ? [] : indices;

    public StepPath Child(int index) => new(Indices.Add(index));

    public bool Equals(StepPath other) => Indices.SequenceEqual(other.Indices);

    public override bool Equals(object? obj) => obj is StepPath other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (int index in Indices)
        {
            hash.Add(index);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => string.Join(".", Indices);

    public static bool operator ==(StepPath left, StepPath right) => left.Equals(right);

    public static bool operator !=(StepPath left, StepPath right) => !left.Equals(right);
}
