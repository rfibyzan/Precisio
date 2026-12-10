# Custom Title Bar Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the Windows caption of the main window and the macro editor with a 40 px title bar drawn by Precisio. Its parts:
- a logo and the window's title;
- Pin, Minimize and Close on the main window, and Minimize and Close on the editor.

Every native window behaviour stays: drag, snap, resize, menu, shadow and rounded corners.

**Architecture:**
- The window keeps its native frame and style. `WM_NCCALCSIZE` removes only the caption: the top edge of the client area stays where the window's top edge is, and the other three sides keep their native frame.
- One App class, `Ui/TitleBar`, owns the shared parts:
  - the non-client messages;
  - painting the bar;
  - the owner-drawn title buttons, with hover, tooltips and accessible names.
- The decision of which area a point in the bar belongs to is pure logic in Core, `TitleBarHitTest`, and is unit-tested.

**Tech Stack:** C# 12, .NET 8, CsWin32 (`allowMarshaling: false` in the App), GDI/GDI+ through `Ui/Canvas`, Common Controls 6 tooltips, xUnit, FluentAssertions 7.2.0.

**Spec:** `docs/superpowers/specs/2026-12-11-custom-title-bar-design.md` (approved 2026-12-11).

Design: `docs/design/Precisio-UI.figcraft`. Relevant parts:
- the `TitleBar` frames of "Auto Clicker / Siap (ID)" and "Editor Macro / Blok (ID)";
- the component `TitleButton/Settings`.

CLAUDE.md applies throughout.

## Global Constraints

- **UI text:**
  - All UI text comes from `Resources/Strings.resx`.
  - `Strings.en.resx` does not exist yet (it arrives in part 5), so new keys go into `Strings.resx` only.
- **Visuals:**
  - Colours come from `Palette` tokens only.
  - Font weights are Regular (400) and Semibold (600) only.
  - Lengths are 96-DPI design pixels passed through `Scale.By`.
- **No new libraries:**
  - Win32 through CsWin32 only.
  - New API names go in `src/Precisio.App/NativeMethods.txt`. A name CsWin32 does not know is a warning, and warnings are errors: use the name it suggests.
- **Platforms:**
  - Windows 10 1809 and later.
  - Behaviour that differs on Windows 11 is gated with `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)`.
- **Builds:**
  - `TreatWarningsAsErrors` is on.
  - The AOT publish stays free of IL2xxx/IL3xxx warnings.
- **No git:** this folder is not a git repository. Wherever a task would commit, run `dotnet build` and `dotnet test` instead; both must be clean.
- **Scripted checks:**
  - Check scripts may click Precisio's own controls (`BM_CLICK`) and post or send messages to Precisio's windows (`WM_NCHITTEST`, `WM_SYSCOMMAND`).
  - They must never call `SendInput` or `keybd_event`.

## Decisions this plan makes (owner may overrule)

1. **Only the caption is removed.**
   - `WM_NCCALCSIZE` lets `DefWindowProc` compute the frame, then puts the top edge back. Left, right and bottom keep their native frame on both windows.
   - DefWindowProc's own hit-test keeps handling those three edges. `TitleBarHitTest` handles only points in the client area.
   - On Windows 10 that leaves only the top border missing, so the title bar draws a 1 px `Border` line at its top edge, and only there. The spec said "four sides". Windows already draws the other three, and drawing them twice would make them 2 px.
2. **The ⚙ button is not created in this plan.**
   - `TitleButtons.Settings` exists in the enum, and part 2 passes it when the Settings window exists.
   - "Hidden" therefore means "not created", so the button never takes a Tab stop.
3. **Pin's accessible name carries its state.** Its window text (which Narrator reads) and its tooltip are `TitlePinOn` "Selalu di atas: aktif" or `TitlePinOff` "Selalu di atas: nonaktif".
4. **Hover tracking:** each title button is subclassed with `SetWindowSubclass`. The subclass procedure calls `TrackMouseEvent(TME_LEAVE)` on `WM_MOUSEMOVE`, and clears the hot button on `WM_MOUSELEAVE`.
5. **Corner grab:** on the top edge of a resizable window, a point within `2 × resize border` of the left or right side is a corner (`TopLeft`/`TopRight`), like the native frame's larger corners.
6. **The editor's title text:** "Editor Macro", Semibold 14; then, 8 px after it, the detail "isi-formulir.precisio • belum disimpan", Regular 12 in `MutedForeground`.
   - The detail is cut with an ellipsis (`DT_END_ELLIPSIS`) where it would reach the buttons.
   - The design drops the "·" that `SetWindowText` uses. The taskbar text stays as it is.

