# Macro Core Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the macro model, analysis, player and `.precisio` file format in `Precisio.Core`. The block editor, the Macro tab and the recorder will later build on top of it.

**Architecture:**
- Macros are immutable records. Block steps hold a `StepList` that has structural equality.
- `MacroPlayer` walks the tree on a virtual clock measured in integer microseconds and fires each action at `anchor + T / speed` through a new `IMacroInput`.
- `MacroFile` maps the model to flat DTOs serialized with the `System.Text.Json` source generator (Native AOT).

**Tech Stack:** C# 12, .NET 8, xUnit, FluentAssertions 7.2.0, System.Text.Json source generation.

**Spec:** `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`

## Global Constraints

- `Precisio.Core` has no dependencies and no UI strings. Displayed text belongs to App and its `.resx`.
- Durations are `long` microseconds. Schedule from cumulative virtual time, never from the previous step.
- Never drop a button or key event, at any speed, even when late.
- Every input held by the player is released when playback ends for any reason.
- Repeat count 1–1,000,000. Block depth at most 8. Speed 0.25–100. "Hold for" duration at least 1 ms. Wait at least 0.
- `TreatWarningsAsErrors` is on. Core is `IsAotCompatible`: no reflection-based JSON.
- Timing tests use `FakeClock`, never `Thread.Sleep`.
- This folder is not a git repository, and CLAUDE.md says to commit only when asked. Wherever a task would commit, run `dotnet build` and `dotnet test` instead; both must be clean.

## Review Focus

1. **"Repeat forever" with nothing or only waits inside** must not spin without awaiting (Task 4 `Forever_block_of_only_waits_stops_at_the_deadline`). **"Repeat forever" with actions but no waits**, at any level (or the whole macro repeated forever with zero duration). It would flood input at full CPU. Expect a `ZeroDurationLoop` warning (Task 2).
2. **Cancelling during a long Wait or "hold for"** (minutes or hours). Expect playback to stop at once and every held input to be released (Task 4).
3. **Windows rejects input in the middle of a hold** (UIPI). Expect held inputs to be released and the `InputInjectionFailedException` to reach the caller (Task 4).
4. **Nested huge repeats**: 1,000,000 × 1,000,000 × Wait 1 h. Expect total duration to saturate instead of overflowing (Task 2).
5. **Corrupt, unknown or newer-version files.** Expect a `MacroFormatException` with a reason and path, never a crash or a half-loaded macro (Task 5).

---

### Task 1: Keys and key chords

**Files:**
- Modify: `src/Precisio.Core/Input/MouseAction.cs` (add `X1`, `X2` to the end of `MouseButton`)
- Create: `src/Precisio.Core/Input/Key.cs`
- Create: `src/Precisio.Core/Input/KeyChord.cs`
- Test: `tests/Precisio.Core.Tests/Input/KeyTests.cs`
- Test: `tests/Precisio.Core.Tests/Input/KeyChordTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct Key(ushort VirtualKey)`, with `string Name`, `bool IsModifier`, `bool IsExtended`, `static bool TryParse(string name, out Key key)`, and `override string ToString() => Name`.
  - `static class Keys`, with fields for keys used by tests and the App: `Ctrl`, `Shift`, `Alt`, `Win`, `Escape`, `F6`, `F8`, `F9`, `A`, `F`, `S`, `W`.
  - `sealed class KeyChord : IEquatable<KeyChord>`, with `static KeyChord Of(params Key[] keys)`, `IReadOnlyList<Key> Keys` (modifiers first), `override string ToString()` (`"Ctrl+S"`) and `static bool TryParse(string text, out KeyChord? chord)`.

**Key names** (parsing ignores case; `Name` returns the spelling below):

| Group | Names |
|---|---|
| Letters | `A`–`Z` |
| Digits | `0`–`9` |
| Function keys | `F1`–`F24` |
| Editing and navigation | `Enter`, `Esc`, `Tab`, `Space`, `Backspace`, `Delete`, `Insert`, `Home`, `End`, `PageUp`, `PageDown`, `Up`, `Down`, `Left`, `Right` |
| Locks and system | `CapsLock`, `NumLock`, `ScrollLock`, `PrintScreen`, `Pause`, `Menu` |
| Numpad | `NumPad0`–`NumPad9`, `Multiply`, `Add`, `Subtract`, `Decimal`, `Divide` |
| Punctuation (OEM) | `Semicolon` 0xBA, `Equals` 0xBB, `Comma` 0xBC, `Minus` 0xBD, `Period` 0xBE, `Slash` 0xBF, `Backquote` 0xC0, `LeftBracket` 0xDB, `Backslash` 0xDC, `RightBracket` 0xDD, `Quote` 0xDE |
| Generic modifiers | `Ctrl` 0x11, `Shift` 0x10, `Alt` 0x12, `Win` 0x5B |
| Sided modifiers (from the recorder) | `LeftShift` 0xA0, `RightShift` 0xA1, `LeftCtrl` 0xA2, `RightCtrl` 0xA3, `LeftAlt` 0xA4, `RightAlt` 0xA5, `RightWin` 0x5C |

