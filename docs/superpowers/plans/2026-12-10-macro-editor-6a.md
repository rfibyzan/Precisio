# Macro Editor 6a Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Open the macro editor window from the Macro tab. It shows the macro as a virtual step list, and it can add steps (with default settings), delete, duplicate, move, undo, redo and save. This is the first of three parts of step 6 of the spec's work order.

**Architecture:**
- Core gets the editing model, all of it TDD:
  - `StepTree`: reading, inserting and removing a step at a `StepPath`;
  - `StepRows`: the flat row list the editor draws (steps plus block-end rows);
  - `MacroEditor`: selection, the editing commands, and undo/redo stored as inverse edits;
  - small helpers: `StepDefaults`, `EditorShortcuts`, `MacroSummary.FormatDuration`, `MacroDocument.Restore`.
- The App gets:
  - shared drawing pulled out of `MainWindow` (buttons, title-bar theme) so a second window can use it;
  - `EditorWindow`, a resizable owned window with a toolbar, the list pane and an inspector pane;
  - `StepListView`, a child window that draws only the visible rows;
  - `StepText`, the row and inspector text from `.resx`.
- The editor edits the Macro tab's own `MacroDocument`. `MainWindow` is its host: saving, dialogs and refreshing the tab go through `IEditorHost`.

**Tech Stack:** C# 12, .NET 8, CsWin32 (`allowMarshaling: false` in the App), xUnit, FluentAssertions 7.2.0.

**Spec:** `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`. Relevant sections:
- "Editor (Precisio.App)", "Daftar langkah" and "Menyusun"
- "Tab Macro" (the "Edit langkah…" button)
- "Urutan pengerjaan" step 6

Design: `docs/design/Precisio-UI.figcraft`, screens "Editor Macro / Blok (ID)", "Editor Macro / Kosong (ID)", "Menu Tambah langkah (blok, ID)" and "Macro / Siap (ID)". CLAUDE.md applies throughout.

**Parts of step 6:**
- **6a (this plan):** window, list, Tambah, Hapus, Duplikat, Pindah with `Alt+↑/↓`, Urungkan/Ulangi, Simpan.
- **6b:** the inspector's settings for each step type, the key catcher, and "Pilih di layar".
- **6c:** Bungkus/Buka bungkus, multi-select, folding, drag to move, and Uji putar with the running row highlighted.

## Global Constraints

- **UI text:**
  - All UI text comes from `Resources/Strings.resx`.
  - `Strings.en.resx` does not exist yet, so new keys go into `Strings.resx` only. This continues the ruling from steps 4 and 5.
  - Group thousands with a dot by hand, as `GroupThousands` does (`InvariantGlobalization`).
- **Visuals:**
  - Colours come from `Palette` tokens only.
  - Font weights are Regular (400) and Semibold (600) only. The design's 500-weight labels are drawn Regular, as in the main window.
  - Borders of controls use `ControlBorder`, and red text uses `DestructiveText`.
  - Lengths are 96-DPI design pixels passed through `Scale.By`.
- **Model:**
  - Steps and `StepList` are immutable. An edit builds a new `StepList` and hands it to `MacroDocument.Change`.
  - Blocks nest at most `Macro.MaxDepth` (8). A block at path length L is allowed when L ≤ 8, which is the rule `MacroAnalyzer` reports as `TooDeep`.
- **Performance:**
  - A 10.000-step macro stays responsive. The list paints only the rows it shows.
  - Idle: 0% CPU and no timers. Measure private RAM with the editor open on a 10.000-step file.
- **Stopping:** `Esc` stays the emergency stop while the editor has focus. The editor never handles `Esc` itself.
- **Builds:**
  - `TreatWarningsAsErrors` is on.
  - The AOT publish stays free of IL2xxx/IL3xxx warnings.
- **No git:** this folder is not a git repository. Wherever a task would commit, run `dotnet build` and `dotnet test` instead; both must be clean.
- **Scripted checks:** check scripts may click Precisio's own controls (`BM_CLICK`) and post messages to Precisio's windows. They must never call `SendInput` or `keybd_event`: input sent that way lands in whatever window is in front.

## Decisions this plan makes (owner may overrule)

1. **No settings in 6a.**
   - The inspector shows only the step's number and type, plus Duplikat (`Ctrl+D`) and Hapus (`Del`). The settings arrive in 6b.
   - New steps get the defaults in Task 3. Until 6b they cannot be changed.
