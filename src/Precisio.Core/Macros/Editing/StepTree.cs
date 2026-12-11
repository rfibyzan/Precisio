namespace Precisio.Core.Macros.Editing;

/// <summary>Reads and changes a step tree by <see cref="StepPath"/>. Changes build new lists; the input stays as it was.</summary>
public static class StepTree
{
    /// <exception cref="ArgumentException">The path is empty or leads to no step.</exception>
    public static MacroStep Get(StepList steps, StepPath path)
    {
        StepList level = Parent(steps, path);
        int index = path.Indices[^1];
        return index >= 0 && index < level.Count ? level[index] : throw NoStep(path);
    }

    /// <param name="at">Where the step will be: its last index may equal the count of that list.</param>
    /// <exception cref="ArgumentException">The path is empty or its parent list does not exist.</exception>
    public static StepList Insert(StepList steps, StepPath at, MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return InsertRange(steps, at, [step]);
    }

    /// <summary>Inserts <paramref name="items"/> in order, the first at <paramref name="at"/>, copying the list once.</summary>
    /// <param name="at">Where the first step will be: its last index may equal the count of that list.</param>
    /// <exception cref="ArgumentException">The path is empty or its parent list does not exist.</exception>
    public static StepList InsertRange(StepList steps, StepPath at, IReadOnlyList<MacroStep> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _ = Parent(steps, at);
        return Rebuild(steps, at, 0, (list, index) =>
        {
            if (index < 0 || index > list.Count)
            {
                throw NoStep(at);
            }

            var result = new List<MacroStep>(list.Count + items.Count);
            result.AddRange(list.Take(index));
            result.AddRange(items);
            result.AddRange(list.Skip(index));
            return new StepList(result);
        });
    }

    /// <exception cref="ArgumentException">The path is empty or leads to no step.</exception>
    public static StepList Remove(StepList steps, StepPath at) => RemoveRange(steps, at, 1);

    /// <summary>Removes <paramref name="count"/> steps starting at <paramref name="at"/>, copying the list once.</summary>
    /// <exception cref="ArgumentException">The path is empty, or the list has fewer steps from there.</exception>
    public static StepList RemoveRange(StepList steps, StepPath at, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        StepList level = Parent(steps, at);
        int first = at.Indices[^1];
        if (first < 0 || first + count > level.Count || (count == 0 && first > level.Count))
        {
            throw NoStep(at);
        }

        return Rebuild(steps, at, 0, (list, index) => new StepList(list.Take(index).Concat(list.Skip(index + count))));
    }

    /// <summary>Block levels in a step: 0 for an action, 1 + the deepest child for a block.</summary>
    public static int Height(MacroStep step) =>
        step is BlockStep block ? 1 + block.Steps.Select(Height).DefaultIfEmpty(0).Max() : 0;

    /// <summary>Whether <paramref name="step"/> may sit at a path of length <paramref name="pathLength"/>.</summary>
    /// <remarks>A block at path length L is allowed when L ≤ <see cref="Macro.MaxDepth"/>, as MacroAnalyzer's TooDeep.</remarks>
    public static bool Fits(MacroStep step, int pathLength)
    {
        int height = Height(step);
        return height == 0 || pathLength + height - 1 <= Macro.MaxDepth;
    }

    /// <summary>The list that holds the last index of <paramref name="path"/>.</summary>
    private static StepList Parent(StepList steps, StepPath path)
    {
        if (path.Indices.IsEmpty)
        {
            throw new ArgumentException("The path names no step.", nameof(path));
        }

        StepList level = steps;
        for (int depth = 0; depth < path.Indices.Length - 1; depth++)
        {
            int index = path.Indices[depth];
            level = index >= 0 && index < level.Count && level[index] is BlockStep block ? block.Steps : throw NoStep(path);
        }

        return level;
    }

    /// <summary>Applies <paramref name="change"/> to the list at the end of the path and rebuilds each block above it.</summary>
    private static StepList Rebuild(StepList list, StepPath path, int depth, Func<StepList, int, StepList> change)
    {
        int index = path.Indices[depth];
        if (depth == path.Indices.Length - 1)
        {
            return change(list, index);
        }

        var block = (BlockStep)list[index];
        BlockStep changed = block with { Steps = Rebuild(block.Steps, path, depth + 1, change) };
        return new StepList(list.Select((step, i) => i == index ? changed : step));
    }

    private static ArgumentException NoStep(StepPath path) => new($"No step at {path}.", nameof(path));
}