- Any other virtual key is named `Vk` plus two uppercase hex digits (`Vk7E`), and that name parses back to the same key.
- `IsExtended` (needed later for `KEYEVENTF_EXTENDEDKEY`) is true for: Insert, Delete, Home, End, PageUp, PageDown, the arrows, NumLock, Divide, PrintScreen, RightCtrl, RightAlt, Win, RightWin, Menu.
- **Modifier order:** Ctrl-like first (Ctrl, LeftCtrl, RightCtrl), then Shift-like, then Alt-like, then Win-like. Non-modifiers keep their given order after the modifiers.
- **Chord limits:** 1–5 distinct keys. `Of` throws `ArgumentException` on an empty list, a duplicate key, or more than five keys.
- **`KeyChord.TryParse`** splits on `+`, trims, and rejects empty parts, unknown names and duplicates.

- [ ] **Step 1: Write failing tests**

```csharp
[Theory]
[InlineData("A", 0x41)] [InlineData("f", 0x46)] [InlineData("F6", 0x75)] [InlineData("Esc", 0x1B)]
[InlineData("NumPad5", 0x65)] [InlineData("Quote", 0xDE)] [InlineData("Vk7E", 0x7E)]
public void Names_parse_to_virtual_keys(string name, int vk) =>
    (Key.TryParse(name, out var key) ? key.VirtualKey : -1).Should().Be((ushort)vk);

[Fact] public void Every_virtual_key_round_trips_through_its_name() =>
    Enumerable.Range(1, 254).Should().OnlyContain(vk =>
        Key.TryParse(new Key((ushort)vk).Name, out var k) && k.VirtualKey == vk);

[Theory] [InlineData("")] [InlineData("Ctrl+")] [InlineData("Hyper")] [InlineData("Vk1")] [InlineData("VkZZ")]
public void Invalid_names_do_not_parse(string name) => Key.TryParse(name, out _).Should().BeFalse();

[Fact] public void Arrows_are_extended_letters_are_not()
{
    new Key(0x25).IsExtended.Should().BeTrue();
    Keys.A.IsExtended.Should().BeFalse();
}

// KeyChordTests
[Fact] public void Modifiers_come_first_in_fixed_order() =>
    KeyChord.Of(Keys.S, Keys.Alt, Keys.Ctrl).ToString().Should().Be("Ctrl+Alt+S");

[Fact] public void Parse_and_print_round_trip() =>
    (KeyChord.TryParse("shift + ctrl + f", out var c) ? c!.ToString() : null).Should().Be("Ctrl+Shift+F");

[Fact] public void Chords_compare_by_keys() =>
    KeyChord.Of(Keys.Ctrl, Keys.S).Should().Be(KeyChord.Of(Keys.S, Keys.Ctrl));

[Fact] public void Duplicate_or_empty_chords_are_rejected()
{
    FluentActions.Invoking(() => KeyChord.Of()).Should().Throw<ArgumentException>();
    FluentActions.Invoking(() => KeyChord.Of(Keys.A, Keys.A)).Should().Throw<ArgumentException>();
}
```

- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~Key"`. Expected: build fails because `Key` and `KeyChord` are not defined.
- [ ] **Step 3:** Implement `Key`, `Keys` and `KeyChord` as specified above. Use a single `static readonly` table (`string[256]`) plus a case-insensitive `Dictionary<string, ushort>`. Also add `X1` and `X2` to `MouseButton`.
- [ ] **Step 4:** Run `dotnet test`. Expected: all tests pass, including the 60 existing ones.

---

### Task 2: Step model and analysis

**Files:**
- Create: `src/Precisio.Core/Macros/MacroStep.cs` (all step records and `HoldTarget`)
- Create: `src/Precisio.Core/Macros/StepList.cs`
- Create: `src/Precisio.Core/Macros/Macro.cs`
- Create: `src/Precisio.Core/Macros/MacroAnalyzer.cs`
- Create: `tests/Precisio.Core.Tests/Macros/MacroBuilders.cs` (test helpers, used with `using static` by every macro test)
- Test: `tests/Precisio.Core.Tests/Macros/MacroStepTests.cs`
- Test: `tests/Precisio.Core.Tests/Macros/MacroAnalyzerTests.cs`
- Modify: `CLAUDE.md` (sections "Editor macro" and "Konvensi kode"; see Step 5)

