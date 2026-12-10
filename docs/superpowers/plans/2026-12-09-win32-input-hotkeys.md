# Win32 Macro Input and Hotkey Hook Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the macro player a real Windows implementation of `IMacroInput`, and read Precisio's global hotkeys through a `WH_KEYBOARD_LL` hook that ignores Precisio's own input. This is step 4 of the spec's work order.

**Architecture:**
- Core turns each `IMacroInput` call into a list of `InputAction`s. This generalizes today's `MouseAction`, and the list maps one-to-one onto `SendInput` entries.
- Win32 only translates `InputAction` to `INPUT` and sends each call's list in one `SendInput`.
- Hotkey decisions live in a Core `HotkeyFilter`, tested with plain events. Win32's `KeyboardHook` feeds it raw hook events. The App posts itself a message for each action and swallows what the filter says to swallow.

**Tech Stack:** C# 12, .NET 8, CsWin32, xUnit, FluentAssertions 7.2.0.

**Spec:** `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md` (sections "Urutan tombol", "Hotkey Precisio di dalam macro", "Urutan pengerjaan" step 4). CLAUDE.md, sections "Pengaturan" and "Akurasi rekam dan putar".

## Global Constraints

- Every input Precisio sends carries `InputTag.Value` in `dwExtraInfo`.
- A chord is pressed in stored order and released in reverse, in one `SendInput` call. Clicks and scrolls with a position send the move in the same call (`MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`, normalized with `AbsoluteCoordinates`).
- If `SendInput` accepts fewer events than given, throw `InputInjectionFailedException` with a UIPI explanation.
- Hotkey callbacks are as fast as possible: decide, post a message, return. No UI work and no I/O inside the hook. Keep the hook delegate in a field.
- F6/F8/F9 from the physical keyboard are swallowed while their hotkey is active. Esc is swallowed only while something runs. Physical Esc must stop playback even while a macro holds other keys.
- `Precisio.Win32` stays a thin wrapper without logic. All decisions are in Core with unit tests.
- `TreatWarningsAsErrors` is on. The AOT publish must stay free of IL2xxx/IL3xxx warnings.
- This folder is not a git repository, and CLAUDE.md says to commit only when asked. Wherever a task would commit, run `dotnet build` and `dotnet test` instead; both must be clean.

## Review Focus

1. **A missed key-up** (secure desktop after Ctrl+Alt+Del, UAC, lock screen) leaves a modifier tracked as down. Exact-match hotkeys would then never fire again. Expect stale modifiers to be pruned against the OS key state (Task 3, `Stale_modifiers_are_forgotten`).
2. **Physical modifiers held while pressing Esc**, or a macro holding Shift. Expect Esc to stop playback anyway (Task 3).
3. **Text with emoji (surrogate pairs), line breaks, tabs, and the 10,000-character maximum.** Expect every UTF-16 unit to be sent, and Enter/Tab as keys (Task 1).
4. **Windows drops the hook** when a callback is slow (`LowLevelHooksTimeout`). Expect the callback to do nothing but the filter and `PostMessage` (Task 4, review only).
5. **Windows rejects part of a chord** (UIPI, desktop switch). Expect `InputInjectionFailedException`. The player already releases what it tracked (Task 2).

---

### Task 1: Input actions for every macro call

**Files:**
- Create: `src/Precisio.Core/Input/InputAction.cs`. Move `MouseButton` here, and rename `MouseAction` to `InputAction`. Keep `MoveTo`, `Press`, `Release`, and add:
  - `Wheel(bool Horizontal, int Delta)`
  - `KeyDown(Key Key)`, `KeyUp(Key Key)`
  - `CharDown(char CodeUnit)`, `CharUp(char CodeUnit)`
- Delete: `src/Precisio.Core/Input/MouseAction.cs`
- Modify: `src/Precisio.Core/Input/ClickSequence.cs`. The return type becomes `IReadOnlyList<InputAction>`.
- Create: `src/Precisio.Core/Macros/MacroInputSequence.cs`
- Test: `tests/Precisio.Core.Tests/Macros/MacroInputSequenceTests.cs`; adjust `Input/ClickSequenceTests.cs` to the rename.

