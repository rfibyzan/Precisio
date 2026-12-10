namespace Precisio.Core.Macros.Editing;

/// <summary>One row of the editor's step list.</summary>
/// <param name="Step">The step itself, or for a block-end row the block it closes.</param>
/// <param name="Depth">How many blocks enclose the step; 0 at the top level.</param>
/// <param name="Number">The step's 1-based display number; a block-end row carries its block's number.</param>
/// <param name="IsBlockEnd">The closing row of a block ("akhir ulangi", "lepas Shift").</param>
public sealed record StepRow(StepPath Path, MacroStep Step, int Depth, int Number, bool IsBlockEnd);

public static class StepRows
{
    /// <summary>Every step in pre-order. Each block is followed by its steps, then by its block-end row.</summary>
    public static IReadOnlyList<StepRow> Build(StepList steps)
    {
        var rows = new List<StepRow>(steps.Count);
        int number = 0;
        Add(steps, new StepPath([]), 0, rows, ref number);
        return rows;
    }

    private static void Add(StepList steps, StepPath parent, int depth, List<StepRow> rows, ref int number)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            StepPath path = parent.Child(i);
            MacroStep step = steps[i];
            int own = ++number;
            rows.Add(new StepRow(path, step, depth, own, IsBlockEnd: false));
            if (step is BlockStep block)
            {
                Add(block.Steps, path, depth + 1, rows, ref number);
                rows.Add(new StepRow(path, step, depth, own, IsBlockEnd: true));
            }
        }
    }
}
