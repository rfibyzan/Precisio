namespace Precisio.Core.Macros.Editing;

/// <summary>
/// The editor's model: the steps, the rows it draws, one selected row, and the editing commands with undo and redo.
/// </summary>
/// <remarks>
/// Every command is a short list of inserts and removes. Undo replays that list backwards with each operation
/// swapped, so history costs a few steps per edit rather than a copy of the macro.
/// </remarks>
public sealed class MacroEditor
{
    public const int UndoLimit = 1000;

    private readonly LinkedList<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();
    private Selection? _selection;

    public MacroEditor(StepList steps)
    {
        Steps = steps ?? throw new ArgumentNullException(nameof(steps));
        Rows = StepRows.Build(steps);
        Selected = Rows.Count > 0 ? 0 : -1;
        _selection = Rows.Count > 0 ? new Selection(Rows[0].Path, false) : null;
    }

    public StepList Steps { get; private set; }

    /// <summary>The rows to draw, rebuilt after every change.</summary>
    public IReadOnlyList<StepRow> Rows { get; private set; }

    /// <summary>The selected row, or -1 only when there are no rows.</summary>
    public int Selected { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is not a row.</exception>
    public void Select(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
        Selected = row;
        _selection = new Selection(Rows[row].Path, Rows[row].IsBlockEnd);
    }

    /// <summary>
    /// Inserts <paramref name="step"/> after the selected step at its level; as the first step of a selected block
    /// header; after the block for a selected block end; at the end when nothing is selected. Selects the new step.
    /// </summary>
    /// <returns><c>false</c> if the step would nest blocks deeper than <see cref="Macro.MaxDepth"/>.</returns>
    public bool Add(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        StepPath at = _selection switch
        {
            null => new StepPath([Steps.Count]),
            { IsBlockEnd: false } s when StepTree.Get(Steps, s.Path) is BlockStep => s.Path.Child(0),
            { } s => Sibling(s.Path, 1),
        };

        return StepTree.Fits(step, at.Indices.Length)
            && Do([new Op(true, at, step)], new Selection(at, false));
    }

    /// <summary>Removes the selected step; a block goes with all its steps.</summary>
    public bool Delete()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        StepPath path = selected.Path;
        StepList after = StepTree.Remove(Steps, path);
        int index = path.Indices[^1];
        StepList level = path.Indices.Length == 1 ? after : ((BlockStep)StepTree.Get(after, Parent(path))).Steps;
        Selection? next = index < level.Count ? new Selection(path, false)
            : index > 0 ? new Selection(Sibling(path, -1), false)
            : path.Indices.Length > 1 ? new Selection(Parent(path), false)
            : null;

        return Do([new Op(false, path, StepTree.Get(Steps, path))], next);
    }