**Interfaces:**
- Consumes: `Key`, `Keys`, `KeyChord`, `ScrollDirection`, `NormalizedPoint`.
- Produces:
  - `static class MacroInputSequence`:
    - `Move(NormalizedPoint to)`
    - `Button(MouseButton button, bool down, NormalizedPoint? at)`
    - `Scroll(ScrollDirection direction, int ticks, NormalizedPoint? at)`
    - `KeysDown(IReadOnlyList<Key> keys)`, `KeysUp(IReadOnlyList<Key> keys)`
    - `Press(KeyChord chord)`
    - `Text(string text)`
  - Each returns `IReadOnlyList<InputAction>`.
  - `const int WheelDelta = 120`.

- [ ] **Step 1: Write the failing tests.** One test per rule:
  - `Move_is_one_absolute_move`: `[MoveTo(p)]`.
  - `Button_with_position_moves_first`: X1 down at p gives `[MoveTo(p), Press(X1)]`. Without a position it is just `[Release(X2)]`.
  - `Scroll_sends_one_notch_per_tick`: Down 3 gives three `Wheel(false, -120)`. Up gives `+120`, Right gives `Wheel(true, +120)`, Left gives `Wheel(true, -120)`. With a position, `MoveTo` comes first.
  - `Keys_down_and_up_keep_the_given_order`: `KeysUp([W, Ctrl])` gives `[KeyUp(W), KeyUp(Ctrl)]`.
  - `Press_releases_in_reverse`: Ctrl+S gives `[KeyDown(Ctrl), KeyDown(S), KeyUp(S), KeyUp(Ctrl)]`.
  - `Text_sends_each_utf16_unit_down_then_up`: `"Hi😀"` gives H↓H↑ i↓i↑ \uD83D↓\uD83D↑ \uDE00↓\uDE00↑.
  - `Line_breaks_and_tabs_become_keys`: `"a\r\nb\nc\rd\te"` gives a, Enter, b, Enter, c, Enter, d, Tab, e. Here `\r\n` counts as one Enter, and Enter is `Key(0x0D)` and Tab is `Key(0x09)`, each sent down then up.
- [ ] **Step 2: Run the tests and confirm they fail.** Run `dotnet test --filter "FullyQualifiedName~MacroInputSequence|FullyQualifiedName~ClickSequence"`. Expected: compile errors (`InputAction`, `MacroInputSequence` missing).
- [ ] **Step 3: Implement.** Do the rename, then implement `MacroInputSequence`.
- [ ] **Step 4: Run the tests and confirm they pass.** Run the same filter, then the full `dotnet test`. Expected: all pass, 0 warnings.

### Task 2: `SendInputSimulator` implements `IMacroInput`

**Files:**
- Modify: `src/Precisio.Win32/SendInputSimulator.cs` (implement `IMacroInput`)
- Modify: `src/Precisio.Win32/NativeMethods.txt` (add `MapVirtualKey`)

**Interfaces:**
- Consumes: `MacroInputSequence`, `ClickSequence`, `AbsoluteCoordinates`.
- Produces: `public sealed class SendInputSimulator : IMacroInput`.

The class is thin and has no unit tests, per CLAUDE.md. Behaviour:

- **Each `IMacroInput` method** normalizes `ScreenPoint`s against the virtual screen, takes the list from `MacroInputSequence`, maps it to `INPUT[]`, and calls `SendInput` once. Reuse one private `Send(IReadOnlyList<InputAction>)`, which `Click` also uses.
- **Mapping:**
  - `Press`/`Release` for Left/Right/Middle keep the existing flags.
  - X1/X2 use `MOUSEEVENTF_XDOWN`/`XUP` with `mouseData` = `XBUTTON1` (1) or `XBUTTON2` (2).
  - `Wheel` uses `MOUSEEVENTF_WHEEL` or `MOUSEEVENTF_HWHEEL`, with `mouseData = unchecked((uint)Delta)`.
  - `KeyDown`/`KeyUp` use `wVk`, `wScan = MapVirtualKey(vk, MAPVK_VK_TO_VSC)`, plus `KEYEVENTF_KEYUP` on up and `KEYEVENTF_EXTENDEDKEY` when `Key.IsExtended`.
  - `CharDown`/`CharUp` use `wVk = 0`, `wScan = code unit`, and `KEYEVENTF_UNICODE` (plus `KEYUP`).
  - Every entry sets `dwExtraInfo = InputTag.Value`.