**Interfaces:**
- Consumes (Task 1): `Key`, `KeyChord`, `MouseButton`, and the existing `ScreenPoint`.
- Produces (namespace `Precisio.Core.Macros`):
  - `enum KeyAction { Press, Down, Up }`, `enum ButtonAction { Down, Up }`, `enum ScrollDirection { Up, Down, Left, Right }`.
  - `abstract record MacroStep`. `abstract record BlockStep(StepList Steps) : MacroStep`.
  - Action steps:
    - `WaitStep(long DurationUs)`
    - `ClickStep(MouseButton Button, int Count, ScreenPoint? At)` (Count 1 or 2)
    - `MouseButtonStep(MouseButton Button, ButtonAction Action, ScreenPoint? At)`
    - `ScrollStep(ScrollDirection Direction, int Ticks, ScreenPoint? At)` (Ticks 1–100)
    - `MoveStep(ScreenPoint To)`
    - `KeyStep(KeyChord Keys, KeyAction Action)`
    - `HoldForStep(HoldTarget Target, long DurationUs)` (≥ 1000)
    - `TypeTextStep(string Text)` (non-empty, at most 10,000 chars)
  - Blocks: `RepeatStep(int? Count, StepList Steps) : BlockStep` (null means forever) and `HoldWhileStep(HoldTarget Target, StepList Steps) : BlockStep`.
  - `abstract record HoldTarget`, with `HeldKeys(KeyChord Keys)` and `HeldMouseButton(MouseButton Button, ScreenPoint? At)`.
  - Every record validates in its constructor and throws `ArgumentOutOfRangeException` or `ArgumentException`.
  - `sealed class StepList : IReadOnlyList<MacroStep>, IEquatable<StepList>`, with `static StepList Empty`, `static StepList Of(params MacroStep[] steps)` and `StepList(IEnumerable<MacroStep>)`. Equality is element-by-element, and the hash combines the elements.
  - `sealed record Macro(StepList Steps)`, with `const int MaxDepth = 8`.
  - `readonly record struct StepPath(ImmutableArray<int> Indices)`, with `ToString()` → `"1.0.2"`.
  - `enum MacroIssueKind { TooDeep, EmptyBlock, InputStillHeld, UnreachableAfterForever, ZeroDurationLoop }` and `sealed record MacroIssue(MacroIssueKind Kind, StepPath Path)`.
  - Test helpers `MacroBuilders`. Durations are in ms as `double`, converted with `(long)Math.Round(ms * 1000)`:
    - values: `Ms(double) -> TimeSpan`, `At(int x, int y) -> ScreenPoint`, `Path(params int[]) -> StepPath`, `Pos(int iteration, params int[] path) -> PlaybackPosition`;
    - steps: `Macro(params MacroStep[])`, `Wait(double ms)`, `Press(params Key[])`, `Down(Key)`, `Up(Key)`, `Key(KeyAction, params Key[])`, `Click(MouseButton, int, ScreenPoint?)`, `MouseDown(MouseButton, ScreenPoint?)`, `MouseUp(MouseButton, ScreenPoint?)`, `Scroll(ScrollDirection, int, ScreenPoint?)`, `Move(ScreenPoint)`, `Type(string)`;
    - holds and blocks: `HoldFor(KeyChord, double ms)`, `HoldForMouse(MouseButton, ScreenPoint?, double ms)`, `HoldWhile(Key, params MacroStep[])`, `HoldWhile(MouseButton, ScreenPoint?, params MacroStep[])`, `Repeat(int, params MacroStep[])`, `Forever(params MacroStep[])`.

    `Pos` is added in Task 3, once `PlaybackPosition` exists.
  - `static class MacroAnalyzer`, with `IReadOnlyList<MacroIssue> Analyze(Macro macro)` and `long? TotalDurationUs(StepList steps)`. `TotalDurationUs` returns null when a reachable "repeat forever" exists, and saturates at `long.MaxValue`.

**Analysis rules:**

| Issue | Where it is reported |
|---|---|
| `TooDeep` | At a block whose nesting depth would exceed 8 (top level is depth 0, so the 9th nested block). |
| `EmptyBlock` | At the block. |
| `UnreachableAfterForever` | At the first step after a "repeat forever" in the same list. |
| `ZeroDurationLoop` | At a "repeat forever" whose body has `TotalDurationUs == 0`. |
| `InputStillHeld` | At the Down step (`KeyStep` with `Down`, or `MouseButtonStep` with `Down`) whose input is still held at the end of the macro. |

`InputStillHeld` is computed by walking each block body once, keeping a set of held inputs (key VKs and mouse buttons). A Down adds to the set, an Up removes. One pass is enough because a sequence of adds and removes gives the same set no matter how many times it repeats. `HoldForStep` and `HoldWhileStep` never leave anything held.

- [ ] **Step 1: Write failing tests**