    /// <summary>Inserts a copy of the selected step right after it and selects the copy.</summary>
    public bool Duplicate()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        StepPath at = Sibling(selected.Path, 1);
        return Do([new Op(true, at, StepTree.Get(Steps, selected.Path))], selected with { Path = at });
    }

    /// <summary>Moves the selected step one row up: past an action, into the block above, or out of its block.</summary>
    public bool MoveUp()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        StepPath path = selected.Path;
        int index = path.Indices[^1];
        StepPath target;
        if (index > 0)
        {
            StepPath previous = Sibling(path, -1);
            target = StepTree.Get(Steps, previous) is BlockStep block ? previous.Child(block.Steps.Count) : previous;
        }
        else if (path.Indices.Length > 1)
        {
            target = Parent(path);
        }
        else
        {
            return false;
        }

        return Move(selected, target);
    }

    /// <summary>Moves the selected step one row down: past an action, into the block below, or out of its block.</summary>
    public bool MoveDown()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        StepPath path = selected.Path;
        int index = path.Indices[^1];
        StepList level = path.Indices.Length == 1 ? Steps : ((BlockStep)StepTree.Get(Steps, Parent(path))).Steps;

        // Targets are where the step lands once it has been removed from its place.
        StepPath target;
        if (index < level.Count - 1)
        {
            target = level[index + 1] is BlockStep ? path.Child(0) : Sibling(path, 1);
        }
        else if (path.Indices.Length > 1)
        {
            target = Sibling(Parent(path), 1);
        }
        else
        {
            return false;
        }

        return Move(selected, target);
    }

    /// <summary>
    /// Puts <paramref name="step"/> in place of the selected step as one undo entry. A block keeps its steps:
    /// pass <c>block with { … }</c>, since a block's contents change through the list, not the settings panel.
    /// </summary>
    /// <returns><c>false</c> if nothing or a block end is selected, or the step is the same as before.</returns>
    /// <exception cref="ArgumentException">The step turns a block into an action or back, or changes a block's steps.</exception>
    public bool Replace(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (_selection is not { IsBlockEnd: false } selected)
        {
            return false;
        }

        MacroStep old = StepTree.Get(Steps, selected.Path);
        bool sameShape = (old, step) switch
        {
            (BlockStep a, BlockStep b) => a.Steps.Equals(b.Steps),
            (BlockStep, _) or (_, BlockStep) => false,
            _ => true,
        };

        if (!sameShape)
        {
            throw new ArgumentException("A step can only be replaced by an action, or by a block with the same steps.", nameof(step));
        }

        return !old.Equals(step)
            && Do([new Op(false, selected.Path, old), new Op(true, selected.Path, step)], selected);
    }

    public bool Undo()
    {
        if (_undo.Last is not { } last)
        {
            return false;
        }

        _undo.RemoveLast();
        Entry entry = last.Value;
        Apply(entry.Ops.Reverse().Select(op => op with { Insert = !op.Insert }));
        SetSelection(entry.Before);
        _redo.Push(entry);
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out Entry? entry))
        {
            return false;
        }

        Apply(entry.Ops);
        SetSelection(entry.After);
        Push(entry);
        return true;
    }

    private bool Move(Selection selected, StepPath target)
    {
        MacroStep step = StepTree.Get(Steps, selected.Path);
        return StepTree.Fits(step, target.Indices.Length)
            && Do([new Op(false, selected.Path, step), new Op(true, target, step)], selected with { Path = target });
    }

    private bool Do(Op[] ops, Selection? after)
    {
        var entry = new Entry(ops, _selection, after);
        Apply(ops);
        SetSelection(after);
        _redo.Clear();
        Push(entry);
        return true;
    }

    private void Push(Entry entry)
    {
        _undo.AddLast(entry);
        if (_undo.Count > UndoLimit)
        {
            _undo.RemoveFirst();
        }
    }

    private void Apply(IEnumerable<Op> ops)
    {
        foreach (Op op in ops)
        {
            Steps = op.Insert ? StepTree.Insert(Steps, op.At, op.Step) : StepTree.Remove(Steps, op.At);
        }

        Rows = StepRows.Build(Steps);
    }

    private void SetSelection(Selection? selection)
    {
        _selection = selection;
        Selected = -1;
        if (selection is not { } s)
        {
            return;
        }

        for (int i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].IsBlockEnd == s.IsBlockEnd && Rows[i].Path == s.Path)
            {
                Selected = i;
                return;
            }
        }
    }

    private static StepPath Sibling(StepPath path, int offset) =>
        new(path.Indices.SetItem(path.Indices.Length - 1, path.Indices[^1] + offset));

    private static StepPath Parent(StepPath path) => new(path.Indices.RemoveAt(path.Indices.Length - 1));

    private readonly record struct Selection(StepPath Path, bool IsBlockEnd);

    /// <summary>Inserts <see cref="Step"/> at <see cref="At"/>, or removes it from there.</summary>
    private sealed record Op(bool Insert, StepPath At, MacroStep Step);

    private sealed record Entry(Op[] Ops, Selection? Before, Selection? After);
}