- **Partial send:** if fewer events are accepted, throw `InputInjectionFailedException`. Keep the current message style, worded for "the target window" rather than "the window under the cursor", since keys go to the focused window.

- [ ] **Step 1: Implement.** Write the mapping and remove the X1/X2 `ArgumentOutOfRangeException`.
- [ ] **Step 2: Verify the build and tests.** Run `dotnet build` then `dotnet test`. Expected: 0 warnings, all pass.
- [ ] **Step 3: Verify the AOT publish.** Run the publish script. Expected: no IL2xxx/IL3xxx warnings, and `Precisio.exe` still about 2 MB.

### Task 3: `HotkeyFilter`

**Files:**
- Create: `src/Precisio.Core/Hotkeys/HotkeyFilter.cs`
- Test: `tests/Precisio.Core.Tests/Hotkeys/HotkeyFilterTests.cs`, with a fake `IKeyState` in the test file.

**Interfaces:**
- Produces:
  - `enum HotkeyAction { StartStop, Record, Play, Emergency }`
  - `readonly record struct KeyboardEvent(Key Key, bool IsDown, bool IsFromPrecisio)`
  - `readonly record struct HotkeyDecision(HotkeyAction? Action, bool Swallow)` with `static Pass`
  - `interface IKeyState { bool IsDown(Key key); }`: the OS view of the key (physical or injected)
  - `sealed class HotkeyFilter(IReadOnlyDictionary<HotkeyAction, KeyChord> bindings, IKeyState keyState)`, with:
    - `static IReadOnlyDictionary<HotkeyAction, KeyChord> Defaults` (F6, F8, F9, Esc)
    - `bool EmergencyArmed { get; set; }`
    - `HotkeyDecision Handle(KeyboardEvent e)`

Rules (the tests pin each one):

- **Precisio's own input:** `IsFromPrecisio` events pass and do not change the tracked state.
- **Tracked state:** physical key-downs are tracked. A tracked modifier is forgotten when `keyState.IsDown` says it is up (stale after a missed key-up).
- **Matching:** a binding's last key is its main key, and the keys before it are modifiers, compared by modifier group (LCtrl/RCtrl/Ctrl are the same).
  - Every binding except Emergency needs exactly its modifiers held.
  - Emergency needs at least its modifiers, and extra held modifiers are allowed.
- **Firing:** the first down of a matching main key fires its action once and is swallowed. Auto-repeat downs and the up of that key are swallowed without firing.
- **Unbound or inactive keys** pass. Bindings absent from the dictionary are inactive. Emergency is inactive while `EmergencyArmed` is false.
- **Disarming mid-press:** the up of a swallowed key is still swallowed after the binding is disarmed.

- [ ] **Step 1: Write the failing tests.**
  - `Bound_key_fires_once_and_is_swallowed`: F6 down fires `StartStop` and swallows. A repeat down gives no action but swallows. The up gives no action but swallows.
  - `Unbound_keys_pass`: A down and up both pass.
  - `Input_from_Precisio_is_ignored`: tagged F6 passes, and a following physical F6 still fires.
  - `Emergency_only_while_armed`: Esc passes when disarmed and fires `Emergency` when armed. After disarming mid-press, the up is still swallowed.
  - `Emergency_fires_while_Precisio_holds_shift`: tagged Shift down, then physical Esc, fires.
  - `Emergency_ignores_extra_physical_modifiers`: physical Ctrl held plus Esc fires.
  - `Other_hotkeys_need_exact_modifiers`: physical Ctrl plus F6 passes. With a binding of `Ctrl+F6`, LCtrl plus F6 fires.
  - `Stale_modifiers_are_forgotten`: physical Ctrl down with no up, the fake state reports Ctrl up, then F6 fires.
  - `Defaults_are_F6_F8_F9_Esc`.