```csharp
// MacroStepTests
[Fact] public void Blocks_compare_structurally() =>
    new RepeatStep(3, StepList.Of(new WaitStep(5))).Should().Be(new RepeatStep(3, StepList.Of(new WaitStep(5))));

[Theory] [InlineData(0)] [InlineData(1_000_001)]
public void Repeat_count_is_bounded(int count) =>
    FluentActions.Invoking(() => new RepeatStep(count, StepList.Empty)).Should().Throw<ArgumentOutOfRangeException>();

[Fact] public void Invalid_values_are_rejected()
{
    FluentActions.Invoking(() => new WaitStep(-1)).Should().Throw<ArgumentOutOfRangeException>();
    FluentActions.Invoking(() => new HoldForStep(new HeldKeys(KeyChord.Of(Keys.W)), 999)).Should().Throw<ArgumentOutOfRangeException>();
    FluentActions.Invoking(() => new ClickStep(MouseButton.Left, 3, null)).Should().Throw<ArgumentOutOfRangeException>();
    FluentActions.Invoking(() => new ScrollStep(ScrollDirection.Down, 0, null)).Should().Throw<ArgumentOutOfRangeException>();
    FluentActions.Invoking(() => new TypeTextStep("")).Should().Throw<ArgumentException>();
}

// MacroAnalyzerTests (helpers: Wait(ms), Press(key), Down(key), Up(key), Repeat(n, ...), Forever(...))
[Fact] public void Total_duration_multiplies_repeats() =>
    MacroAnalyzer.TotalDurationUs(StepList.Of(Wait(1000), Repeat(3, Press(Keys.F), Wait(200), HoldFor(KeyChord.Of(Keys.W), 2000))))
        .Should().Be(1_000_000 + 3 * 2_200_000);

[Fact] public void Total_duration_is_null_with_forever() =>
    MacroAnalyzer.TotalDurationUs(StepList.Of(Forever(Wait(1)))).Should().BeNull();

[Fact] public void Total_duration_saturates_instead_of_overflowing() =>
    MacroAnalyzer.TotalDurationUs(StepList.Of(Repeat(1_000_000, Repeat(1_000_000, Wait(3_600_000)))))
        .Should().Be(long.MaxValue);

[Fact] public void Down_without_up_is_reported_at_the_down_step() =>
    Issues(Press(Keys.A), Down(Keys.Shift)).Should().Equal(new MacroIssue(MacroIssueKind.InputStillHeld, Path(1)));

[Fact] public void Down_released_later_or_inside_a_repeat_is_fine() =>
    Issues(Down(Keys.Shift), Repeat(5, Press(Keys.A)), Up(Keys.Shift), Repeat(2, Down(Keys.W), Wait(10), Up(Keys.W)))
        .Should().BeEmpty();

[Fact] public void Forever_without_waits_is_flagged() =>
    Issues(Forever(Press(Keys.A))).Should().Equal(new MacroIssue(MacroIssueKind.ZeroDurationLoop, Path(0)));

[Fact] public void Steps_after_forever_are_unreachable() =>
    Issues(Forever(Wait(10)), Press(Keys.A)).Should().Equal(new MacroIssue(MacroIssueKind.UnreachableAfterForever, Path(1)));

[Fact] public void Empty_and_too_deep_blocks_are_reported()
{
    Issues(Repeat(2)).Should().Equal(new MacroIssue(MacroIssueKind.EmptyBlock, Path(0)));
    MacroStep nested = Wait(1);
    for (int i = 0; i < 9; i++) nested = Repeat(2, nested);
    Issues(nested).Should().ContainSingle(i => i.Kind == MacroIssueKind.TooDeep)
        .Which.Path.Should().Be(Path(0, 0, 0, 0, 0, 0, 0, 0, 0));
}
```

- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~Macros"`. Expected: build fails because the types are missing.
- [ ] **Step 3:** Implement the records, `StepList`, `Macro`, `StepPath`, `MacroIssue` and `MacroAnalyzer` as specified. Use `checked` arithmetic inside `try`, or explicit comparisons, to saturate.
- [ ] **Step 4:** Run `dotnet test`. Expected: all tests pass.
- [ ] **Step 5:** Update `CLAUDE.md`:
  - **"Editor macro":**
    - add the step types Wait, Tahan selama, Ulangi (N kali or terus, can be nested), and Tahan sambil;
    - remove "Setiap langkah punya jeda sebelum langkah… Tidak ada langkah 'tunggu' terpisah";
    - add the shortcuts `Ctrl+G`, `Alt+↑/↓`, `Ctrl+Z`/`Ctrl+Y`.
  - **"Konvensi kode":**
    - durations are microseconds on Wait and Tahan selama;
    - recordings become low-level steps with Wait in between;
    - the absolute schedule uses virtual time that keeps accumulating through repeats.

  Point to the spec for details.

---

### Task 3: Player for flat macros

**Files:**
- Create: `src/Precisio.Core/Macros/IMacroInput.cs`
- Create: `src/Precisio.Core/Macros/PlaybackOptions.cs`
- Create: `src/Precisio.Core/Macros/MacroPlayer.cs`
- Create: `tests/Precisio.Core.Tests/Fakes/RecordingMacroInput.cs`
- Test: `tests/Precisio.Core.Tests/Macros/MacroPlayerTests.cs`

