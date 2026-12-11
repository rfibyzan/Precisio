namespace Precisio.Core.Macros.Editing;

/// <summary>One row of the editor's step list.</summary>
/// <param name="Step">The step itself, or for a block-end row the block it closes.</param>
/// <param name="Depth">How many blocks enclose the step; 0 at the top level.</param>
/// <param name="Number">The step's 1-based display number; a block-end row carries its block's number.</param>
/// <param name="IsBlockEnd">The closing row of a block ("akhir ulangi", "lepas Shift").</param>
/// <param name="IsFolded">A block shown without its steps and its block-end row.</param>
public sealed record StepRow(StepPath Path, MacroStep Step, int Depth, int Number, bool IsBlockEnd, bool IsFolded = false);

public static class StepRows
{
    /// <summary>
    /// Every step in pre-order. Each block is followed by its steps, then by its block-end row; a folded block by
    /// neither. Numbers count every step, shown or not.
    /// </summary>
    /// <param name="isFolded">Which blocks are folded; <c>null</c> for none.</param>
    public static IReadOnlyList<StepRow> Build(StepList steps, Func<BlockStep, bool>? isFolded = null)
    {
        var rows = new List<StepRow>(steps.Count);
        int number = 0;
        Add(steps, new StepPath([]), 0, isFolded, rows, ref number);
        return rows;
    }

    private static void Add(StepList steps, StepPath parent, int depth, Func<BlockStep, bool>? isFolded,
        List<StepRow>? rows, ref int number)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            StepPath path = parent.Child(i);
            MacroStep step = steps[i];
            int own = ++number;
            if (step is not BlockStep block)
            {
                rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: false));
                continue;
            }

            bool folded = isFolded?.Invoke(block) == true;
            rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: false, IsFolded: folded));

            // Hidden steps still take their numbers.
            Add(block.Steps, path, depth + 1, isFolded, folded ? null : rows, ref number);
            if (!folded)
            {
                rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: true));
            }
        }
    }
}
