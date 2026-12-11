namespace Precisio.Core.Macros.Editing;

/// <summary>
/// The editor's model: the steps, the rows it draws, the selection, and the editing commands with undo and redo.
/// </summary>
/// <remarks>
/// <para>
/// The selection is one step, or a run of consecutive steps at one level (Shift+klik, Shift+↑↓). A selected block
/// takes its rows down to its block-end row. Every command but <see cref="Replace"/> acts on the whole run.
/// </para>
/// <para>
/// Every command is a short list of inserts and removes. Undo replays that list backwards with each operation
/// swapped, so history costs a few steps per edit rather than a copy of the macro.
/// </para>
/// </remarks>
public sealed class MacroEditor
{
    public const int UndoLimit = 1000;

    private readonly LinkedList<Entry> _undo = new();
    private readonly Stack<Entry> _redo = new();

    /// <summary>
    /// Folded blocks, by instance: a block that an edit rebuilds is a new instance and shows again, while a block
    /// that is only moved, duplicated or wrapped keeps its instance and stays folded.
    /// </summary>
    private readonly HashSet<BlockStep> _folded = new(ReferenceEqualityComparer.Instance);
    private Selection? _selection;

    public MacroEditor(StepList steps)
    {
        Steps = steps ?? throw new ArgumentNullException(nameof(steps));
        Rows = BuildRows();
        SetSelection(Rows.Count > 0 ? Selection.One(Rows[0].Path, false) : null);
    }

    public StepList Steps { get; private set; }

    /// <summary>The rows to draw, rebuilt after every change.</summary>
    public IReadOnlyList<StepRow> Rows { get; private set; }

    /// <summary>The active row: the one selected or extended to last. -1 only when there are no rows.</summary>
    public int Selected { get; private set; }

    /// <summary>The first selected row, or -1.</summary>
    public int SelectionStart { get; private set; }

    /// <summary>The last selected row, a block-end row when the run ends with a block; or -1.</summary>
    public int SelectionEnd { get; private set; }

    /// <summary>How many steps the selection holds at its level; a block counts once.</summary>
    public int SelectedCount => _selection?.Count ?? 0;

    /// <summary>Whether one block is selected, so <see cref="Unwrap"/> can put its steps in its place.</summary>
    public bool CanUnwrap => _selection is { Count: 1 } s && StepTree.Get(Steps, s.At(s.First)) is BlockStep;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Selects one row; a block-end row stands for its block.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is not a row.</exception>
    public void Select(int row)
    {
        CheckRow(row);
        SetSelection(Selection.One(Rows[row].Path, Rows[row].IsBlockEnd));
    }

    /// <summary>
    /// Selects the steps from the anchor to <paramref name="row"/> (Shift+klik). A row inside a block at the anchor's
    /// level brings the whole block; a row outside the anchor's level is selected alone.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is not a row.</exception>
    public void ExtendTo(int row)
    {
        CheckRow(row);
        StepPath path = Rows[row].Path;
        if (_selection is not { } selected || !IsUnder(path, selected.Parent))
        {
            Select(row);
            return;
        }

        int depth = selected.Parent.Indices.Length;
        int active = path.Indices[depth];
        bool end = active == selected.Anchor && path.Indices.Length == depth + 1 && Rows[row].IsBlockEnd;
        SetSelection(selected with { Active = active, IsBlockEnd = end });
    }

    /// <summary>Moves the active end of the selection one step at its level (Shift+↑↓).</summary>
    /// <returns><c>false</c> if there is no step there.</returns>
    public bool Extend(int delta)
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        int active = selected.Active + delta;
        if (active < 0 || active >= Level(Steps, selected.Parent).Count)
        {
            return false;
        }

