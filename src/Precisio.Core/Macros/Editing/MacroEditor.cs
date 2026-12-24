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

    /// <summary>
    /// Moves of the runs that are open, by instance. Runs of moves are folded unless one of their moves is here, so
    /// a recording shows folded, and a run that an edit splits or joins stays open if any part of it was.
    /// </summary>
    private readonly HashSet<MoveStep> _openMoves = new(ReferenceEqualityComparer.Instance);
    private Selection? _selection;
    private IReadOnlyList<StepRow>? _rows;

    public MacroEditor(StepList steps)
    {
        Steps = steps ?? throw new ArgumentNullException(nameof(steps));
        SetSelection(Rows.Count > 0 ? RowSelection(0) : null);
    }

    public StepList Steps { get; private set; }

    /// <summary>The rows to draw, built again when first read after a change or <see cref="ReleaseRows"/>.</summary>
    public IReadOnlyList<StepRow> Rows => _rows ??= BuildRows();

    /// <summary>The active row: the one selected or extended to last. -1 when nothing is selected.</summary>
    public int Selected { get; private set; }

    /// <summary>The first selected row, or -1.</summary>
    public int SelectionStart { get; private set; }

    /// <summary>The last selected row, a block-end row when the run ends with a block; or -1.</summary>
    public int SelectionEnd { get; private set; }

    /// <summary>How many steps the selection holds at its level; a block counts once.</summary>
    public int SelectedCount => _selection?.Count ?? 0;

    /// <summary>Whether the selection spans several rows; a folded run of moves is one row however many steps it holds.</summary>
    public bool IsSeveral => SelectedCount > 1
        && !(Selected >= 0 && Rows[Selected] is { IsFolded: true, Run: { } run } && run.Length == SelectedCount);

    /// <summary>Whether one block is selected, so <see cref="Unwrap"/> can put its steps in its place.</summary>
    public bool CanUnwrap => _selection is { Count: 1 } s && StepTree.Get(Steps, s.At(s.First)) is BlockStep;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Selects one row; a block-end row stands for its block.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is not a row.</exception>
    public void Select(int row)
    {
        CheckRow(row);
        SetSelection(RowSelection(row));
    }

    /// <summary>Selects nothing. Commands on steps then do nothing, and new steps go to the end.</summary>
    public void ClearSelection() => SetSelection(null);

    /// <summary>
    /// Lets go of <see cref="Rows"/> while nobody draws them: the rows of a long recording take megabytes. The
    /// selection and the folds stay, so the rows come back the same.
    /// </summary>
    public void ReleaseRows() => _rows = null;

    /// <summary>The steps a row stands for: one step, or every step of a folded run of moves.</summary>
    private Selection RowSelection(int row)
    {
        StepRow r = Rows[row];
        Selection one = Selection.One(r.Path, r.IsBlockEnd);
        return r is { IsFolded: true, Run: { } run } ? one with { Active = one.Anchor + run.Length - 1 } : one;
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

        // A folded run of moves comes whole: reach for its far end.
        if (path.Indices.Length == depth + 1 && Rows[row] is { IsFolded: true, Run: { } run }
            && FoldedRun(selected.Parent, selected.Anchor) != (active, active + run.Length - 1))
        {
            active = active > selected.Anchor ? active + run.Length - 1 : active;
        }

        SetSelection(WithActive(selected, active) with { IsBlockEnd = end });
    }

    /// <summary>Moves the active end of the selection one row at its level (Shift+↑↓); a folded run is one row.</summary>
    /// <returns><c>false</c> if there is no step there.</returns>
    public bool Extend(int delta)
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        (int first, int last) = FoldedRun(selected.Parent, selected.Active) ?? (selected.Active, selected.Active);
        int active = delta < 0 ? first + delta : last + delta;
        if (active < 0 || active >= Level(Steps, selected.Parent).Count)
        {
            return false;
        }

        if (FoldedRun(selected.Parent, active) is { } run)
        {
            active = delta < 0 ? run.First : run.Last;
        }

        SetSelection(WithActive(selected, active) with { IsBlockEnd = false });
        return true;
    }

    /// <summary>
    /// The selection from its anchor to <paramref name="active"/>. An anchor in a folded run moves to the run's far
    /// end, so the run stays whole; the same run at both ends selects just that run.
    /// </summary>
    private Selection WithActive(Selection selected, int active)
    {
        if (FoldedRun(selected.Parent, selected.Anchor) is not { } run)
        {
            return selected with { Active = active };
        }

        return active < run.First ? selected with { Anchor = run.Last, Active = active }
            : active > run.Last ? selected with { Anchor = run.First, Active = active }
            : selected with { Anchor = run.First, Active = run.Last };
    }

    /// <summary>
    /// Inserts <paramref name="step"/> after the selection at its level; as the first step of a selected block
    /// header; at the end when nothing is selected. Selects the new step.
    /// </summary>
    /// <returns><c>false</c> if the step would nest blocks deeper than <see cref="Macro.MaxDepth"/>.</returns>
    public bool Add(MacroStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return AddRange([step]);
    }

    /// <summary>
    /// Inserts <paramref name="steps"/> where <see cref="Add"/> would put one step, as one undo entry, and selects
    /// them all (Rekam di sini).
    /// </summary>
    /// <returns><c>false</c> if there are no steps, or they would nest blocks deeper than <see cref="Macro.MaxDepth"/>.</returns>
    public bool AddRange(IReadOnlyList<MacroStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        StepPath at = _selection switch
        {
            null => new StepPath([Steps.Count]),
            { Count: 1, IsBlockEnd: false } s when StepTree.Get(Steps, s.At(s.First)) is BlockStep => s.At(s.First).Child(0),
            { } s => s.At(s.Last + 1),
        };

        if (steps.Count == 0 || !steps.All(step => StepTree.Fits(step, at.Indices.Length)))
        {
            return false;
        }

        int first = at.Indices[^1];
        return Do([new Op(true, at, [.. steps])], new Selection(Parent(at), first, first + steps.Count - 1, false));
    }

    /// <summary>Removes the selected steps; a block goes with all its steps.</summary>
    public bool Delete()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        Op[] ops = [Removes(selected)];
        return Do(ops, AfterRemoving(selected, ops));
    }

    /// <summary>Inserts a copy of the selected steps right after them and selects the copies.</summary>
    public bool Duplicate()
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        return Do([new Op(true, selected.At(selected.Last + 1), SelectedSteps(selected))],
            selected.MovedTo(selected.Parent, selected.Last + 1));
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

        return Do([new Op(false, path, [old]), new Op(true, path, [step])], selected);
    }

    /// <summary>
    /// Folds or unfolds the block on the active row, or the run of moves the active step belongs to; a folded run is
    /// selected whole. Only the view changes: no undo entry, no edit.
    /// </summary>
    /// <returns><c>false</c> if the active row is neither a block nor in a run, or it is already that way.</returns>
    public bool SetFolded(bool folded)
    {
        if (_selection is not { } selected)
        {
            return false;
        }

        if (StepTree.Get(Steps, selected.At(selected.Active)) is not BlockStep block)
        {
            StepList level = Level(Steps, selected.Parent);
            if (StepRows.RunAt(level, selected.Active) is not { } run || IsOpen(level, run) != folded)
            {
                return false;
            }

            foreach (MoveStep move in Moves(level, run))
            {
                if (folded)
                {
                    _openMoves.Remove(move);
                }
                else
                {
                    _openMoves.Add(move);
                }
            }

            _rows = null;
            SetSelection(folded ? new Selection(selected.Parent, run.First, run.Last, false) : selected);
            return true;
        }

        if (_folded.Contains(block) == folded)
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

        _rows = null;
        SetSelection(selected with { IsBlockEnd = false });
        return true;
    }

    /// <summary>Puts the selected steps in a new block (Kelompokkan) and selects the block.</summary>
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
        BlockStep wrapper = block(new StepList(SelectedSteps(selected)));
        return StepTree.Fits(wrapper, at.Indices.Length)
            && Do([Removes(selected), new Op(true, at, [wrapper])], Selection.One(at, false));
    }

    /// <summary>Puts the steps of the selected block in its place (Buka kelompok) and selects them.</summary>
    /// <returns><c>false</c> unless one block is selected.</returns>
    public bool Unwrap()
    {
        if (!CanUnwrap || _selection is not { } selected)
        {
            return false;
        }

        StepPath at = selected.At(selected.First);
        var block = (BlockStep)StepTree.Get(Steps, at);
        Op[] ops = [new Op(false, at, [block]), new Op(true, at, [.. block.Steps])];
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
        MacroStep[] steps = SelectedSteps(selected);
        int length = parent.Indices.Length + 1;
        return steps.All(step => StepTree.Fits(step, length))
            && Do([Removes(selected), new Op(true, parent.Child(index), steps)], selected.MovedTo(parent, index));
    }

    private MacroStep[] SelectedSteps(Selection selected) =>
        [.. Level(Steps, selected.Parent).Skip(selected.First).Take(selected.Count)];

    private Op Removes(Selection selected) => new(false, selected.At(selected.First), SelectedSteps(selected));

    /// <summary>What to select once the selection is gone: the step in its place, the one before, or the parent block.</summary>
    private Selection? AfterRemoving(Selection selected, Op[] ops)
    {
        StepList after = Steps;
        foreach (Op op in ops)
        {
            after = op.ApplyTo(after);
        }

        // A folded run that slides into the place is selected whole, as its row would be; opening it would surprise.
        StepList level = Level(after, selected.Parent);
        int count = level.Count;
        if (selected.First < count && StepRows.RunAt(level, selected.First) is { } run && run.First == selected.First
            && !IsOpen(level, run))
        {
            return new Selection(selected.Parent, run.First, run.Last, false);
        }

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
            Steps = op.ApplyTo(Steps);
        }

        _rows = null;
    }

    private IReadOnlyList<StepRow> BuildRows() => StepRows.Build(Steps,
        _folded.Count == 0 ? null : _folded.Contains,
        _openMoves.Count == 0 ? null : _openMoves.Contains);

    private void SetSelection(Selection? selection)
    {
        _selection = selection;
        Selected = SelectionStart = SelectionEnd = -1;
        if (selection is not { } s)
        {
            return;
        }

        Reveal(s.Parent);
        OpenCutRuns(s);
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

            if ((row.Path == last && (row.IsBlockEnd || row.IsFolded || row.Step is not BlockStep)) || HidesStep(row, last))
            {
                SelectionEnd = i;
            }

            if ((row.Path == active && row.IsBlockEnd == (s.IsBlockEnd && s.Count == 1)) || HidesStep(row, active))
            {
                Selected = i;
            }
        }
    }

    /// <summary>
    /// The row that shows <paramref name="path"/>: its own, the folded run that holds it, or the nearest folded block
    /// around it. -1 if there is none.
    /// </summary>
    public int RowOf(StepPath path)
    {
        for (int length = path.Indices.Length; length >= 1; length--)
        {
            var prefix = new StepPath(path.Indices[..length]);
            for (int i = 0; i < Rows.Count; i++)
            {
                if ((!Rows[i].IsBlockEnd && Rows[i].Path == prefix) || HidesStep(Rows[i], prefix))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>Whether <paramref name="row"/> is a folded run that holds <paramref name="path"/> after its first step.</summary>
    private static bool HidesStep(StepRow row, StepPath path)
    {
        if (row is not { IsFolded: true, Run: { } run } || row.Path.Indices.Length != path.Indices.Length)
        {
            return false;
        }

        int depth = path.Indices.Length - 1;
        int offset = path.Indices[depth] - row.Path.Indices[depth];
        return offset > 0 && offset < run.Length && row.Path.Indices.Take(depth).SequenceEqual(path.Indices.Take(depth));
    }

    /// <summary>
    /// Opens a folded run that the selection takes only part of, so each selected step has a row of its own: an
    /// edit that joins steps to a run leaves just the new ones selected.
    /// </summary>
    private void OpenCutRuns(Selection s)
    {
        StepList level = Level(Steps, s.Parent);
        bool changed = false;
        foreach (int end in new[] { s.First, s.Last })
        {
            if (StepRows.RunAt(level, end) is { } run && (run.First < s.First || run.Last > s.Last) && !IsOpen(level, run))
            {
                foreach (MoveStep move in Moves(level, run))
                {
                    _openMoves.Add(move);
                }

                changed = true;
            }
        }

        if (changed)
        {
            _rows = null;
        }
    }

    /// <summary>The run of moves holding <paramref name="index"/> at that level, if it is folded.</summary>
    private (int First, int Last)? FoldedRun(StepPath parent, int index)
    {
        StepList level = Level(Steps, parent);
        return StepRows.RunAt(level, index) is { } run && !IsOpen(level, run) ? run : null;
    }

    private bool IsOpen(StepList level, (int First, int Last) run) =>
        _openMoves.Count > 0 && Moves(level, run).Any(_openMoves.Contains);

    private static IEnumerable<MoveStep> Moves(StepList level, (int First, int Last) run) =>
        level.Skip(run.First).Take(run.Last - run.First + 1).OfType<MoveStep>();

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
            _rows = null;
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

    /// <summary>
    /// Inserts <see cref="Steps"/> in order with the first at <see cref="At"/>, or removes them from there. One
    /// operation copies the list once, so a recording of thousands of steps goes in or out at once.
    /// </summary>
    private sealed record Op(bool Insert, StepPath At, MacroStep[] Steps)
    {
        public StepList ApplyTo(StepList steps) =>
            Insert ? StepTree.InsertRange(steps, At, Steps) : StepTree.RemoveRange(steps, At, Steps.Length);
    }

    private sealed record Entry(Op[] Ops, Selection? Before, Selection? After);
}
