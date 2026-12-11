namespace Precisio.Core.Macros.Editing;

/// <summary>One row of the editor's step list.</summary>
/// <param name="Step">The step itself, or for a block-end row the block it closes.</param>
/// <param name="Depth">How many blocks enclose the step; 0 at the top level.</param>
/// <param name="Number">The step's 1-based display number; a block-end row carries its block's number.</param>
/// <param name="IsBlockEnd">The closing row of a block ("akhir ulangi", "lepas Shift").</param>
/// <param name="IsFolded">A block shown without its steps and its block-end row, or a folded run of moves.</param>
/// <param name="Run">
/// On the first move of a run of moves: the whole run. A folded run is this one row, standing for all its steps.
/// </param>
public sealed record StepRow(
    StepPath Path, MacroStep Step, int Depth, int Number, bool IsBlockEnd, bool IsFolded = false, MoveRun? Run = null);

/// <summary>Consecutive cursor moves, with only waits between them, as a recording makes them.</summary>
/// <param name="Length">How many steps the run holds, waits included.</param>
/// <param name="Moves">How many of them are moves.</param>
/// <param name="DurationUs">The waits between the moves, added up.</param>
public sealed record MoveRun(int Length, int Moves, long DurationUs);

public static class StepRows
{
    /// <summary>The fewest moves that make a run.</summary>
    public const int MinRunMoves = 2;

    /// <summary>
    /// Every step in pre-order. Each block is followed by its steps, then by its block-end row; a folded block by
    /// neither. A run of moves is one folded row unless it is open. Numbers count every step, shown or not.
    /// </summary>
    /// <param name="isFolded">Which blocks are folded; <c>null</c> for none.</param>
    /// <param name="isRunOpen">Which moves belong to an open run: a run is open when any of its moves is; <c>null</c> for none.</param>
    public static IReadOnlyList<StepRow> Build(
        StepList steps, Func<BlockStep, bool>? isFolded = null, Func<MoveStep, bool>? isRunOpen = null)
    {
        var rows = new List<StepRow>(steps.Count);
        int number = 0;
        Add(steps, new StepPath([]), 0, isFolded, isRunOpen, rows, ref number);
        return rows;
    }

    /// <summary>
    /// The run of moves holding <paramref name="index"/> of <paramref name="level"/>: from its first move to its last,
    /// with only moves and waits between and at least <see cref="MinRunMoves"/> moves. <c>null</c> if there is none.
    /// </summary>
    public static (int First, int Last)? RunAt(StepList level, int index)
    {
        if (index < 0 || index >= level.Count || level[index] is not (MoveStep or WaitStep))
        {
            return null;
        }

        int first = index;
        while (first > 0 && level[first - 1] is MoveStep or WaitStep)
        {
            first--;
        }

        int last = index;
        while (last < level.Count - 1 && level[last + 1] is MoveStep or WaitStep)
        {
            last++;
        }

        while (first <= last && level[first] is not MoveStep)
        {
            first++;
        }

        while (last >= first && level[last] is not MoveStep)
        {
            last--;
        }

        if (index < first || index > last)
        {
            return null;
        }

        int moves = 0;
        for (int i = first; i <= last && moves < MinRunMoves; i++)
        {
            moves += level[i] is MoveStep ? 1 : 0;
        }

        return moves >= MinRunMoves ? (first, last) : null;
    }

    private static void Add(StepList steps, StepPath parent, int depth, Func<BlockStep, bool>? isFolded,
        Func<MoveStep, bool>? isRunOpen, List<StepRow>? rows, ref int number)
    {
        int openUntil = -1; // The last step of an open run: its moves are rows of their own.
        for (int i = 0; i < steps.Count; i++)
        {
            StepPath path = parent.Child(i);
            MacroStep step = steps[i];
            int own = ++number;
            if (step is MoveStep && i > openUntil && Run(steps, i, isRunOpen) is { } run)
            {
                rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: false, IsFolded: !run.Open, run.Run));
                if (run.Open)
                {
                    openUntil = i + run.Run.Length - 1;
                }
                else
                {
                    number += run.Run.Length - 1;
                    i += run.Run.Length - 1;
                }

                continue;
            }

            if (step is not BlockStep block)
            {
                rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: false));
                continue;
            }

            bool folded = isFolded?.Invoke(block) == true;
            rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: false, IsFolded: folded));

            // Hidden steps still take their numbers.
            Add(block.Steps, path, depth + 1, isFolded, isRunOpen, folded ? null : rows, ref number);
            if (!folded)
            {
                rows?.Add(new StepRow(path, step, depth, own, IsBlockEnd: true));
            }
        }
    }

    /// <summary>The run that starts at <paramref name="start"/>, if a run starts there.</summary>
    private static (MoveRun Run, bool Open)? Run(StepList steps, int start, Func<MoveStep, bool>? isRunOpen)
    {
        // The moves at and after start, with waits between; a move before start would have started the run there.
        int moves = 0;
        int last = start;
        long duration = 0;
        long pending = 0;
        bool open = false;
        for (int i = start; i < steps.Count && steps[i] is MoveStep or WaitStep; i++)
        {
            if (steps[i] is WaitStep wait)
            {
                pending += wait.DurationUs;
                continue;
            }

            moves++;
            last = i;
            duration += pending;
            pending = 0;
            open |= isRunOpen?.Invoke((MoveStep)steps[i]) == true;
        }

        return moves >= MinRunMoves ? (new MoveRun(last - start + 1, moves, duration), open) : null;
    }
}