- [ ] **Step 2: Run the tests and confirm they fail.** Run `dotnet test --filter "FullyQualifiedName~HotkeyFilter"`. Expected: compile errors.
- [ ] **Step 3: Implement `HotkeyFilter`.**
- [ ] **Step 4: Run the tests and confirm they pass,** then run the full `dotnet test`. Expected: all pass, 0 warnings.

### Task 4: Hook in Win32, wired into the App

**Files:**
- Create: `src/Precisio.Win32/KeyboardHook.cs`
- Modify: `src/Precisio.Win32/NativeMethods.txt` (add `GetAsyncKeyState`, `WM_KEYDOWN`, `WM_SYSKEYDOWN`, `HC_ACTION` as needed)
- Modify: `src/Precisio.App/MainWindow.cs`
- Modify: `src/Precisio.App/NativeMethods.txt` (drop `RegisterHotKey`/`UnregisterHotKey` only if nothing else uses them; the probe below still does)
- Modify: `src/Precisio.App/Resources/Strings.resx` (replace `HotkeyTaken` with `HotkeyShared`)

**Interfaces:**
- Consumes: `HotkeyFilter`, `KeyboardEvent`, `IKeyState`.
- Produces:
  - `public sealed class KeyboardHook(Func<KeyboardEvent, bool> onKey) : IDisposable`. It installs `WH_KEYBOARD_LL` on the calling thread, which must pump messages. The delegate is kept in a field. It throws `Win32Exception` if installing fails.
  - `public sealed class AsyncKeyState : IKeyState`, backed by `GetAsyncKeyState`.

**KeyboardHook behaviour:**
- For `HC_ACTION`, build `KeyboardEvent(new Key((ushort)vkCode), wParam is WM_KEYDOWN or WM_SYSKEYDOWN, dwExtraInfo == InputTag.Value)` and call `onKey`.
- Return 1 when it says swallow, otherwise `CallNextHookEx`.
- Do nothing else in the callback.

**App changes:**
- Replace both `RegisterHotKey` uses. `Initialize` creates `HotkeyFilter` with bindings `{ StartStop: F6, Emergency: Esc }` (Record and Play arrive with the Macro tab), plus a `KeyboardHook`.
- The hook callback runs `filter.Handle`. On an action it does `PostMessage(Handle, HotkeyMessage, (nuint)action, 0)`, then returns `Swallow`.
- `WM_APP + 2` (`HotkeyMessage`) dispatches to `StartOrStop` or `_session?.Stop()`.
- `EmergencyArmed` is set to true where Esc used to be registered, and to false where it was unregistered.
- The hook is disposed in `WM_DESTROY`.
- **Probe:** at startup, `RegisterHotKey(F6)` and immediately `UnregisterHotKey`. If registering fails, show the warning `HotkeyShared` ("{0} juga dipakai aplikasi lain. Aplikasi itu tidak menerimanya selama Precisio berjalan.") instead of `HotkeyTaken`.
- The Start button always shows the "F6" hint.

- [ ] **Step 1: Implement** `KeyboardHook`, `AsyncKeyState` and the App changes.
- [ ] **Step 2: Verify the build and tests.** Run `dotnet build`, `dotnet test`, then the AOT publish. Expected: 0 warnings, all pass, no IL warnings.
- [ ] **Step 3: Manual check on the published exe.** Do not let clicks land anywhere but Precisio's own window. Before starting, set the clicker to a fixed position on Precisio's title area, so Program's filter drops the tagged clicks.
  - F6 (sent from a script with an untagged `SendInput`) starts and stops the clicker.
  - Esc stops it, and Esc passes through to other windows while nothing runs.
  - Measure private RAM and idle CPU against the 10 MB / 0% target.