## Review Focus

1. **Editor maximized**, by double-click on the bar, by `Win+↑`, and by dragging to the top of the screen. Expect:
   - the bar fully visible at the top of the screen;
   - no top-edge resize;
   - the content not cut off at any side.
   Covered by the Task 1 test `Maximized_window_has_no_top_edge` and the Task 3 manual check.
2. **Resizing the editor from the top edge and the top corners.** Expect the resize cursor and a resize, not a drag. Covered by the Task 1 edge and corner tests and the Task 3 scripted `WM_NCHITTEST` check.
3. **Moving a window to a monitor with another scale (100% ↔ 150%).** Expect:
   - the bar to stay 40 design px;
   - the buttons to stay square;
   - the main window to resize to its content again.
   Covered by the Task 2 and Task 3 manual checks.
4. **Title buttons while the clicker or a macro runs.** Expect:
   - Close to stop the run and close, as today;
   - Minimize to keep it running;
   - `Esc` to still stop it while the window is minimized.
   Covered by the Task 2 manual check.
5. **Keyboard only.** Expect:
   - Tab to reach Pin, Minimize and Close first, with a focus ring;
   - Space to press them;
   - `Alt+Space` to open the system menu;
   - Narrator to read "Selalu di atas: aktif" after Pin is pressed.
   Covered by the Task 2 manual check.

---

### Task 1: Title bar hit-test (Core)

**Files:**
- Create: `src/Precisio.Core/Windowing/TitleBarHitTest.cs`
- Test: `tests/Precisio.Core.Tests/Windowing/TitleBarHitTestTests.cs`

**Interfaces:**
- Produces, in namespace `Precisio.Core.Windowing`:
  ```csharp
  public enum WindowArea { Client, Caption, Top, TopLeft, TopRight }

  public static class TitleBarHitTest
  {
      /// <summary>Which part of the window a point in its client area is in.</summary>
      /// <param name="x">Client coordinates, physical pixels.</param>
      /// <param name="y">Client coordinates, physical pixels.</param>
      /// <param name="width">Client width, physical pixels.</param>
      /// <param name="titleBarHeight">Title bar height, physical pixels.</param>
      /// <param name="resizeBorder">Height of the top resize band, physical pixels; corners are twice as wide.</param>
      /// <param name="resizable">Whether the window can be resized.</param>
      /// <param name="maximized">Whether the window is maximized.</param>
      public static WindowArea Classify(int x, int y, int width, int titleBarHeight, int resizeBorder,
          bool resizable, bool maximized);
  }
  ```
  Title buttons are child windows, so their points never reach the parent's hit-test. `Classify` does not know about them.

- [ ] **Step 1: Write the failing tests.** Use width 760, title bar 40 and border 8 unless a test says otherwise.
  - `Point_in_title_bar_is_caption`: (300, 20), resizable → `Caption`.
  - `Point_below_title_bar_is_client`: (300, 40) → `Client`; (300, 39) → `Caption`.
  - `Top_band_of_resizable_window_is_top_edge`: (300, 0) and (300, 7) → `Top`; (300, 8) → `Caption`.
  - `Top_corners_are_twice_the_border_wide`:
    - (0, 0) and (15, 3) → `TopLeft`;
    - (16, 3) → `Top`;
    - (759, 0) and (744, 3) → `TopRight`;
    - (743, 3) → `Top`.
  - `Fixed_size_window_has_no_top_edge`: (300, 0) and (0, 0) with `resizable: false` → `Caption`.
  - `Maximized_window_has_no_top_edge`: (300, 0) with `resizable: true, maximized: true` → `Caption`.
  - `Scaled_values_are_used_as_given`: width 1140, bar 60, border 12, point (570, 59) → `Caption`; (570, 11) → `Top`.

- [ ] **Step 2: Run them to see them fail**

  Run: `dotnet test --filter "FullyQualifiedName~TitleBarHitTestTests"`
  Expected: build error, `TitleBarHitTest` not defined.

- [ ] **Step 3: Implement `TitleBarHitTest.Classify`** in `src/Precisio.Core/Windowing/TitleBarHitTest.cs`, with XML docs as above.