**Interfaces:**
- Consumes (Task 2): all step records, `Macro`, `StepPath`.
- Produces:

```csharp
public interface IMacroInput : IInputSimulator   // Click(button, count, at) is inherited
{
    void MoveTo(ScreenPoint to);
    void MouseDown(MouseButton button, ScreenPoint? at);
    void MouseUp(MouseButton button, ScreenPoint? at);
    void Scroll(ScrollDirection direction, int ticks, ScreenPoint? at);
    void KeysDown(IReadOnlyList<Key> keys);     // presses in the given order, one batch
    void KeysUp(IReadOnlyList<Key> keys);       // releases in the given order, one batch
    void PressKeys(KeyChord chord);             // down in chord order then up in reverse, one batch
    void TypeText(string text);
}
```

  - `abstract record PlaybackRepeat`, with `Times(int Count)` (Count ≥ 1), `Forever` (singleton `PlaybackRepeat.Endless`), and `For(TimeSpan Duration)` (positive).
  - `sealed record PlaybackOptions(double Speed, PlaybackRepeat Repeat)`. The constructor checks that Speed is in 0.25–100. `static PlaybackOptions Once` is speed 1, `Times(1)`.
  - `sealed record PlaybackPosition(int Iteration, StepPath Path)`. Iteration starts at 1.
  - `sealed class MacroPlayer(IMacroInput input, IClock clock)`, with:
    - `Task<int> RunAsync(Macro macro, PlaybackOptions options, CancellationToken ct)`, which returns the number of completed iterations;
    - `PlaybackPosition? Position { get; }`, published with `Volatile` before each action and readable from another thread;
    - `static readonly TimeSpan CatchUpThreshold = 50 ms`.
  - `RecordingMacroInput(FakeClock clock)`, which records `(TimeSpan At, string Call)` entries such as `"KeysDown Ctrl,S"`, `"Click Left 1 412,318"`, `"MouseUp Left -"` and `"TypeText Hi"`. It has `Action<int>? AfterCall` (like the existing fake) and `Exception? ThrowOnCall` (set to make the n-th call throw).

**Timing algorithm** (exact; the tests pin it):

```
anchor = clock.Now at start; T = 0 (µs)
target(T) = anchor + TimeSpan.FromTicks((long)Math.Round(T * 10 / speed))
before each action:   await clock.WaitUntilAsync(target(T), ct)
                      late = clock.Now - target(T)
                      if late > CatchUpThreshold: anchor += late
                      fire the action (never skipped)
Wait d:               T += d (no input call)
```

Iterations of `PlaybackOptions.Repeat` continue the same `T`, so iteration 2 starts where iteration 1 ended.

At the end of every iteration, the player also awaits `target(T)`. That way trailing waits count, and a macro made only of waits still observes cancellation. Task 4 applies the same rule to each `RepeatStep` iteration.

With `For(duration)`, the player stops before any await (for an action or an iteration end) if `target(T) - start >= duration`, where `start` is the anchor at the beginning of the run.

A macro with no steps returns 0 at once.

- [ ] **Step 1: Write failing tests** (macro `Wait 10 ms, Press A, Wait 20 ms, Press B` unless noted)

```csharp
[Fact] public async Task Actions_fire_at_cumulative_wait_times()
{ await Play(Macro(Wait(10), Press(Keys.A), Wait(20), Press(Keys.B)));
  Times.Should().Equal(Start + Ms(10), Start + Ms(30)); }

[Fact] public async Task Speed_scales_every_wait() // 2x and 0.25x
{ await Play(Macro(Wait(10), Press(Keys.A), Wait(20), Press(Keys.B)), speed: 2);
  Times.Should().Equal(Start + Ms(5), Start + Ms(15)); }

[Fact] public async Task Time_spent_sending_input_does_not_drift()
{ _input.AfterCall = _ => _clock.Advance(Ms(3));
  await Play(Macro(Wait(10), Press(Keys.A), Wait(10), Press(Keys.B), Wait(10), Press(Keys.C)));
  Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30)); }

[Fact] public async Task A_stall_fires_late_actions_without_dropping_them_then_keeps_spacing()
{ _input.AfterCall = n => { if (n == 1) _clock.Advance(Ms(200)); };
  await Play(Macro(Wait(10), Press(Keys.A), Wait(10), Press(Keys.B), Wait(10), Press(Keys.C)));
  Times.Should().Equal(Start + Ms(10), Start + Ms(210), Start + Ms(220)); }

[Fact] public async Task Each_step_type_maps_to_one_input_call()
{ await Play(Macro(Click(MouseButton.Left, 2, At(412, 318)), MouseDown(MouseButton.X1, null), Scroll(ScrollDirection.Down, 3, At(640, 400)),
                    MouseUp(MouseButton.X1, null), Move(At(1, 2)), Key(KeyAction.Press, Keys.Ctrl, Keys.S), Key(KeyAction.Down, Keys.Shift), Key(KeyAction.Up, Keys.Shift), Type("Hi")));
  Calls.Should().Equal("Click Left 2 412,318", "MouseDown X1 -", "Scroll Down 3 640,400", "MouseUp X1 -", "MoveTo 1,2",
                       "PressKeys Ctrl+S", "KeysDown Shift", "KeysUp Shift", "TypeText Hi"); }

[Fact] public async Task Repeat_times_continues_virtual_time_across_iterations()
{ var done = await Play(Macro(Wait(10), Press(Keys.A)), repeat: new PlaybackRepeat.Times(3));
  done.Should().Be(3); Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30)); }

[Fact] public async Task Repeat_for_duration_stops_before_the_deadline()
{ await Play(Macro(Wait(10), Press(Keys.A)), repeat: new PlaybackRepeat.For(Ms(35)));
  Times.Should().Equal(Start + Ms(10), Start + Ms(20), Start + Ms(30)); }

[Fact] public async Task A_macro_of_only_waits_honours_its_time()
{ await Play(Macro(Wait(10)), repeat: new PlaybackRepeat.For(Ms(35)));
  _clock.Now.Should().Be(Start + Ms(30)); }

[Fact] public async Task Ten_thousand_one_ms_steps_land_exactly() // spec accuracy rule
{ var steps = Enumerable.Range(0, 10_000).SelectMany(_ => new MacroStep[] { Wait(1), Press(Keys.A) });
  await Play(new Macro(new StepList(steps)));
  Times.Should().Equal(Enumerable.Range(1, 10_000).Select(i => Start + Ms(i))); }
```

- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~MacroPlayer"`. Expected: the build fails.
- [ ] **Step 3:** Implement `IMacroInput`, `PlaybackRepeat`, `PlaybackOptions`, `PlaybackPosition`, the fake, and `MacroPlayer` for action steps and the iteration loop, using the algorithm above. A block step throws `NotSupportedException` until Task 4.
- [ ] **Step 4:** Run `dotnet test`. Expected: all tests pass.

---

### Task 4: Player blocks, holds and release on stop

**Files:**
- Modify: `src/Precisio.Core/Macros/MacroPlayer.cs`
- Test: `tests/Precisio.Core.Tests/Macros/MacroPlayerBlockTests.cs`

**Interfaces:**
- Consumes (Task 3): `MacroPlayer`, `IMacroInput`, `RecordingMacroInput`.
- Produces: no new public API. Blocks and holds now play.

**Rules:**
- **`RepeatStep`:** runs its body `Count` times, or until cancelled when `Count` is null, continuing `T`. After each body iteration it awaits `target(T)`, with the `For` deadline check, so "repeat forever" around waits alone never spins without waiting.
- **`HoldForStep`:**
  - keys: `KeysDown(chord)` at `T`, then `T += d`, then `KeysUp(reversed chord)`;
  - mouse: `MouseDown(button, at)`, then `T += d`, then `MouseUp(button, null)`.
- **`HoldWhileStep`:** the same pattern, with the body's actions in between.
- **Held set:** the player tracks every held key (by VK) and every held mouse button, in press order. Down adds, Up removes. A Down for an input already held sends again but is not added twice.
- **On any exit** (normal end, cancellation, exception from input or clock), whatever is still held is released:
  - in reverse press order;
  - keys through one `KeysUp` call per contiguous run of keys, mouse buttons through `MouseUp(button, null)`;
  - inside a `finally`.

  If a release itself throws, the original exception still wins. An `OperationCanceledException` from the token is swallowed, and the method returns the completed iterations.
- **`Position`** is updated before every action with the current iteration and the step's path, including paths inside blocks.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public async Task Hold_for_presses_waits_then_releases_in_reverse()
{ await Play(Macro(HoldFor(KeyChord.Of(Keys.Ctrl, Keys.W), 2000), Press(Keys.A)));
  Log.Should().Equal((Start, "KeysDown Ctrl,W"), (Start + Ms(2000), "KeysUp W,Ctrl"), (Start + Ms(2000), "PressKeys A")); }

[Fact] public async Task Hold_while_wraps_its_body()
{ await Play(Macro(HoldWhile(Keys.Shift, Click(MouseButton.Left, 1, null), Wait(100), Click(MouseButton.Left, 1, null))));
  Log.Should().Equal((Start, "KeysDown Shift"), (Start, "Click Left 1 -"), (Start + Ms(100), "Click Left 1 -"), (Start + Ms(100), "KeysUp Shift")); }

[Fact] public async Task Mouse_hold_releases_where_the_cursor_is()
{ await Play(Macro(HoldWhile(MouseButton.Left, At(10, 10), Move(At(50, 50)))));
  Calls.Should().Equal("MouseDown Left 10,10", "MoveTo 50,50", "MouseUp Left -"); }