2. **The Tambah menu is a native popup menu** (`TrackPopupMenuEx`, like the main window's dropdowns).
   - It lists the nine types in the design's order, with separators between the groups Aksi, Waktu and Blok.
   - The design's icons, descriptions and footer text are left out for now.
3. **What is hidden until it works** (antislop: no control without behaviour):
   - Rekam di sini (step 7);
   - Uji putar, Bungkus, the drag grip and folding (6c).
4. **The editor edits the tab's document.**
   - Every edit calls `MacroDocument.Change`, so the Macro tab shows the new step count and Simpan becomes active straight away.
   - Closing the editor after changes asks "Simpan perubahan?" with Ya / Tidak / Batal.
     - Ya saves.
     - Tidak puts back the macro as it was when the editor opened, or as it was at the last save.
     - Batal keeps the editor open.
   - Closing the main window first closes the editor the same way.
5. **The Macro tab while the editor is open:**
   - Baru and Buka… are disabled, because they would replace the macro under the editor.
   - "Edit langkah…" brings the open editor to the front.
   - Baru opens the editor on the new empty macro, as the spec says.
6. **Block-end rows** ("akhir ulangi", "lepas Shift") can be selected. Hapus, Duplikat and Pindah on one act on the whole block.
7. **Pindah follows the rows:**
   - Moving down onto a block header enters that block as its first step.
   - Moving down from a block's last step leaves the block and lands just after it.
   - Moving up is the mirror image.
   - A move that would nest blocks deeper than 8 is refused with `MessageBeep`.
8. **Undo keeps up to 1.000 edits.** Each edit is stored as a short list of insert/remove operations, not as a copy of the macro. A 10.000-step macro would cost about 80 KB per copy.
9. **Window:**
   - 760 × 612 at first, and resizable.
   - That is also the minimum size.
   - The list pane takes the extra width; the inspector stays 382 px.
   - The native vertical scrollbar uses the dark theme (`DarkMode_Explorer`) when the palette is dark.
10. **The row number column** widens to fit the largest number, such as "10.000".
11. **Editing is allowed while a macro plays.** Playback uses the macro as it was when it started.

## Review Focus

1. **Closing with unsaved edits** — from the editor's close box and from the main window's. Expect the prompt. Tidak puts the Macro tab back to the saved macro; Batal leaves everything open. Task 6 manual check.
2. **A 10.000-step file** — scrolling with the wheel and with the scrollbar, selecting the last row, adding and deleting there. Expect each action to finish in under 100 ms and the list to repaint without flicker. Task 7 check.
3. **Shortcuts outside the editor** — `Del` and `Ctrl+Z` typed in the main window's fields must edit those fields, not the macro. Expect shortcuts to act only when the editor is the active window. Task 6 scripted check.
4. **Theme and DPI change with the editor open** — expect the editor to repaint in the new palette, and to re-lay out on a monitor with another scale, keeping the selection and the scroll position. Task 6 manual check.
5. **Keyboard-only use** — Tab moves from the toolbar to the list to the inspector buttons; ↑/↓, Home/End and PageUp/PageDown move the selection, and the selected row scrolls into view. Expect a visible focus mark on the list. Task 5 manual check.

---

### Task 1: Step tree, rows and duration text (Core)

**Files:**
- Create: `src/Precisio.Core/Macros/Editing/StepTree.cs`, `src/Precisio.Core/Macros/Editing/StepRows.cs`
- Modify: `src/Precisio.Core/Macros/MacroSummary.cs` (add `FormatDuration` and `DurationUnits`)
- Test: `tests/Precisio.Core.Tests/Macros/Editing/StepTreeTests.cs`, `tests/Precisio.Core.Tests/Macros/Editing/StepRowsTests.cs`, `tests/Precisio.Core.Tests/Macros/MacroSummaryTests.cs`

**Interfaces:**
- Consumes: `StepList`, `StepPath`, `BlockStep`, `MacroSummary.CountSteps` and `DisplayNumber` (existing).
- Produces, in namespace `Precisio.Core.Macros.Editing`:
  ```csharp
  public static class StepTree
  {
      public static MacroStep Get(StepList steps, StepPath path);
      /// <param name="at">Where the step will be: its last index may equal the count of that list.</param>
      public static StepList Insert(StepList steps, StepPath at, MacroStep step);
      public static StepList Remove(StepList steps, StepPath at);
      /// <summary>Block levels in a step: 0 for an action, 1 + the deepest child for a block.</summary>
      public static int Height(MacroStep step);
      /// <summary>Whether <paramref name="step"/> may sit at a path of length <paramref name="pathLength"/>.</summary>
      public static bool Fits(MacroStep step, int pathLength); // Height == 0 || pathLength + Height - 1 <= Macro.MaxDepth
  }

  /// <param name="Step">The step itself, or for a block-end row the block it closes.</param>
  /// <param name="Number">The step's 1-based display number; a block-end row carries its block's number.</param>
  public sealed record StepRow(StepPath Path, MacroStep Step, int Depth, int Number, bool IsBlockEnd);

  public static class StepRows
  {
      /// <summary>Every step in pre-order. Each block is followed by its steps, then by its block-end row.</summary>
      public static IReadOnlyList<StepRow> Build(StepList steps);
  }
  ```
- Produces, in `Precisio.Core.Macros`:
  ```csharp
  public sealed record DurationUnits(string Milliseconds, string Seconds, string Minutes, string Hours,
      char DecimalSeparator, char GroupSeparator);
  public static string MacroSummary.FormatDuration(long microseconds, DurationUnits units);
  ```

- [ ] **Step 1: Write the failing tests**

  **StepTreeTests**, with `MacroBuilders`:
  - `Get_reads_nested_steps`: in `Macro(Wait(1), Repeat(2, Press(F), Wait(2)))`, `Get(steps, Path(1, 1))` is `Wait(2)`.
  - `Insert_at_the_end_index_appends`: `Insert(steps, Path(2), Wait(3))` gives three steps, ending with `Wait(3)`.
  - `Insert_into_an_empty_block`: `Insert(Repeat(2), Path(0, 0), Wait(1))` gives a block holding `Wait(1)`.
  - `Remove_takes_out_a_nested_step` and `Remove_of_a_block_takes_its_steps`.
  - `Bad_paths_throw_ArgumentException`, as a theory. Cases:
    - `Get` with an empty path;
    - an index past the end;
    - a path that goes through an action;
    - `Insert` with an index past count.
  - `Height_counts_block_levels`:
    - `Wait` → 0;
    - `Repeat(2)` → 1;
    - `Repeat(2, HoldWhile(Shift, Wait(1)))` → 2.
  - `Fits_follows_MaxDepth`:
    - `Fits(Repeat(2), 8)` is true, and `Fits(Repeat(2), 9)` is false;
    - `Fits(two nested blocks, 7)` is true, and `Fits(two nested blocks, 8)` is false;
    - `Fits(Wait(1), 9)` is true.

  **StepRowsTests**:
  - `Rows_list_blocks_their_steps_and_end_rows`. For the design's macro:
    ```
    Wait 1 s
    Ulangi 5 { Press F; Wait 200 ms; HoldFor W 2 s }
    HoldWhile Shift { Click left at (412, 318) }
    ```
    - Paths are `0`, `1`, `1.0`, `1.1`, `1.2`, `1` (end), `2`, `2.0`, `2` (end).
    - Numbers are 1, 2, 3, 4, 5, 2, 6, 7, 6.
    - Depths are 0, 0, 1, 1, 1, 0, 0, 1, 0.
    - `IsBlockEnd` is true only for the two end rows.
  - `Row_numbers_match_DisplayNumber`: for every non-end row of a three-level macro, `Number == MacroSummary.DisplayNumber(steps, Path)`.
  - `Empty_macro_has_no_rows`.
  - `Ten_thousand_steps_give_ten_thousand_rows`.

  **MacroSummaryTests**, `FormatDuration` with units `("ms", "dtk", "mnt", "jam", ',', '.')`, as one theory:

  | microseconds | text |
  |---|---|
  | 0 | `0 ms` |
  | 500 | `0,5 ms` |
  | 1_000 | `1 ms` |
  | 200_000 | `200 ms` |
  | 999_400 | `999,4 ms` |
  | 999_960 | `1 dtk` |
  | 1_000_000 | `1 dtk` |
  | 1_250_000 | `1,3 dtk` |
  | 1_500_000 | `1,5 dtk` |
  | 59_960_000 | `1 mnt` |
  | 125_400_000 | `2 mnt 5 dtk` |
  | 3_599_600_000 | `1 jam` |
  | 5_400_000_000 | `1 jam 30 mnt` |
  | 86_400_000_000 | `24 jam` |
  | 3_600_000_000_000_000 | `1.000.000 jam` |
  | long.MaxValue | `2.562.047.788 jam 1 mnt` |

  Also `FormatDuration_rejects_negative`, which expects `ArgumentOutOfRangeException`.

  Rounding rules:
  - Round half away from zero at each unit's precision:
    - 0,1 ms below one second;
    - 0,1 s below one minute;
    - whole seconds below one hour;
    - whole minutes above that.
  - If rounding reaches the next unit, use that unit.
  - Drop a zero part: write "1 mnt", not "1 mnt 0 dtk".
  - Integer arithmetic only. The `long.MaxValue` row proves the rounding cannot overflow.

- [ ] **Step 2: Run tests to verify they fail**

  Run: `dotnet test --filter "FullyQualifiedName~Editing|FullyQualifiedName~MacroSummaryTests"`
  Expected: build fails, because `StepTree`, `StepRows` and `FormatDuration` do not exist.

- [ ] **Step 3: Implement**
  - `StepTree.Insert` and `StepTree.Remove` rebuild only the lists along the path, using `new StepList(...)` and the block's `with { Steps = ... }`.
  - `StepRows.Build` is one recursive pass that keeps a running number, so it does not call `DisplayNumber` per row.

- [ ] **Step 4: Run tests to verify they pass**

  Run: the same filter.
  Expected: PASS.

- [ ] **Step 5: Gate**

  Run: `dotnet build` and `dotnet test`.
  Expected: 0 warnings, all tests pass.

### Task 2: MacroEditor (Core)

**Files:**
- Create: `src/Precisio.Core/Macros/Editing/MacroEditor.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/MacroEditorTests.cs`

**Interfaces:**
- Consumes: `StepTree` and `StepRows` from Task 1.
- Produces:
  ```csharp
  public sealed class MacroEditor
  {
      public const int UndoLimit = 1000;
      public MacroEditor(StepList steps);        // selects row 0, or -1 when empty
      public StepList Steps { get; }
      public IReadOnlyList<StepRow> Rows { get; } // rebuilt after every change
      public int Selected { get; }               // row index, or -1 only when Rows is empty
      public bool CanUndo { get; }
      public bool CanRedo { get; }
      public void Select(int row);               // ArgumentOutOfRangeException outside 0..Rows.Count-1
      // Each command returns false and changes nothing (no undo entry) when it cannot apply.
      public bool Add(MacroStep step);
      public bool Delete();
      public bool Duplicate();
      public bool MoveUp();
      public bool MoveDown();
      public bool Undo();
      public bool Redo();
  }
  ```
  6b will add `bool Replace(MacroStep step)` for the selected step, and 6c will add multi-row selection. Keep the edit history generic enough to take them: one entry is a list of primitive operations plus the selection before and after.

- [ ] **Step 1: Write the failing tests**

  Selection is checked by path and kind: `editor.Rows[editor.Selected]`.

  **Add:**
  - `New_editor_selects_the_first_row`, and `New_editor_on_empty_macro_selects_nothing` (expects -1).
  - `Add_with_nothing_selected_appends_at_top_level`.
  - `Add_goes_after_the_selected_action_at_its_level`: with `1.0` selected in `Wait; Repeat(2, Press F, Wait)`, `Add(Wait(5))` inserts at `1.1`.
  - `Add_on_a_block_header_becomes_its_first_step`: with header `1` selected, the step lands at `1.0`.
  - `Add_on_a_block_end_goes_after_the_block`: with the end row of `1` selected, the step lands at `2`.
  - `Add_selects_the_new_step`.
  - `Add_of_a_block_too_deep_is_refused`:
    - setup: eight nested `Repeat` blocks, with the innermost header selected;
    - `Add(Repeat(2))` returns false, `Steps` is unchanged, and `CanUndo` stays false;
    - `Add(Wait(1))` in the same place returns true.

  **Delete:**
  - `Delete_of_a_block_removes_its_steps`.
  - `Delete_on_a_block_end_deletes_the_block`.
  - `Delete_selects_what_takes_its_place`, as a theory:
    - the next sibling;
    - else the previous sibling's header;
    - else the parent block's header;
    - else -1 when the macro is now empty.

  **Duplicate:**
  - `Duplicate_inserts_a_copy_after_and_selects_it`.
  - `Duplicate_on_a_block_end_copies_the_block`.

  **Move up:**
  - `MoveUp_swaps_with_the_previous_action`.
  - `MoveUp_enters_the_previous_block_as_its_last_step`.
  - `MoveUp_from_a_first_step_leaves_the_block_before_it`.
  - `MoveUp_at_the_very_top_is_refused`.

  **Move down:**
  - `MoveDown_swaps_with_the_next_action`.
  - `MoveDown_enters_the_next_block_as_its_first_step`.
  - `MoveDown_from_a_last_step_leaves_the_block_after_it`.
  - `MoveDown_at_the_very_bottom_is_refused`.

  **Move, other cases:**
  - `Move_into_a_block_too_deep_is_refused`: a block of height 2 moving into a block at path length 7.
  - `Move_keeps_a_selected_end_row_on_the_moved_blocks_end_row`.

  **Undo and redo:**
  - `Undo_restores_steps_and_selection`. For each command (Add, Delete, Duplicate, MoveUp, MoveDown), `Steps` equals the value before the command, and the selected path and kind are restored.
  - `Redo_reapplies_with_the_selection_after`.
  - `A_new_edit_clears_redo`.
  - `Undo_keeps_at_most_UndoLimit_edits`: after 1.001 adds, exactly 1.000 `Undo()` calls return true, and the next returns false.
  - `Refused_commands_leave_no_undo_entry`.

- [ ] **Step 2: Run tests to verify they fail**

  Run: `dotnet test --filter "FullyQualifiedName~MacroEditorTests"`
  Expected: build fails, because `MacroEditor` does not exist.

- [ ] **Step 3: Implement `MacroEditor`**
  - Every command computes a short list of primitives, `Insert(at, step)` and `Remove(at, step)`, and applies them in order with `StepTree`.
  - The inverse of the list is the reversed list with each primitive swapped. Paths stay valid because primitives replay in the order they were made.
    - Example: moving a step at `[i]` down into the block at `[i+1]` is `Remove([i])` then `Insert([i, 0])`.
  - Rows are rebuilt after every applied list.
  - Selection is kept as path plus kind (`IsBlockEnd`) and mapped back to a row index.

- [ ] **Step 4: Run tests to verify they pass**

  Run: the same filter.
  Expected: PASS.

- [ ] **Step 5: Gate**

  Run: `dotnet build` and `dotnet test`.
  Expected: 0 warnings, all tests pass.

### Task 3: Step defaults, editor shortcuts, document restore (Core)

**Files:**
- Create: `src/Precisio.Core/Macros/Editing/StepDefaults.cs`, `src/Precisio.Core/Macros/Editing/EditorShortcuts.cs`
- Modify: `src/Precisio.Core/Macros/MacroDocument.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/StepDefaultsTests.cs`, `tests/Precisio.Core.Tests/Macros/Editing/EditorShortcutsTests.cs`, `tests/Precisio.Core.Tests/Macros/MacroDocumentTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  /// <summary>The step types of the Tambah langkah menu, in the design's order.</summary>
  public enum StepKind { Click, Scroll, Move, Key, TypeText, Wait, HoldFor, Repeat, HoldWhile }

  public static class StepDefaults
  {
      /// <param name="cursor">Where a new Gerak kursor step points: the cursor when it is added.</param>
      public static MacroStep Create(StepKind kind, ScreenPoint cursor);
      public static StepKind KindOf(MacroStep step); // MouseButtonStep → Click
  }

  public enum EditorCommand { AddStep, Delete, Duplicate, MoveUp, MoveDown, Undo, Redo, Save }
  public readonly record struct ShortcutModifiers(bool Ctrl, bool Shift, bool Alt);
  public static class EditorShortcuts
  {
      public static EditorCommand? Find(Key key, ShortcutModifiers modifiers);
  }

  public void MacroDocument.Restore(Macro macro, bool isDirty);
  ```

- [ ] **Step 1: Write the failing tests**

  **StepDefaultsTests**, `Create_gives_the_documented_default`, as a theory:

  | kind | step |
  |---|---|
  | Click | `ClickStep(Left, 1, null)` |
  | Scroll | `ScrollStep(Down, 3, null)` |
  | Move | `MoveStep(cursor)` |
  | Key | `KeyStep(KeyChord.Of(A), Press)` |
  | TypeText | `TypeTextStep("teks")` |
  | Wait | `WaitStep(1_000_000)` |
  | HoldFor | `HoldForStep(HeldKeys(Shift), 1_000_000)` |
  | Repeat | `RepeatStep(2, StepList.Empty)` |
  | HoldWhile | `HoldWhileStep(HeldKeys(Shift), StepList.Empty)` |

  Also `KindOf_maps_every_step_type`, including `MouseButtonStep` → `Click`.

  **EditorShortcutsTests**, `Find_maps_the_spec_shortcuts`, as a theory:

  | keys | command |
  |---|---|
  | Insert | AddStep |
  | Delete | Delete |
  | Ctrl+D | Duplicate |
  | Alt+Up | MoveUp |
  | Alt+Down | MoveDown |
  | Ctrl+Z | Undo |
  | Ctrl+Y | Redo |
  | Ctrl+S | Save |

  Also `Find_needs_exact_modifiers`. Each of these gives null: `D`, `Ctrl+Shift+D`, `Ctrl+Alt+Z`, `Up`, `Shift+Delete`.

  **MacroDocumentTests:**
  - `Restore_puts_back_macro_and_dirty_flag`: after `Change`, `Restore(original, isDirty: false)` gives back `Macro == original` and `IsDirty == false`.
  - With `isDirty: true`, the document stays dirty.

- [ ] **Step 2: Run tests to verify they fail**

  Run: `dotnet test --filter "FullyQualifiedName~StepDefaultsTests|FullyQualifiedName~EditorShortcutsTests|FullyQualifiedName~MacroDocumentTests"`
  Expected: build fails, because the types and `Restore` do not exist.

- [ ] **Step 3: Implement.**
  - Virtual-key codes: Insert 0x2D, Delete 0x2E, Up 0x26, Down 0x28, A 0x41, D 0x44, S 0x53, Y 0x59, Z 0x5A, Shift 0x10.
  - Use `Key` from `Precisio.Core.Input`.

- [ ] **Step 4: Run tests to verify they pass**

  Run: the same filter.
  Expected: PASS.

- [ ] **Step 5: Gate**

  Run: `dotnet build` and `dotnet test`.
  Expected: 0 warnings, all tests pass.

### Task 4: Shared drawing for a second window (App)

**Files:**
- Create:
  - `src/Precisio.App/Ui/ButtonPainter.cs`, holding `DrawButton`, `PaintButton` and `PaintCenteredLabel` moved from `MainWindow.Drawing.cs`;
  - `src/Precisio.App/Ui/WindowTheme.cs`, holding `ApplyTitleBarTheme` and `IsColorSchemeChange` moved from `MainWindow.cs`.
- Modify:
  - `src/Precisio.App/Ui/Controls.cs`: add `ButtonKind.Secondary` and `ButtonKind.Ghost`;
  - `src/Precisio.App/Ui/Fonts.cs`: add `Title` and `TinyStrong`;
  - `src/Precisio.App/Ui/Canvas.cs`: add `Arc`;
  - `src/Precisio.App/NativeMethods.txt`;
  - `MainWindow.cs` and `MainWindow.Drawing.cs`, which call the moved code.

**Interfaces:**
- Produces:
  ```csharp
  internal static unsafe class ButtonPainter
  {
      public static void Draw(DRAWITEMSTRUCT* item, OwnerButton button, Palette palette, Fonts fonts, uint dpi);
  }
  internal static unsafe class WindowTheme
  {
      public static void ApplyTitleBar(HWND hwnd, Palette palette);
      public static bool IsColorSchemeChange(LPARAM lParam);
  }
  // ButtonKind.Secondary: fill Secondary, ink Foreground, hint MutedForeground (the editor's Simpan).
  // ButtonKind.Ghost: no fill or border; ink Foreground, or DestructiveText when Danger (Hapus); pressed fill Muted.
  // Fonts.Title: 16 px Semibold (inspector title). Fonts.TinyStrong: 11 px Semibold (the "LANGKAH 5" eyebrow).
  public void Canvas.Arc(RECT bounds, float startDegrees, float sweepDegrees, float width, Rgb color); // GdipDrawArc
  ```
- `NativeMethods.txt` gains these names, for this task and Tasks 5–6:
  - `GdipDrawArc`
  - `GetAncestor`
  - `GetKeyState`
  - `SetScrollInfo`, `GetScrollInfo`, `SCROLLINFO`
  - `SetWindowTheme`
  - `MessageBeep`
  - `MINMAXINFO`
  - `SetCapture`, `ReleaseCapture`

  CsWin32 reports a wrong name as a warning, so the build fails if one is misspelled.

- [ ] **Step 1: Capture the "before" screenshots**

  Run the existing screenshot script for the main window, on both tabs and in light and dark mode. Save the PNGs in the scratchpad. These are the reference for "nothing changed".

- [ ] **Step 2: Move the code and add the new kinds, fonts and `Arc`**

  This step only moves code; behaviour stays the same.

- [ ] **Step 3: Verify**
  - Run: `dotnet build` and `dotnet test`. Expected: 0 warnings, all tests pass.
  - Take the same screenshots again and compare. Expected: the main window is unchanged, pixel for pixel, on both tabs and in both themes.

### Task 5: Editor window with the virtual list (App)

**Files:**
- Create:
  - `src/Precisio.App/Editor/IEditorHost.cs`
  - `src/Precisio.App/Editor/EditorWindow.cs`: messages, commands, title
  - `src/Precisio.App/Editor/EditorWindow.Drawing.cs`: layout, toolbar, panes, inspector header
  - `src/Precisio.App/Editor/StepListView.cs`
  - `src/Precisio.App/StepText.cs`
- Modify:
  - `MainWindow.Macro.cs`, `MainWindow.MacroLayout.cs` and `MainWindow.cs`: the "Edit langkah…" button, opening the editor, and the host;
  - `Program.cs`: routing keys to the root window;
  - `Resources/Strings.resx`.

**Interfaces:**
- Consumes: `MacroEditor`, `StepRow`, `StepDefaults.KindOf`, `MacroSummary.FormatDuration`, `ButtonPainter`, `WindowTheme`.
- Produces:
  ```csharp
  internal interface IEditorHost
  {
      MacroDocument Document { get; }
      /// <summary>Saves like the Macro tab's Simpan, with dialogs owned by <paramref name="owner"/>.</summary>
      bool Save(HWND owner);
      /// <summary>The document's macro or dirty flag changed: refresh the Macro tab.</summary>
      void DocumentChanged();
      /// <summary>Runs a dialog or menu; counts as modal for the F6/F9 guard.</summary>
      T Modal<T>(Func<T> show);
      void EditorClosed();
  }

  internal sealed partial class EditorWindow : Window
  {
      public static EditorWindow Open(HWND owner, IEditorHost host); // registers its classes once
      /// <summary>The editor in front, for the message loop; null when none is open.</summary>
      public static EditorWindow? Current { get; }
      public void Activate();
      /// <returns>false if the user chose Batal.</returns>
      public bool Close();
      /// <summary>Handles an editor shortcut aimed at this window; Task 6 fills in the commands.</summary>
      public static bool TranslateShortcut(MSG* message);
  }

  internal sealed class StepListView // child window, class "Precisio.StepList", WS_TABSTOP | WS_VSCROLL
  {
      public StepListView(HWND parent, MacroEditor editor, Action selectionChanged);
      public void Refresh();          // after any edit: rebuild offsets, keep selection visible, repaint
      public void SetTheme(Palette palette, Fonts fonts, uint dpi);
  }
  ```
- Program loop: `if (EditorWindow.TranslateShortcut(&msg)) continue;`, then `IsDialogMessage(GetAncestor(msg.hwnd, GA_ROOT), &msg)` in place of `IsDialogMessage(window.Handle, …)`. The `IsOwnSyntheticClick` filter stays first.

**Layout** (design "Editor Macro / Blok (ID)"; client area 760 × 572):
- **Toolbar:** 58 high, padding 10 / 16.
  - Tambah langkah: Primary, hint "Ins", on the left.
  - Simpan: Secondary, hint "Ctrl+S", on the right.
  - Buttons are 36 high and as wide as label + hint + 32.
- **Line:** a 1 px `Border` line under the toolbar.
- **List pane:** padding 12 / 16.
  - Header row, 28 high: "Langkah" in `BodyStrong`, with the summary on the right in `Small`, `MutedForeground`.
  - Below it, the `StepListView` fills the pane.
- **Divider:** a 1 px `Border` line between the panes.
- **Inspector pane:** 382 wide, padding 16 / 20.
  - With a row selected:
    - the eyebrow "LANGKAH n" in `TinyStrong`, `MutedForeground`;
    - the title in `Title`, 2 px below the eyebrow;
    - 20 px gap, then a 1 px `Border` separator;
    - 20 px gap, then Duplikat (Outline, hint "Ctrl+D") and Hapus (Ghost Danger, hint "Del"), 36 high with 8 px between them.
  - With nothing selected: `EditorInspectorEmpty` in `Small`, `MutedForeground`.
- **Rows** (each followed by a 2 px gap):
  - A step row is 48 high with padding 8. Within it, in order:
    - the number column, right-aligned, `Small`, `MutedForeground`, and as wide as the widest number (16 minimum);
    - 12 px gap;
    - one rail slot of 36 px per depth level, each with a 1 px `Border` line down the slot's centre;
    - a 32 × 32 icon chip, `Muted` fill, radius 6, holding a 16 px line icon in `Foreground`;
    - 12 px gap;
    - the title (`Body`) and an optional subtitle (`Small`, `MutedForeground`) stacked; a title with no subtitle is centred vertically;
    - the duration, right-aligned, `Small`, `MutedForeground`.
  - A block-end row is 28 high. Its label sits where the chip would be, in `Small`, `MutedForeground`, with an "└" corner drawn as two lines in the block's rail slot.
  - The selected row has a `Muted` fill, radius 8, and its chip turns `Background`. When the list has focus, it also gets a 2 px `Ring` stroke.
- **Icons:** drawn with `Canvas` lines, circles and `Arc`, stroke 1,5 px. The builder chooses the exact strokes. One per kind:
  - Wait: a clock;
  - Ulangi: a circular arrow;
  - Tombol keyboard: a keyboard;
  - Tahan selama and Tahan sambil: a down arrow onto a bar;
  - Klik: a mouse;
  - Scroll: a vertical double arrow;
  - Gerak kursor: a pointer arrow;
  - Ketik teks: a "T".
- **Empty list:**
  - `EditorEmptyTitle` in `BodyStrong`, centred;
  - `EditorEmptyHelp` below it in `Small`, `MutedForeground`, wrapped;
  - 52 px below the header.

**Text** (`StepText`; examples from the design; key names are `Key.Name` joined with "+"; coordinates are invariant integers):

| step | title | subtitle | right |
|---|---|---|---|
| Wait | `Wait` | — | duration |
| ClickStep | `Klik kiri` | `sekali di (412, 318)` / `ganda di posisi kursor` | — |
| MouseButtonStep | `Klik kiri` | `turun di (x, y)` / `naik di posisi kursor` | — |
| ScrollStep | `Scroll bawah` | `3 tik di posisi kursor` | — |
| MoveStep | `Gerak kursor` | `ke (x, y)` | — |
| KeyStep | `Tombol Ctrl+S` | `tekan` / `tahan` / `lepas` | — |
| HoldForStep | `Tahan W` / `Tahan klik kiri` | `selama 2 dtk` | duration |
| TypeTextStep | `Ketik teks` | the text in quotes, line breaks shown as spaces, cut with an ellipsis | — |
| RepeatStep | `Ulangi 5 kali` / `Ulangi terus` | `3 langkah` | the block's total, `terus`, or blank when 0 |
| HoldWhileStep | `Tahan Shift sambil` | `1 langkah` | the block's total, or blank when 0 |
| end of RepeatStep | `akhir ulangi` | | |
| end of HoldWhileStep | `lepas Shift` / `lepas klik kiri` | | |

- The inspector title is the type name from the menu, such as "Tahan selama".
- For a block-end row, the inspector shows the block's number and the end label, capitalised.
- **List header summary:** `7 langkah · total 12 dtk`, or `7 langkah · terus` when the macro contains a "repeat forever".
- **Window title:** "Editor Macro · {file name or Tanpa judul}", plus " • belum disimpan" when `IsDirty || Path is null`. It is set with `SetWindowText`.
- **List window text:** when the selection changes, the list's own window text becomes "{number}. {title}, {subtitle}", so a screen reader reads the focused row.

**New `Strings.resx` keys** (Indonesian values):

| Key | Value |
|---|---|
| MacroEdit | Edit langkah… |
| EditorTitle | Editor Macro |
| EditorUnsaved | belum disimpan |
| EditorAddStep | Tambah langkah |
| EditorDuplicate | Duplikat |
| EditorDelete | Hapus |
| EditorSteps | Langkah |
| EditorSummary | {0} langkah · total {1} |
| EditorSummaryForever | {0} langkah · terus |
| EditorEmptyTitle | Belum ada langkah |
| EditorEmptyHelp | Tekan Tambah langkah (Ins) untuk menyusun macro. |
| EditorInspectorEmpty | Langkah yang dipilih tampil di sini. |
| EditorStepNumber | LANGKAH {0} |
| StepKindClick | Klik mouse |
| StepKindScroll | Scroll |
| StepKindMove | Gerak kursor |
| StepKindKey | Tombol keyboard |
| StepKindTypeText | Ketik teks |
| StepKindWait | Wait |
| StepKindHoldFor | Tahan selama |
| StepKindRepeat | Ulangi |
| StepKindHoldWhile | Tahan sambil |
| RowClick | Klik {0} |
| RowButtonLeft, RowButtonRight, RowButtonMiddle, RowButtonX1, RowButtonX2 | kiri, kanan, tengah, X1, X2 |
| RowOnce, RowTwice | sekali, ganda |
| RowButtonDown, RowButtonUp | turun, naik |
| RowAt | di ({0}, {1}) |
| RowAtCursor | di posisi kursor |
| RowScroll | Scroll {0} |
| RowScrollUp, RowScrollDown, RowScrollLeft, RowScrollRight | atas, bawah, kiri, kanan |
| RowTicks | {0} tik |
| RowMoveTo | ke ({0}, {1}) |
| RowKey | Tombol {0} |
| RowKeyPress, RowKeyDown, RowKeyUp | tekan, tahan, lepas |
| RowHold | Tahan {0} |
| RowHoldMouse | klik {0} |
| RowHoldFor | selama {0} |
| RowRepeatTimes | Ulangi {0} kali |
| RowRepeatForever | Ulangi terus |
| RowHoldWhile | Tahan {0} sambil |
| RowStepCount | {0} langkah |
| RowForever | terus |
| RowEndRepeat | akhir ulangi |
| RowEndHold | lepas {0} |
| DurationMs, DurationSeconds, DurationMinutes, DurationHours | ms, dtk, mnt, jam |
| DecimalSeparator, GroupSeparator | `,`, `.` (first character used) |

Change `MacroNoneHelp` to "Buat macro dengan Baru, atau buka file .precisio."

**List behaviour:**
- **Offsets and hit-testing:** row top offsets are recomputed on `Refresh` (one int per row). Hit-testing uses binary search.
- **Scrolling:**
  - Scrolling is by pixels, with `SetScrollInfo`.
  - One wheel notch moves three step rows: 150 design px.
  - Keyboard: ↑/↓ move by one row, Home/End to the first and last row, PageUp/PageDown by a page.
  - The selection always scrolls into view.
- **Painting:** paint off-screen and copy once, drawing only rows that intersect the update rectangle.
- **Messages:**
  - `WM_GETDLGCODE` returns `DLGC_WANTARROWS` (0x0001; add it to `Native`).
  - A click selects the row and takes focus.
- **Scrollbar theme:** `SetWindowTheme(list, "DarkMode_Explorer", null)` when the palette is dark; `null` theme names when light.

**Window behaviour:**
- **Styles:** `WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN`, owned by the main window.
- **Size:** `WM_GETMINMAXINFO` sets the minimum to the initial size. `WM_SIZE` re-lays out.
- **Theme and DPI:** `WM_DPICHANGED` and `WM_SETTINGCHANGE` (colour scheme) behave as in the main window.
- **Closing:** `WM_CLOSE` calls `Close()`. In this task, `Close()` destroys the window without asking; Task 6 adds the prompt.
- **Main window:** Edit langkah… (Outline) joins the Macro tab's file row: Baru, Buka…, Simpan, Edit langkah….
  - All four sit in one row with 8 px gaps.
  - Each is as wide as its label plus an equal share of the remaining width.
  - It is enabled whenever no run is active, and opens the editor, or activates the open one.

- [ ] **Step 1: Strings and `StepText`**
  - Add the keys above.
  - Write `StepText` with these methods:
    - `Title(StepRow)`
    - `Subtitle(StepRow)`
    - `Duration(StepRow)`
    - `KindName(StepKind)`
    - `Summary(StepList)`
  - `DurationUnits` is built from the resx values.

- [ ] **Step 2: `StepListView` and `EditorWindow`**
  - Build both, opening read-only: the list, selection, keyboard and scroll work, but the command buttons do nothing yet.
  - Wire Edit langkah… and the `IEditorHost` implementation in `MainWindow`. `Save(HWND owner)` is `SaveMacro` with dialogs owned by `owner`, and `Modal` is the existing `Modal`.
  - Route keys in `Program.cs`.

- [ ] **Step 3: Verify**
  - Run: `dotnet build` and `dotnet test`. Expected: 0 warnings, all tests pass.
  - Run the app, open `scratchpad\macros\notepad-abc.precisio` and `tahan-shift.precisio`, then click Edit langkah… with `BM_CLICK`. Screenshot the editor in light and dark mode.
    - Expected: it matches "Editor Macro / Blok (ID)", without the hidden buttons, the grip and the settings.
  - With an empty macro, the editor matches "Editor Macro / Kosong (ID)", using the 6a texts.
  - Keyboard check (Review Focus 5), manual:
    - Tab from Tambah to the list, to Duplikat, to Hapus, to Simpan;
    - ↓ and End move the selection, which stays visible;
    - the list shows the focus ring.

### Task 6: Editing commands, saving and closing (App)

**Files:**
- Modify: `src/Precisio.App/Editor/EditorWindow.cs`, `src/Precisio.App/Editor/StepListView.cs`, `MainWindow.Macro.cs`, `MainWindow.cs`

**Interfaces:**
- Consumes: `MacroEditor` commands, `StepDefaults.Create`, `EditorShortcuts.Find`, `MacroDocument.Restore`, `IEditorHost`.

**Behaviour:**
- **Tambah:**
  - The Tambah button and `Ins` open the popup menu, anchored under the Tambah button.
  - Menu items: Klik mouse, Scroll, Gerak kursor, Tombol keyboard, Ketik teks, separator, Wait, Tahan selama, separator, Ulangi, Tahan sambil.
  - The choice is `StepDefaults.Create(kind, GetCursorPos())`, then `editor.Add`.
- **Duplikat and Hapus:**
  - The Duplikat and Hapus buttons, `Ctrl+D` and `Del` call `Duplicate` and `Delete`.
  - `Alt+↑/↓` call `MoveUp`/`MoveDown`; `Ctrl+Z`/`Ctrl+Y` call `Undo`/`Redo`; `Ctrl+S` saves.
  - When a command returns false, call `MessageBeep(MB_OK)`.
- **Shortcut routing:** `TranslateShortcut` acts only on `WM_KEYDOWN`/`WM_SYSKEYDOWN` whose root window is this editor.
  - Modifiers come from `GetKeyState`: Ctrl `0x11`, Shift `0x10`. Alt is `WM_SYSKEYDOWN` with bit 29 of lParam.
  - Ignore key repeats only for `Ctrl+S`. Held `Del` or `Alt+↓` repeat, like in a text editor.
- **After every applied command:**
  - call `host.Document.Change(new Macro(editor.Steps))` and then `host.DocumentChanged()`;
  - call `list.Refresh()`, then update the title and the inspector.
- **Save:**
  - `host.Save(Handle)`.
  - On success, the "original" the editor reverts to becomes the saved macro, with dirty false.
- **Close** (`Close()`, the close box, and the main window's `WM_CLOSE`):
  - If `Document.Macro` differs from the original, ask Ya / Tidak / Batal through `host.Modal`, using `UnsavedTitle` and `UnsavedBody`.
    - Ya: save, and close only if the save succeeded.
    - Tidak: `Document.Restore(original, originalDirty)`, `DocumentChanged()`, then close.
    - Batal: stay open, return false.
  - If `Document.Macro` equals the original (for example, everything was undone), close without asking. Call `Document.Restore(original, originalDirty)` first, so the Macro tab is not left marked as changed.
  - On destroy, call `host.EditorClosed()`.
- **MainWindow:**
  - `WM_CLOSE` first runs `if (_editor is { } e && !e.Close()) return default;`.
  - Baru does `ConfirmDiscard`, then `SetDocument(New)`, then opens the editor.
  - While `_editor` is open, Baru and Buka… are disabled in `UpdateEnabledState`.

- [ ] **Step 1: Implement the behaviour above.**

- [ ] **Step 2: Verify with a script** (BM_CLICK on Precisio's buttons and PostMessage only)
  - Run: `dotnet build` and `dotnet test`. Expected: 0 warnings, all tests pass.
  - **Adding:** open an empty macro in the editor and post `WM_KEYDOWN VK_INSERT` to the list. The menu opens; dismiss it with `WM_CANCELMODE`.
    - Then add steps through the menu's command path.
    - Expected: the Macro tab's file card shows the new step count, and Simpan becomes enabled.
  - **Hapus and Duplikat:** click them with `BM_CLICK`.
    - Expected: the list and the tab's count change.
  - **Review Focus 3:** focus the main window's repeat-count field and post `WM_KEYDOWN VK_DELETE`.
    - Expected: the field is edited and the macro keeps its step count.
  - **Closing:** post `WM_CLOSE` to the editor after a change, and answer the message box by posting to it.
    - Tidak: the tab's step count is back to the opened file's.
    - Batal: the editor stays open.
    - Ya on a file with a path: the file on disk changes, and `MacroFile.Read` returns the edited macro.
  - **Review Focus 1:** post `WM_CLOSE` to the main window with the editor open and changed.
    - Expected: the same prompt; Batal keeps both windows open.
  - **Manual, real keys** (after no other app is in front; listed for the owner if not run): `Ctrl+Z`, `Ctrl+Y`, `Alt+↑/↓` and `Ctrl+S`. They are posted messages without real modifier state, so a script cannot test them.
  - **Review Focus 4, manual:** switch Windows between light and dark with the editor open. Expected: it repaints in the new palette and keeps the selection.

### Task 7: Measure, publish, document

**Files:**
- Modify: `CLAUDE.md`

- [ ] **Step 1: Large file (Review Focus 2)**
  - Open `scratchpad\macros\sepuluh-ribu.precisio` and open the editor.
  - Scroll with `WM_MOUSEWHEEL`, then `End`, then add and delete at the last row. Time each with `Stopwatch` around `SendMessage` in the script.
    - Expected: each takes under 100 ms.
  - Measure private RAM before opening the editor, with the editor open, and after closing it.
    - Expected: the editor adds less than 3 MB.
    - Expected: CPU is 0% while the editor sits idle.

- [ ] **Step 2: Publish**

  Run `dotnet publish src/Precisio.App -c Release -r win-x64` in the MSVC environment.
  Expected: only the known ILCompiler pin warning; no IL2xxx/IL3xxx warnings.

- [ ] **Step 3: Update CLAUDE.md**
  - The Macro tab line gains "Edit langkah…".
  - The progress line says the editor is in progress: 6a done, with 6b (settings) and 6c (Bungkus, multi-select, folding, drag, Uji putar) still to come.

- [ ] **Step 4: Gate**

  Run: `dotnet build` and `dotnet test`.
  Expected: 0 warnings, all tests pass.