- [ ] **Step 4: Run them to see them pass**

  Run: `dotnet test --filter "FullyQualifiedName~TitleBarHitTestTests"`
  Expected: all pass.

- [ ] **Step 5: Gate**

  Run `dotnet build` and `dotnet test`. Expected: 0 warnings, all tests pass.

---

### Task 2: `TitleBar` component and the main window

**Files:**
- Create: `src/Precisio.App/Ui/TitleBar.cs`
- Modify:
  - `src/Precisio.App/NativeMethods.txt`
  - `src/Precisio.App/Resources/Strings.resx`
  - `src/Precisio.App/MainWindow.cs`
  - `src/Precisio.App/MainWindow.Drawing.cs`
  - `src/Precisio.App/MainWindow.MacroLayout.cs` (only if its `y` origin needs the offset)
- Test: manual and scripted checks below. The App has no unit-test project; the geometry logic was tested in Task 1.

**Interfaces:**
- Consumes: `TitleBarHitTest.Classify`, `WindowArea` (Task 1); `Canvas`, `Palette`, `Fonts`, `Scale`, `Native.BS_OWNERDRAW`, and the `ODS_*` constants (existing).
- Produces, in namespace `Precisio.App.Ui`:
  ```csharp
  [Flags]
  internal enum TitleButtons { None = 0, Settings = 1, Pin = 2, Minimize = 4, Close = 8 }

  internal sealed unsafe class TitleBar
  {
      /// <summary>Height in 96-DPI design pixels.</summary>
      public const int Height = 40;

      /// <summary>
      /// Creates the buttons as children of <paramref name="window"/>, in the order Settings, Pin, Minimize, Close.
      /// Construct it before the window's other controls, because creation order is the Tab order.
      /// </summary>
      /// <param name="firstId">Control id of the first button; the others follow. Use 50.</param>
      /// <param name="onButton">Called for Settings and Pin. TitleBar handles Minimize and Close itself.</param>
      public TitleBar(HWND window, TitleButtons buttons, bool resizable, int firstId, Action<TitleButtons> onButton);

      public string Title { get; set; }      // Semibold 14, Foreground
      public string? Detail { get; set; }    // Regular 12, MutedForeground, ellipsis
      public bool Pinned { get; set; }       // Pin look plus its accessible text and tooltip; repaints the button

      /// <summary>The bar's bottom in client pixels: Scale.By(Height, dpi).</summary>
      public int Bottom(uint dpi);

      /// <summary>Places the buttons: right padding 6, size 28, gap 2, centred vertically.</summary>
      public void Layout(int clientWidth, uint dpi);

      /// <summary>
      /// Paints the bar into the window's buffer: background, the bottom line, the Windows 10 top line,
      /// logo, title and detail. Text is MutedForeground while the window is inactive.
      /// </summary>
      public void Paint(ref Canvas canvas, int clientWidth, Palette palette, Fonts fonts, uint dpi);

      /// <summary>Paints one of the bar's buttons for WM_DRAWITEM; false when the item is not one of them.</summary>
      public bool TryDrawItem(DRAWITEMSTRUCT* item, Palette palette, Fonts fonts, uint dpi);

      /// <summary>Handles WM_COMMAND from a bar button; false when the id is not one of them.</summary>
      public bool TryCommand(int id);

      /// <summary>
      /// Handles WM_NCCALCSIZE, WM_NCHITTEST and WM_ACTIVATE (repaints the bar for the active and inactive look);
      /// false lets the window handle the message.
      /// </summary>
      public bool TryHandleMessage(uint message, WPARAM wParam, LPARAM lParam, out LRESULT result);

      /// <summary>Repaints the bar and its buttons, after a theme or palette change.</summary>
      public void Invalidate();
  }
  ```
- New `Strings.resx` keys:
  - `TitleMinimize` "Minimize";
  - `TitleClose` "Tutup";
  - `TitlePinOn` "Selalu di atas: aktif";
  - `TitlePinOff` "Selalu di atas: nonaktif".

