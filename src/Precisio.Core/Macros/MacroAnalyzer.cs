using Precisio.Core.Input;

namespace Precisio.Core.Macros;

public enum MacroIssueKind
{
    /// <summary>A block nested deeper than <see cref="Macro.MaxDepth"/>. Reported at that block.</summary>
    TooDeep,

    /// <summary>A block with no steps.</summary>
    EmptyBlock,

    /// <summary>A key or mouse button pressed down here is still down when the macro ends.</summary>
    InputStillHeld,

    /// <summary>The first step after a "repeat forever" in the same list: it never runs.</summary>
    UnreachableAfterForever,

    /// <summary>A "repeat forever" whose steps take no time, so it would flood input as fast as the CPU allows.</summary>
    ZeroDurationLoop,
}

public sealed record MacroIssue(MacroIssueKind Kind, StepPath Path);

/// <summary>Checks a macro for mistakes worth a warning before it plays, and measures how long it takes.</summary>
public static class MacroAnalyzer
{
    /// <summary>
    /// Like <see cref="Analyze(Macro)"/>, and also flags a macro that takes no time when <paramref name="repeat"/>
    /// plays it endlessly or for a duration: it would flood input as fast as the CPU allows.
    /// </summary>
    public static IReadOnlyList<MacroIssue> Analyze(Macro macro, PlaybackRepeat repeat)
    {
        IReadOnlyList<MacroIssue> issues = Analyze(macro);
        bool endless = repeat is PlaybackRepeat.Forever or PlaybackRepeat.For;
        if (!endless || macro.Steps.Count == 0 || TotalDurationUs(macro.Steps) != 0)
        {
            return issues;
        }

        return [new MacroIssue(MacroIssueKind.ZeroDurationLoop, new StepPath([])), .. issues];
    }

    public static IReadOnlyList<MacroIssue> Analyze(Macro macro)
    {
        var issues = new List<MacroIssue>();
        var held = new Dictionary<HeldInput, StepPath>();
        Walk(macro.Steps, new StepPath([]), depth: 0, issues, held);

        issues.AddRange(held.Values.Select(path => new MacroIssue(MacroIssueKind.InputStillHeld, path)));
        issues.Sort((a, b) => ComparePaths(a.Path, b.Path));
        return issues;
    }

    /// <summary>How long <paramref name="steps"/> take at 1x, in microseconds.</summary>
    /// <returns><c>null</c> if they contain a "repeat forever"; <see cref="long.MaxValue"/> if the sum does not fit.</returns>
    public static long? TotalDurationUs(StepList steps)
    {
        long total = 0;
        foreach (MacroStep step in steps)
        {
            long? duration = step switch
            {
                WaitStep wait => wait.DurationUs,
                HoldForStep hold => hold.DurationUs,
                RepeatStep { Count: null } => null,
                RepeatStep repeat => Multiply(TotalDurationUs(repeat.Steps), repeat.Count.Value),
                HoldWhileStep hold => TotalDurationUs(hold.Steps),
                _ => 0,
            };

            if (duration is not { } value)
            {
                return null;
            }

            total = Add(total, value);
        }

        return total;
    }

    // One walk per block body is enough for held inputs: a sequence of "press down" and "release" changes the
    // held set to the same result however many times it repeats, because only the last change to each input counts.
    private static void Walk(StepList steps, StepPath parent, int depth, List<MacroIssue> issues, Dictionary<HeldInput, StepPath> held)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            StepPath path = parent.Child(i);
            MacroStep step = steps[i];

            switch (step)
            {
                case KeyStep { Action: KeyAction.Down } key:
                    foreach (Key k in key.Keys.Keys)
                    {
                        held[HeldInput.Of(k)] = path;
                    }

                    break;

                case KeyStep { Action: KeyAction.Up } key:
                    foreach (Key k in key.Keys.Keys)
                    {
                        held.Remove(HeldInput.Of(k));
                    }

                    break;

                case MouseButtonStep { Action: ButtonAction.Down } button:
                    held[HeldInput.Of(button.Button)] = path;
                    break;

                case MouseButtonStep { Action: ButtonAction.Up } button:
                    held.Remove(HeldInput.Of(button.Button));
                    break;

                case HoldForStep hold:
                    Release(hold.Target, held);
                    break;

                case BlockStep block:
                    if (depth + 1 > Macro.MaxDepth)
                    {
                        issues.Add(new MacroIssue(MacroIssueKind.TooDeep, path));
                        break;
                    }

                    if (block.Steps.Count == 0)
                    {
                        issues.Add(new MacroIssue(MacroIssueKind.EmptyBlock, path));
                    }

                    if (block is RepeatStep { Count: null } && block.Steps.Count > 0 && TotalDurationUs(block.Steps) == 0)
                    {
                        issues.Add(new MacroIssue(MacroIssueKind.ZeroDurationLoop, path));
                    }

                    Walk(block.Steps, path, depth + 1, issues, held);
                    if (block is HoldWhileStep holdWhile)
                    {
                        Release(holdWhile.Target, held);
                    }

                    break;
            }

            if (step is RepeatStep { Count: null } && i + 1 < steps.Count)
            {
                issues.Add(new MacroIssue(MacroIssueKind.UnreachableAfterForever, parent.Child(i + 1)));
                return;
            }
        }
    }

    private static void Release(HoldTarget target, Dictionary<HeldInput, StepPath> held)
    {
        switch (target)
        {
            case HeldKeys keys:
                foreach (Key key in keys.Keys.Keys)
                {
                    held.Remove(HeldInput.Of(key));
                }

                break;
            case HeldMouseButton button:
                held.Remove(HeldInput.Of(button.Button));
                break;
        }
    }

    private static int ComparePaths(StepPath a, StepPath b)
    {
        int shared = Math.Min(a.Indices.Length, b.Indices.Length);
        for (int i = 0; i < shared; i++)
        {
            int order = a.Indices[i].CompareTo(b.Indices[i]);
            if (order != 0)
            {
                return order;
            }
        }

        return a.Indices.Length.CompareTo(b.Indices.Length);
    }

    private static long? Multiply(long? value, int count) => value is not { } v
        ? null
        : v > long.MaxValue / count ? long.MaxValue : v * count;

    private static long Add(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;

    /// <summary>A key (by virtual key) or a mouse button, as something that can be held down.</summary>
    private readonly record struct HeldInput(bool IsMouse, int Code)
    {
        public static HeldInput Of(Key key) => new(false, key.VirtualKey);

        public static HeldInput Of(MouseButton button) => new(true, (int)button);
    }
}