        SetSelection(selected with { Active = active, IsBlockEnd = false });
        return true;
    }

    /// <summary>
    /// Inserts <paramref name="step"/> after the selection at its level; as the first step of a selected block
    /// header; at the end when nothing is selected. Selects the new step.
    /// </summary>
    /// <returns><c>false</c> if the step would nest blocks deeper than <see cref="Macro.MaxDepth"/>.</returns>
    public bool Add(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        StepPath at = _selection switch
        {
            null => new StepPath([Steps.Count]),
            { Count: 1, IsBlockEnd: false } s when StepTree.Get(Steps, s.At(s.First)) is BlockStep => s.At(s.First).Child(0),
            { } s => s.At(s.Last + 1),
        };

        return StepTree.Fits(step, at.Indices.Length)
            && Do([new Op(true, at, step)], Selection.One(at, false));
    }

    /// <summary>Removes the selected steps; a block goes with all its steps.</summary>
    public bool Delete()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        Op[] ops = Removes(selected);
        return Do(ops, AfterRemoving(selected, ops));
    }

    /// <summary>Inserts a copy of the selected steps right after them and selects the copies.</summary>
    public bool Duplicate()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        Op[] ops = Enumerable.Range(0, selected.Count)
            .Select(k => new Op(true, selected.At(selected.Last + 1 + k), StepTree.Get(Steps, selected.At(selected.First + k))))
            .ToArray();
        return Do(ops, selected.MovedTo(selected.Parent, selected.Last + 1));
    }

    /// <summary>Moves the selection one row up: past an action, into the block above, or out of its block.</summary>
    public bool MoveUp()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        if (selected.First > 0)
        {
            StepPath previous = selected.At(selected.First - 1);
            return StepTree.Get(Steps, previous) is BlockStep block
                ? Move(selected, previous, block.Steps.Count)
                : Move(selected, selected.Parent, selected.First - 1);
        }

        return selected.Parent.Indices.Length > 0
            && Move(selected, Parent(selected.Parent), selected.Parent.Indices[^1]);
    }

    /// <summary>Moves the selection one row down: past an action, into the block below, or out of its block.</summary>
    public bool MoveDown()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        // Targets are where the steps land once they have been removed from their place.
        StepList level = Level(Steps, selected.Parent);
        if (selected.Last < level.Count - 1)
        {
            return level[selected.Last + 1] is BlockStep
                ? Move(selected, selected.At(selected.First), 0)
                : Move(selected, selected.Parent, selected.First + 1);
        }

        return selected.Parent.Indices.Length > 0
            && Move(selected, Parent(selected.Parent), selected.Parent.Indices[^1] + 1);
    }

    /// <summary>
    /// Moves the selection to the line above <paramref name="row"/> (seret): before that step at its level, as the
    /// last step of the block when the row is a block end, or at the very end for <c>Rows.Count</c>.
    /// </summary>
    /// <returns>
    /// <c>false</c> if nothing is selected, the line is inside the selection or right next to it (nothing would
    /// change), or the steps would nest deeper than <see cref="Macro.MaxDepth"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is not a row or <c>Rows.Count</c>.</exception>
    public bool MoveTo(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(row, Rows.Count);
        if (_selection is not { } selected)
        {
            return false;
        }

        (StepPath parent, int index) = row == Rows.Count ? (new StepPath([]), Steps.Count)
            : Rows[row].IsBlockEnd ? (Rows[row].Path, ((BlockStep)Rows[row].Step).Steps.Count)
            : (Parent(Rows[row].Path), Rows[row].Path.Indices[^1]);

        // Turn the line into where the steps go once they have been taken out of their place.
        if (parent == selected.Parent)
        {
            if (index >= selected.First && index <= selected.Last + 1)
            {
                return false;
            }

            if (index > selected.Last)
            {
                index -= selected.Count;
            }
        }
        else if (IsUnder(parent, selected.Parent))
        {
            int depth = selected.Parent.Indices.Length;
            int step = parent.Indices[depth];
            if (step >= selected.First && step <= selected.Last)
            {
                return false; // Into a selected block.
            }

            if (step > selected.Last)
            {
                parent = new StepPath(parent.Indices.SetItem(depth, step - selected.Count));
            }
        }

        return Move(selected, parent, index);
    }

    /// <summary>
    /// Puts <paramref name="step"/> in place of the selected step as one undo entry. A block keeps its steps:
    /// pass <c>block with { … }</c>, since a block's contents change through the list, not the settings panel.
    /// </summary>
    /// <returns>
    /// <c>false</c> if nothing, several steps or a block end is selected, or the step is the same as before.
    /// </returns>
    /// <exception cref="ArgumentException">The step turns a block into an action or back, or changes a block's steps.</exception>
    public bool Replace(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (_selection is not { Count: 1, IsBlockEnd: false } selected)
        {
            return false;
        }

        StepPath path = selected.At(selected.First);
        MacroStep old = StepTree.Get(Steps, path);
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

        if (old.Equals(step))
        {
            return false;
        }

        if (old is BlockStep oldBlock && _folded.Contains(oldBlock))
        {
            _folded.Add((BlockStep)step);
        }

        return Do([new Op(false, path, old), new Op(true, path, step)], selected);
    }

    /// <summary>Folds or unfolds the block on the active row. Only the view changes: no undo entry, no edit.</summary>
    /// <returns><c>false</c> if the active row is not a block, or the block is already that way.</returns>
    public bool SetFolded(bool folded)
    {
        if (_selection is not { } selected || StepTree.Get(Steps, selected.At(selected.Active)) is not BlockStep block
            || _folded.Contains(block) == folded)
        {
            return false;
        }

        if (folded)
        {
            _folded.Add(block);
        }
        else
        {
            _folded.Remove(block);
        }

        Rows = BuildRows();
        SetSelection(selected with { IsBlockEnd = false });
        return true;
    }

    /// <summary>Puts the selected steps in a new block (Bungkus) and selects the block.</summary>
    /// <param name="block">Makes the block around the given steps, e.g. Ulangi or Tahan sambil.</param>
    /// <returns><c>false</c> if nothing is selected or the block would nest deeper than <see cref="Macro.MaxDepth"/>.</returns>
    public bool Wrap(Func<StepList, BlockStep> block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (_selection is not { } selected)
        {
            return false;
        }

        StepPath at = selected.At(selected.First);
        BlockStep wrapper = block(new StepList(Enumerable.Range(selected.First, selected.Count)
            .Select(i => StepTree.Get(Steps, selected.At(i)))));
        return StepTree.Fits(wrapper, at.Indices.Length)
            && Do([.. Removes(selected), new Op(true, at, wrapper)], Selection.One(at, false));
    }

    /// <summary>Puts the steps of the selected block in its place (Buka bungkus) and selects them.</summary>
    /// <returns><c>false</c> unless one block is selected.</returns>
    public bool Unwrap()
    {
        if (!CanUnwrap || _selection is not { } selected)
        {
            return false;
        }

        StepPath at = selected.At(selected.First);
        var block = (BlockStep)StepTree.Get(Steps, at);
        Op[] ops = [new Op(false, at, block), .. block.Steps.Select((step, k) => new Op(true, selected.At(selected.First + k), step))];
        Selection? after = block.Steps.Count > 0
            ? new Selection(selected.Parent, selected.First, selected.First + block.Steps.Count - 1, false)
            : AfterRemoving(selected, ops);
        return Do(ops, after);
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

    /// <summary>Removes the selection and inserts it at <paramref name="index"/> of the block at <paramref name="parent"/>.</summary>
    /// <param name="index">The place in that list once the selection has been removed.</param>
    private bool Move(Selection selected, StepPath parent, int index)
    {
        MacroStep[] steps = Enumerable.Range(selected.First, selected.Count).Select(i => StepTree.Get(Steps, selected.At(i))).ToArray();
        int length = parent.Indices.Length + 1;
        return steps.All(step => StepTree.Fits(step, length))
            && Do([.. Removes(selected), .. steps.Select((step, k) => new Op(true, parent.Child(index + k), step))],
                selected.MovedTo(parent, index));
    }

    /// <summary>Removes the selected steps, last first, so each path is still right when it is applied.</summary>
    private Op[] Removes(Selection selected) => Enumerable.Range(selected.First, selected.Count).Reverse()
        .Select(i => new Op(false, selected.At(i), StepTree.Get(Steps, selected.At(i))))
        .ToArray();

    /// <summary>What to select once the selection is gone: the step in its place, the one before, or the parent block.</summary>
    private Selection? AfterRemoving(Selection selected, Op[] ops)
    {
        StepList after = Steps;
        foreach (Op op in ops)
        {
            after = op.Insert ? StepTree.Insert(after, op.At, op.Step) : StepTree.Remove(after, op.At);
        }

        int count = Level(after, selected.Parent).Count;
        return selected.First < count ? Selection.One(selected.At(selected.First), false)
            : selected.First > 0 ? Selection.One(selected.At(selected.First - 1), false)
            : selected.Parent.Indices.Length > 0 ? Selection.One(selected.Parent, false)
            : null;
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

        Rows = BuildRows();
    }

    private IReadOnlyList<StepRow> BuildRows() => StepRows.Build(Steps, _folded.Count == 0 ? null : _folded.Contains);

    private void SetSelection(Selection? selection)
    {
        _selection = selection;
        Selected = SelectionStart = SelectionEnd = -1;
        if (selection is not { } s)
        {
            return;
        }

        Reveal(s.Parent);
        StepPath first = s.At(s.First);
        StepPath last = s.At(s.Last);
        StepPath active = s.At(s.Active);
        for (int i = 0; i < Rows.Count; i++)
        {
            StepRow row = Rows[i];
            if (row.Path == first && !row.IsBlockEnd)
            {
                SelectionStart = i;
            }

            if (row.Path == last && (row.IsBlockEnd || row.IsFolded || row.Step is not BlockStep))
            {
                SelectionEnd = i;
            }

            if (row.Path == active && row.IsBlockEnd == (s.IsBlockEnd && s.Count == 1))
            {
                Selected = i;
            }
        }
    }

    /// <summary>Unfolds the blocks around <paramref name="parent"/>, so a step selected there has a row.</summary>
    private void Reveal(StepPath parent)
    {
        bool changed = false;
        for (int length = 1; length <= parent.Indices.Length; length++)
        {
            var block = (BlockStep)StepTree.Get(Steps, new StepPath(parent.Indices[..length]));
            changed |= _folded.Remove(block);
        }

        if (changed)
        {
            Rows = BuildRows();
        }
    }

    private void CheckRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
    }

    private static StepList Level(StepList steps, StepPath parent) =>
        parent.Indices.Length == 0 ? steps : ((BlockStep)StepTree.Get(steps, parent)).Steps;

    private static bool IsUnder(StepPath path, StepPath parent) =>
        path.Indices.Length > parent.Indices.Length && path.Indices.Take(parent.Indices.Length).SequenceEqual(parent.Indices);

    private static StepPath Parent(StepPath path) => new(path.Indices.RemoveAt(path.Indices.Length - 1));

    /// <summary>Steps <see cref="Anchor"/> to <see cref="Active"/> of the list in the block at <see cref="Parent"/>.</summary>
    /// <param name="IsBlockEnd">For a single selected block: its block-end row is the active row.</param>
    private readonly record struct Selection(StepPath Parent, int Anchor, int Active, bool IsBlockEnd)
    {
        public int First => Math.Min(Anchor, Active);

        public int Last => Math.Max(Anchor, Active);

        public int Count => Last - First + 1;

        public StepPath At(int index) => Parent.Child(index);

        /// <summary>The same selection, its first step moved to <paramref name="index"/> of <paramref name="parent"/>.</summary>
        public Selection MovedTo(StepPath parent, int index) =>
            new(parent, index + Anchor - First, index + Active - First, IsBlockEnd);

        public static Selection One(StepPath path, bool isBlockEnd) =>
            new(MacroEditor.Parent(path), path.Indices[^1], path.Indices[^1], isBlockEnd);
    }

    /// <summary>Inserts <see cref="Step"/> at <see cref="At"/>, or removes it from there.</summary>
    private sealed record Op(bool Insert, StepPath At, MacroStep Step);

    private sealed record Entry(Op[] Ops, Selection? Before, Selection? After);
}