[Fact] public async Task Nested_repeats_keep_absolute_time()
{ await Play(Macro(Repeat(2, Repeat(3, Wait(5), Press(Keys.A)), Wait(10))));
  Times.Should().Equal(new[] { 5, 10, 15, 30, 35, 40 }.Select(ms => Start + Ms(ms))); }

[Fact] public async Task Cancelling_during_a_long_wait_releases_held_inputs()
{ using var cts = new CancellationTokenSource();
  _input.AfterCall = n => { if (n == 2) cts.Cancel(); };
  var done = await Play(Macro(Key(KeyAction.Down, Keys.Shift), MouseDown(MouseButton.Left, null), Wait(3_600_000), Press(Keys.A)), ct: cts.Token);
  done.Should().Be(0);
  Calls.Should().Equal("KeysDown Shift", "MouseDown Left -", "MouseUp Left -", "KeysUp Shift"); }

[Fact] public async Task Cancelling_inside_hold_while_releases_its_target()
{ using var cts = new CancellationTokenSource();
  _input.AfterCall = n => { if (n == 2) cts.Cancel(); };
  await Play(Macro(HoldWhile(Keys.Shift, Press(Keys.A), Wait(1000), Press(Keys.B))), ct: cts.Token);
  Calls.Should().Equal("KeysDown Shift", "PressKeys A", "KeysUp Shift"); }

[Fact] public async Task Injection_failure_releases_held_inputs_and_propagates()
{ _input.ThrowOnCall = (2, new InputInjectionFailedException("uipi"));
  await FluentActions.Awaiting(() => Play(Macro(HoldWhile(Keys.W, Press(Keys.A), Press(Keys.B))))).Should().ThrowAsync<InputInjectionFailedException>();
  Calls.Should().Equal("KeysDown W", "PressKeys A", "KeysUp W"); }

[Fact] public async Task Forever_block_of_only_waits_stops_at_the_deadline()
{ await Play(Macro(Forever(Wait(10))), repeat: new PlaybackRepeat.For(Ms(35)));
  _clock.Now.Should().Be(Start + Ms(30)); }

[Fact] public async Task Forever_repeat_runs_until_cancelled()
{ using var cts = new CancellationTokenSource();
  _input.AfterCall = n => { if (n == 1000) cts.Cancel(); };
  await Play(Macro(Forever(Wait(1), Press(Keys.A))), ct: cts.Token);
  Calls.Should().HaveCount(1000); }

[Fact] public async Task Position_reports_iteration_and_nested_path()
{ var seen = new List<PlaybackPosition?>();
  _input.AfterCall = _ => seen.Add(_player.Position);
  await Play(Macro(Repeat(2, Press(Keys.A))), repeat: new PlaybackRepeat.Times(2));
  seen.Should().Equal(Pos(1, 0, 0), Pos(1, 0, 0), Pos(2, 0, 0), Pos(2, 0, 0)); }
```

(`ThrowOnCall` is `(int CallNumber, Exception Error)?`. Adjust the fake from Task 3 if it was declared differently. The call that throws is still logged.)

- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~MacroPlayerBlock"`. Expected: tests fail with `NotSupportedException`, or with an unreleased-input assertion.
- [ ] **Step 3:** Implement block execution, the held set, and release in `finally`, as specified.
- [ ] **Step 4:** Run `dotnet test`. Expected: all tests pass, including Task 3's.

---

### Task 5: `.precisio` file format

**Files:**
- Create: `src/Precisio.Core/Macros/Files/MacroFile.cs`
- Create: `src/Precisio.Core/Macros/Files/MacroFileDto.cs` (DTOs and `[JsonSerializable]` context)
- Create: `src/Precisio.Core/Macros/Files/MacroFormatException.cs`
- Test: `tests/Precisio.Core.Tests/Macros/MacroFileTests.cs`

**Interfaces:**
- Consumes (Tasks 1–2): the model, `Key.Name`/`TryParse`, `KeyChord`.
- Produces:
  - `static class MacroFile`, with `const int CurrentVersion = 1`, `string Write(Macro macro)` (indented, non-ASCII text kept readable) and `Macro Read(string json)`.
  - `enum MacroFormatError { InvalidJson, UnsupportedVersion, UnknownStepType, MissingField, InvalidValue }`.
  - `sealed class MacroFormatException(MacroFormatError error, string path, string detail) : Exception`, with properties `Error` and `Path` (for example `"steps[1].steps[0].keys"`, or `""` for the root).

**JSON shape** (field names exact):

- **Root:** `{ "version": 1, "steps": [...] }`.
- **`type` values:** `wait`, `click`, `mouseButton`, `scroll`, `move`, `key`, `holdFor`, `typeText`, `repeat`, `holdWhile`.
- **Fields per step type:**

