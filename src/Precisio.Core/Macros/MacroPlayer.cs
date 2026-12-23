using Precisio.Core.Input;
using Precisio.Core.Timing;

namespace Precisio.Core.Macros;

/// <summary>Plays a macro through <see cref="IMacroInput"/> on an absolute schedule.</summary>
/// <remarks>
/// The player keeps a virtual time <c>T</c> in microseconds that only waits and holds advance, also across repeats.
/// Every action fires at <c>anchor + T / speed</c>, never relative to the previous action, so neither rounding nor
/// time spent sending input accumulates. When the machine stalls for more than <see cref="CatchUpThreshold"/>,
/// late actions still all fire, in order, and the anchor moves by the delay so the spacing after a stall is kept
/// instead of being made up in a burst.
/// </remarks>
public sealed class MacroPlayer(IMacroInput input, IClock clock)
{
    public static readonly TimeSpan CatchUpThreshold = TimeSpan.FromMilliseconds(50);

    private readonly IMacroInput _input = input;
    private readonly IClock _clock = clock;

    private PlaybackPosition? _position;

    /// <summary>The step about to run or running; <c>null</c> when idle. Safe to read from any thread.</summary>
    public PlaybackPosition? Position => Volatile.Read(ref _position);

    /// <returns>The number of whole passes through the macro that finished.</returns>
    public async Task<int> RunAsync(Macro macro, PlaybackOptions options, CancellationToken cancellationToken)
    {
        if (macro.Steps.Count == 0)
        {
            return 0;
        }

        var run = new Run(this, options, cancellationToken);
        int completed = 0;
        bool failed = false;
        try
        {
            while (options.Repeat is not PlaybackRepeat.Times times || completed < times.Count)
            {
                run.Iteration = completed + 1;
                await run.PlayAsync(macro.Steps, new StepPath([])).ConfigureAwait(false);
                await run.WaitForVirtualTimeAsync().ConfigureAwait(false);

                // A key without its release would change what the next pass does, so every pass starts with none down.
                if (run.ReleaseAll() is { } passError)
                {
                    throw passError;
                }

                completed++;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (DeadlineReachedException)
        {
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            Volatile.Write(ref _position, null);

            // Never leave a key or button down, however playback ended. If releasing fails too, the error that
            // stopped playback is the one worth reporting.
            Exception? releaseError = run.ReleaseAll();
            if (releaseError is not null && !failed)
            {
                throw releaseError;
            }
        }

        return completed;
    }

    private sealed class Run(MacroPlayer player, PlaybackOptions options, CancellationToken cancellationToken)
    {
        private readonly IMacroInput _input = player._input;
        private readonly IClock _clock = player._clock;
        private readonly TimeSpan _start = player._clock.Now;
        private readonly TimeSpan? _deadline = options.Repeat is PlaybackRepeat.For limit ? limit.Duration : null;
        /// <summary>Keys and mouse buttons currently down because of this run, in the order they went down.</summary>
        private readonly List<HeldInput> _held = [];
        private TimeSpan _anchor = player._clock.Now;
        private long _virtualUs;

        public int Iteration { get; set; }

        public async Task PlayAsync(StepList steps, StepPath parent)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                MacroStep step = steps[i];
                StepPath path = parent.Child(i);
                switch (step)
                {
                    case WaitStep wait:
                        Advance(wait.DurationUs);
                        break;

                    case RepeatStep repeat:
                        for (int pass = 0; repeat.Count is not { } count || pass < count; pass++)
                        {
                            await PlayAsync(repeat.Steps, path).ConfigureAwait(false);

                            // Also makes a repeat of nothing but waits wait, and notice cancellation.
                            await WaitForVirtualTimeAsync().ConfigureAwait(false);
                        }

                        break;

                    case HoldWhileStep hold:
                        await ReachVirtualTimeAsync(path).ConfigureAwait(false);
                        Press(hold.Target);
                        await PlayAsync(hold.Steps, path).ConfigureAwait(false);
                        await ReachVirtualTimeAsync(path).ConfigureAwait(false);
                        Release(hold.Target);
                        break;

                    case HoldForStep hold:
                        await ReachVirtualTimeAsync(path).ConfigureAwait(false);
                        Press(hold.Target);
                        Advance(hold.DurationUs);
                        await ReachVirtualTimeAsync(path).ConfigureAwait(false);
                        Release(hold.Target);
                        break;

                    default:
                        await ReachVirtualTimeAsync(path).ConfigureAwait(false);
                        Fire(step);
                        break;
                }
            }
        }

        /// <summary>Releases everything still held, newest first.</summary>
        /// <returns>The first error, after trying every release.</returns>
        public Exception? ReleaseAll()
        {
            Exception? first = null;
            while (_held.Count > 0)
            {
                HeldInput last = _held[^1];
                try
                {
                    if (last.Button is { } button)
                    {
                        _held.RemoveAt(_held.Count - 1);
                        _input.MouseUp(button, null);
                    }
                    else
                    {
                        // A run of keys goes up in one call, newest first.
                        int from = _held.Count;
                        while (from > 0 && _held[from - 1].Key is not null)
                        {
                            from--;
                        }

                        Key[] keys = _held.Skip(from).Reverse().Select(h => h.Key!.Value).ToArray();
                        _held.RemoveRange(from, _held.Count - from);
                        _input.KeysUp(keys);
                    }
                }
                catch (Exception error)
                {
                    first ??= error;
                }
            }

            return first;
        }

        /// <summary>Waits until the current virtual time without firing anything, e.g. at the end of a pass.</summary>
        public async Task WaitForVirtualTimeAsync()
        {
            TimeSpan target = Target();
            await CheckDeadlineAsync(target).ConfigureAwait(false);
            await _clock.WaitUntilAsync(target, cancellationToken).ConfigureAwait(false);
        }

        private async Task ReachVirtualTimeAsync(StepPath path)
        {
            TimeSpan target = Target();
            await CheckDeadlineAsync(target).ConfigureAwait(false);
            Volatile.Write(ref player._position, new PlaybackPosition(Iteration, path));
            await _clock.WaitUntilAsync(target, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            TimeSpan late = _clock.Now - target;
            if (late > CatchUpThreshold)
            {
                _anchor += late;
            }
        }

        private void Fire(MacroStep step)
        {
            switch (step)
            {
                case ClickStep click:
                    _input.Click(click.Button, click.Count, click.At);
                    break;
                case MouseButtonStep { Action: ButtonAction.Down } button:
                    MouseDown(button.Button, button.At);
                    break;
                case MouseButtonStep button:
                    MouseUp(button.Button, button.At);
                    break;
                case ScrollStep scroll:
                    _input.Scroll(scroll.Direction, scroll.Ticks, scroll.At);
                    break;
                case MoveStep move:
                    _input.MoveTo(move.To);
                    break;
                case KeyStep { Action: KeyAction.Press } key:
                    _input.PressKeys(key.Keys);
                    break;
                case KeyStep { Action: KeyAction.Down } key:
                    KeysDown(key.Keys);
                    break;
                case KeyStep key:
                    KeysUp(key.Keys);
                    break;
                case TypeTextStep text:
                    _input.TypeText(text.Text);
                    break;
                default:
                    throw new NotSupportedException(step.GetType().Name);
            }
        }

        private void Press(HoldTarget target)
        {
            switch (target)
            {
                case HeldKeys keys:
                    KeysDown(keys.Keys);
                    break;
                case HeldMouseButton mouse:
                    MouseDown(mouse.Button, mouse.At);
                    break;
            }
        }

        /// <summary>Lets go of a hold target where the cursor is now: the steps inside may have moved it.</summary>
        private void Release(HoldTarget target)
        {
            switch (target)
            {
                case HeldKeys keys:
                    KeysUp(keys.Keys);
                    break;
                case HeldMouseButton mouse:
                    MouseUp(mouse.Button, null);
                    break;
            }
        }

        // Inputs count as held before the call that presses them: if Windows fails part-way, releasing a key that
        // never went down is harmless, while leaving one down is not. They stop counting only once released.
        private void KeysDown(KeyChord chord)
        {
            foreach (Key key in chord.Keys)
            {
                Hold(HeldInput.Of(key));
            }

            _input.KeysDown(chord.Keys);
        }

        private void KeysUp(KeyChord chord)
        {
            _input.KeysUp(chord.Keys.Reverse().ToArray());
            foreach (Key key in chord.Keys)
            {
                _held.Remove(HeldInput.Of(key));
            }
        }

        private void MouseDown(MouseButton button, ScreenPoint? at)
        {
            Hold(HeldInput.Of(button));
            _input.MouseDown(button, at);
        }

        private void MouseUp(MouseButton button, ScreenPoint? at)
        {
            _input.MouseUp(button, at);
            _held.Remove(HeldInput.Of(button));
        }

        private void Hold(HeldInput input)
        {
            if (!_held.Contains(input))
            {
                _held.Add(input);
            }
        }

        /// <summary>Clock time for the current virtual time; clamped far in the future instead of overflowing.</summary>
        private TimeSpan Target()
        {
            double offset = Math.Round(_virtualUs * 10.0 / options.Speed);
            double room = TimeSpan.MaxValue.Ticks / 2 - _anchor.Ticks;
            return _anchor + TimeSpan.FromTicks(offset >= room ? (long)room : (long)offset);
        }

        private void Advance(long durationUs) =>
            _virtualUs = _virtualUs > long.MaxValue - durationUs ? long.MaxValue : _virtualUs + durationUs;

        /// <summary>
        /// With "play for", nothing fires at or after the deadline. When the next target lies beyond it, playback
        /// waits for the deadline itself and then stops, so a hold in progress lasts until the deadline. Real time
        /// counts too: a loop that takes no virtual time still stops when the deadline passes.
        /// </summary>
        private async Task CheckDeadlineAsync(TimeSpan target)
        {
            if (_deadline is not { } deadline)
            {
                return;
            }

            if (target - _start >= deadline || _clock.Now - _start >= deadline)
            {
                await _clock.WaitUntilAsync(_start + deadline, cancellationToken).ConfigureAwait(false);
                throw new DeadlineReachedException();
            }
        }
    }

    private sealed class DeadlineReachedException : Exception;

    /// <summary>Either a key or a mouse button.</summary>
    private readonly record struct HeldInput(Key? Key, MouseButton? Button)
    {
        public static HeldInput Of(Key key) => new(key, null);

        public static HeldInput Of(MouseButton button) => new(null, button);
    }
}