- [ ] **Step 1: Add the API names** to `NativeMethods.txt` under a `// Title bar` heading. Build to see which names CsWin32 accepts, and fix any it rejects.
  - `GetSystemMetricsForDpi`
  - `IsZoomed`
  - `NCCALCSIZE_PARAMS`
  - `SetWindowSubclass`, `DefSubclassProc`, `RemoveWindowSubclass`
  - `TrackMouseEvent`
  - `TTTOOLINFOW`, `TOOLTIPS_CLASS`, `TTM_ADDTOOLW`, `TTM_UPDATETIPTEXTW`
  - `TTF_*`, `TTS_*`
  - `HTCAPTION`, `HTCLIENT`, `HTTOP`, `HTTOPLEFT`, `HTTOPRIGHT`
  - `SM_CYFRAME` and `SM_CXPADDEDBORDER`, or the `SYSTEM_METRICS_INDEX` values

  Run: `dotnet build`. Expected: 0 warnings.

- [ ] **Step 2: Non-client messages in `TitleBar.TryHandleMessage`**
  - **`WM_NCCALCSIZE`** with `wParam` TRUE:
    - Save `rgrc[0].top`, call `DefWindowProc`, then restore `top`.
    - When `IsZoomed`, add `GetSystemMetricsForDpi(SM_CYFRAME) + GetSystemMetricsForDpi(SM_CXPADDEDBORDER)` to `top`, so the bar is not pushed off the screen.
    - Return 0.
  - **`WM_NCHITTEST`:**
    - Call `DefWindowProc` first. Anything other than `HTCLIENT` is returned unchanged; these are the side and bottom edges.
    - For `HTCLIENT`, convert the point to client coordinates and call `Classify`. The resize band is `GetSystemMetricsForDpi(SM_CYFRAME) + GetSystemMetricsForDpi(SM_CXPADDEDBORDER)`.
    - Map the result: `Caption` → `HTCAPTION`, `Top` → `HTTOP`, `TopLeft` → `HTTOPLEFT`, `TopRight` → `HTTOPRIGHT`, `Client` → `HTCLIENT`.
  - **`WM_ACTIVATE`:**
    - Store whether the window is active: the low word of `wParam` is not `WA_INACTIVE`. `Paint` and the buttons read this value.
    - Invalidate the bar's rectangle and the buttons.
    - Return false, so the window still sees the message.
  - **After construction:** call `SetWindowPos(SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER)` once, so the new frame applies.

- [ ] **Step 3: Buttons**
  - Create each button with `BUTTON`, `WS_TABSTOP | BS_OWNERDRAW`. Its window text is its accessible name:
    - Pin: `TitlePinOff`;
    - Minimize: `TitleMinimize`;
    - Close: `TitleClose`.
  - Create one tooltip window (`TOOLTIPS_CLASS`, `TTS_ALWAYSTIP | TTS_NOPREFIX`), owned by the window. Add one tool per button with `TTF_IDISHWND | TTF_SUBCLASS` and the same text. `Pinned` updates both the window text and the tooltip text (`TTM_UPDATETIPTEXTW`).
  - Hover follows Decision 4:
    - The subclass procedure is a static `[UnmanagedCallersOnly]` function. It finds its `TitleBar` through a static dictionary keyed by the button `HWND`, like `Window.s_windows`.
    - It removes itself on `WM_NCDESTROY`.
  - `TryCommand`:
    - Minimize → `ShowWindow(SW_MINIMIZE)`.
    - Close → `SendMessage(WM_CLOSE)`.
    - Pin and Settings → `onButton`.