| `type` | Fields |
|---|---|
| `wait` | `durationUs` |
| `click` | `button`, `count`, optional `at` |
| `mouseButton` | `button`, `action` (`down` or `up`), optional `at` |
| `scroll` | `direction`, `ticks`, optional `at` |
| `move` | `to` |
| `key` | `keys` (array of names), `action` (`press`, `down` or `up`) |
| `holdFor` | either `keys`, or `button` plus optional `at`; and `durationUs` |
| `typeText` | `text` |
| `repeat` | `steps`; `count` absent or null means forever |
| `holdWhile` | `steps`; either `keys`, or `button` plus optional `at` |

- **Values:**
  - `at` and `to` are `{ "x": int, "y": int }`;
  - `button` is `left`, `right`, `middle`, `x1` or `x2`;
  - `direction` is `up`, `down`, `left` or `right`.
- **Reading rules:**
  - Unknown extra fields are ignored.
  - A missing `version`, or a version above 1, throws `UnsupportedVersion`.
  - A constructor exception from the model becomes `InvalidValue` at that step's path.
  - A hold target with both `keys` and `button`, or neither, is `InvalidValue`.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Every_step_type_round_trips()
{ var macro = Macro(Wait(1000), Click(MouseButton.X2, 2, At(-5, 7)), MouseDown(MouseButton.Left, null),
                    Scroll(ScrollDirection.Left, 3, null), Move(At(1, 2)), Key(KeyAction.Down, Keys.Ctrl, Keys.S),
                    HoldFor(KeyChord.Of(Keys.W), 2000), HoldForMouse(MouseButton.Right, At(3, 4), 1500), Type("Budi ✓ 😀\n\"q\""),
                    Forever(Wait(1), Repeat(5, HoldWhile(Keys.Shift, Press(Keys.A)))), HoldWhile(MouseButton.Left, null));
  MacroFile.Read(MacroFile.Write(macro)).Should().Be(macro); }

[Fact] public void Written_file_matches_the_documented_shape() =>
    MacroFile.Write(Macro(Repeat(5, Press(Keys.F)))).Should().Contain("\"version\": 1").And.Contain("\"type\": \"repeat\"")
        .And.Contain("\"count\": 5").And.Contain("\"keys\": [").And.Contain("\"F\"");

[Fact] public void Unicode_text_stays_readable() => MacroFile.Write(Macro(Type("Budi ✓"))).Should().Contain("Budi ✓");

[Fact] public void Repeat_without_count_is_forever() =>
    MacroFile.Read("""{"version":1,"steps":[{"type":"repeat","steps":[{"type":"wait","durationUs":1}]}]}""")
        .Steps[0].Should().Be(Forever(Wait(0.001)));

[Theory]
[InlineData("not json", MacroFormatError.InvalidJson, "")]
[InlineData("""{"steps":[]}""", MacroFormatError.UnsupportedVersion, "")]
[InlineData("""{"version":2,"steps":[]}""", MacroFormatError.UnsupportedVersion, "")]
[InlineData("""{"version":1,"steps":[{"type":"teleport"}]}""", MacroFormatError.UnknownStepType, "steps[0]")]
[InlineData("""{"version":1,"steps":[{"type":"wait"}]}""", MacroFormatError.MissingField, "steps[0].durationUs")]
[InlineData("""{"version":1,"steps":[{"type":"repeat","count":0,"steps":[]}]}""", MacroFormatError.InvalidValue, "steps[0]")]
[InlineData("""{"version":1,"steps":[{"type":"repeat","steps":[{"type":"key","keys":["Hyper"],"action":"press"}]}]}""", MacroFormatError.InvalidValue, "steps[0].steps[0].keys")]
[InlineData("""{"version":1,"steps":[{"type":"holdFor","keys":["W"],"button":"left","durationUs":5000}]}""", MacroFormatError.InvalidValue, "steps[0]")]
public void Bad_files_report_reason_and_path(string json, MacroFormatError error, string path) =>
    FluentActions.Invoking(() => MacroFile.Read(json)).Should().Throw<MacroFormatException>()
        .Which.Should().Match<MacroFormatException>(e => e.Error == error && e.Path == path);
```

(`Wait(double ms)` in the test helpers converts with `(long)Math.Round(ms * 1000)`, so `Wait(0.001)` is 1 µs.)

- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~MacroFile"`. Expected: the build fails.
- [ ] **Step 3:** Implement the DTOs (one flat `StepDto` class with nullable fields for every type), a `JsonSerializerContext` with `[JsonSourceGenerationOptions(PropertyNamingPolicy = CamelCase, WriteIndented = true, DefaultIgnoreCondition = WhenWritingNull)]`, and the mapping both ways. Track the path during mapping. Create `JsonSerializerOptions` from the context with `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping`, so `✓` is not escaped. The output is a local file, not HTML.
- [ ] **Step 4:** Run `dotnet test`. Expected: all tests pass.
- [ ] **Step 5:** Run `dotnet publish src/Precisio.App -c Release -r win-x64` through the MSVC environment (see CLAUDE.md "Perintah"). Expected: no `IL2xxx` or `IL3xxx` warnings, which confirms the serializer is AOT-clean.