- [ ] **Step 4: Painting.** Use the spec's "Tata letak" and "Keadaan tombol" sections, with these values:
  - Bar fill `Background`. Bottom line 1 px `Border`, at `Bottom(dpi) - 1`. Windows 10 only: a top line 1 px `Border` at y 0, not drawn while maximized.
  - Logo at left 14, vertically centred:
    - `FillRounded` 18×18, radius 5, colour `Primary`;
    - `StrokeCircle` centre (9, 9), radius 3.75, width 1.5, colour `PrimaryForeground` (the design's ring is 9 across with an inside stroke);
    - `FillCircle` centre (9, 9), radius 1, colour `PrimaryForeground`.
  - Title 8 px right of the logo, `fonts.BodyStrong`. Detail 8 px after the title, `fonts.Small`, `MutedForeground`, `DT_END_ELLIPSIS`, ending 8 px before the first button.
  - Button fill radius 6, icon stroke 1.5 with round caps:
    - Minimize: a line 10 px long at y 14 (button coordinates), from x 9 to x 19.
    - Close: two lines from (9.5, 9.5) to (18.5, 18.5) and from (18.5, 9.5) to (9.5, 18.5).
    - Pin: the design's vector at offset (10, 8):
      - (1,0)–(7,0);
      - (2,0)–(2,5)–(0,7.5)–(8,7.5)–(6,5)–(6,0);
      - (4,7.5)–(4,12).
    - Settings, for part 2: the lines (0,0)–(3,0), (7,0)–(12,0), (0,9)–(5,9) and (9,9)–(12,9) at offset (8, 9.5); knob circles of radius 2 at centres (13, 9.5) and (15, 18.5).
  - Fill and icon colour by state:
    - idle: no fill, `MutedForeground`;
    - hot: `Secondary`, `Foreground`;
    - pressed (`ODS_SELECTED`): `Input`, `Foreground`;
    - Pin while `Pinned`: `Secondary`, or `Input` while it is hot or pressed, with a `Foreground` icon;
    - Close while hot or pressed: `Destructive`, `DestructiveForeground`;
    - window inactive and not hot: icon `MutedForeground`.
  - Focus ring: the same as `ButtonPainter` draws it, when `ODS_FOCUS` is set and `ODS_NOFOCUSRECT` is not.

- [ ] **Step 5: Wire up `MainWindow`**
  - Construct `_titleBar` in `Initialize` before `CreateControls()`:
    - buttons `Pin | Minimize | Close`, `resizable: false`, `firstId: 50`;
    - `Title = Strings.AppTitle`;
    - `onButton`: Pin → `ToggleAlwaysOnTop()`.
  - In `OnMessage`:
    - First: `if (_titleBar?.TryHandleMessage(...) == true) return result;`.
    - `WM_DRAWITEM` tries `_titleBar.TryDrawItem` before `DrawButton`.
    - `WM_COMMAND` tries `_titleBar.TryCommand(id)` before `OnCommand`.
    - `WM_NCCALCSIZE` arrives during `CreateWindowEx`, before `_titleBar` exists. It is then handled by `DefWindowProc`; the `SWP_FRAMECHANGED` from Step 2 recalculates the frame.
  - Remove the system-menu "Selalu di atas" item: `AlwaysOnTopCommand`, `AddAlwaysOnTopMenuItem`, the `WM_SYSCOMMAND` case, and the `CheckMenuItem` call in `ToggleAlwaysOnTop`. `ToggleAlwaysOnTop` sets `_titleBar.Pinned = _alwaysOnTop`.
  - Layout:
    - In `LayoutWith`, start at `int y = _titleBar.Bottom(_dpi) + S(16)`, and call `_titleBar.Layout(S(ClientWidth), _dpi)`.
    - The macro page takes the same `y` it is already given, so it needs no other change.
    - `WindowSize()`: after `AdjustWindowRectExForDpi`, set `rect.top = 0`, because the caption is gone.
  - Paint: `PaintContent` calls `_titleBar.Paint` right after filling the background.
  - Theme change and `RedrawAll`: also call `_titleBar.Invalidate()`.

- [ ] **Step 6: Build**

  Run `dotnet build`. Expected: 0 warnings.

- [ ] **Step 7: Manual and scripted checks.** Run `dotnet run --project src/Precisio.App` and check each of these:
  - **Look:** the bar matches the design in the light and dark themes. Switch the theme in Windows while the app runs.
  - **Size:** the client area is still 400 px wide.
  - **Drag and snap:**
    - Dragging from the logo, the title and empty bar space moves the window.
    - Dragging to a screen edge snaps it.
    - Double-click does nothing (fixed size).
    - Right-click on the bar opens the system menu, and the menu no longer has "Selalu di atas".
  - **Pin:**
    - Pin toggles always-on-top. Its fill matches the design when on.
    - Narrator reads "Selalu di atas: aktif" and "Selalu di atas: nonaktif".
    - Its tooltip shows the same text.
  - **Hover:** shows `Secondary`, Close hover turns red, and leaving the button clears the hover.
  - **Keyboard (Review Focus 5):**
    - Tab from the start reaches Pin, Minimize, Close, then the tabs.
    - Space presses the focused button.
    - `Alt+Space` opens the system menu.
    - `Alt+F4` closes.
  - **While running (Review Focus 4):**
    - Start the clicker and press Minimize: it keeps clicking, and `Esc` stops it.
    - Start again and press Close: it stops and the app exits.
  - **Inactive:** click another window. The title and icons turn `MutedForeground`.
  - **DPI (Review Focus 3):** move the window between 100% and 150% monitors, or change the scale. The bar stays 40 design px, and the window refits its content.
  - **Scripted check:** `SendMessage(WM_NCHITTEST)` at the centre of the title text returns `HTCAPTION` (2). On a point of a tab button it returns `HTCLIENT` (1).

---

### Task 3: Editor window

**Files:**
- Modify:
  - `src/Precisio.App/Editor/EditorWindow.cs`
  - `src/Precisio.App/Editor/EditorWindow.Drawing.cs`

**Interfaces:**
- Consumes: `TitleBar` and `TitleButtons` (Task 2).

- [ ] **Step 1: Wire up the editor**
  - Construct `_titleBar` in `Initialize` before `_add`: buttons `Minimize | Close`, `resizable: true`, `firstId: 50`, `onButton` empty.
  - Forward `WM_NCCALCSIZE`, `WM_NCHITTEST`, `WM_ACTIVATE`, `WM_DRAWITEM` and `WM_COMMAND` as in Task 2 Step 5.
  - `UpdateTitle` sets:
    - `_titleBar.Title = Strings.EditorTitle`;
    - `_titleBar.Detail = (FileName ?? MacroUntitled)`, plus `" • " + EditorUnsaved` under the same condition as today.
  - `SetWindowText` stays as it is.
  - `WM_SETTINGCHANGE` and `RedrawAll` also call `_titleBar.Invalidate()`.

- [ ] **Step 2: Layout**
  - `MinimumSize()`: the client height is `S(TitleBar.Height) + S(ClientHeight)`. After `AdjustWindowRectExForDpi`, set `rect.top = 0`. That keeps the design's 760 × 612 window.
  - `Layout()`: every vertical position below the bar moves down by `top = _titleBar.Bottom(_dpi)`. This covers the toolbar buttons, `_toolbarLine`, the panes, the list and the inspector.
  - Call `_titleBar.Layout(width, _dpi)` first.
  - `PaintContent` calls `_titleBar.Paint` right after filling the background.

- [ ] **Step 3: Build**

  Run `dotnet build`. Expected: 0 warnings.

- [ ] **Step 4: Manual and scripted checks**
  - **Look:** the bar matches "Editor Macro / Blok (ID)" with a saved file, a dirty file and an untitled macro. A long file name ends in "…" before Minimize.
  - **Resize (Review Focus 2):**
    - Resizing works from all four sides and all four corners, including the top edge and the top corners.
    - The cursor changes over the top band.
    - Scripted: `WM_NCHITTEST` at (centre, window top + 2) returns `HTTOP` (12); at (window left + 4, window top + 2) it returns `HTTOPLEFT` (13).
  - **Maximize (Review Focus 1):**
    - Maximize by double-click on the bar, by `Win+↑`, and by dragging to the top of the screen.
    - The bar sits fully on screen, and nothing is cut off on any side.
    - `WM_NCHITTEST` at the top row returns `HTCAPTION`.
    - Double-click again restores.
  - **Snap:** `Win+←/→` and dragging to the screen edges work.
  - **Close:** Close with unsaved edits still asks "Simpan perubahan?".
  - **Minimize:** Minimize minimizes the editor only.
  - **DPI and theme (Review Focus 3):** change both with the editor open. The bar rescales and repaints.
  - **Windows 10**, if a machine or VM is available: the top 1 px line shows, there is no white strip at the top, and the shadow is present.

---

### Task 4: Measure, publish, document

**Files:**
- Modify: `CLAUDE.md`

- [ ] **Step 1: Measure.** Record private RAM and CPU of the idle main window, before this plan (the build from 2026-12-10, `bin\x64\Release\...\native\Precisio.exe`) and after.

  Expected: under 10 MB, 0% CPU, and less than 0,5 MB more than before.

- [ ] **Step 2: Publish**

  Run `dotnet publish src/Precisio.App -c Release -r win-x64` in the MSVC environment.

  Expected: only the known ILCompiler pin warning, no IL2xxx/IL3xxx warnings.

- [ ] **Step 3: Update CLAUDE.md**
  - Under "Stack → UI", add one line: the title bar is custom (`Ui/TitleBar`). `WM_NCCALCSIZE` removes only the caption, and `TitleBarHitTest` (Core) decides caption and top-edge areas.
  - In "Umum", "always on top" is now the Pin button in the title bar.
  - In the progress line, add that the title bar (part 1 of tray and settings) is done.

- [ ] **Step 4: Gate**

  Run `dotnet build` and `dotnet test`. Expected: 0 warnings, all tests pass.
