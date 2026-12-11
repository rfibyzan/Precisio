# Editor macro 6b: pengaturan tiap langkah — rencana kerja

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Panel kanan editor bisa mengubah isi setiap jenis langkah. Setiap perubahan langsung berlaku dan menjadi satu langkah urungkan.

**Architecture:** Semua logika ada di Core dan dites:
- format dan parsing durasi;
- form langkah (isian ↔ langkah);
- `MacroEditor.Replace`;
- pintasan per jenis fokus;
- penyusun kombinasi tombol;
- urutan baris panel beserta tingginya.

App membuat semua kontrol panel sekali, lalu menampilkan dan menata kontrol sesuai baris dari `InspectorLayout`. Setiap perubahan dibaca lewat `StepForm` dan diterapkan dengan `Replace`. `KeyCaptureField` adalah kontrol sendiri yang bisa dipakai lagi di 7.3.

**Tech Stack:** C# 12, .NET 8, Win32 lewat CsWin32, Native AOT, xUnit + FluentAssertions 7.

**Spec:** `docs/superpowers/specs/2026-12-11-macro-editor-6b-design.md` (induk: `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`)

## Global Constraints

- Win32 + Native AOT, tanpa framework UI baru. Kontrol: `BUTTON` owner-draw dan `EDIT`.
- RAM privat idle di bawah 10 MB, CPU 0% saat diam. Publish bersih dari `IL2xxx`/`IL3xxx`.
- String UI hanya dari `src/Precisio.App/Resources/Strings.resx`. `Strings.en.resx` belum ada, dan kunci 6b ditambahkan ke sana di 7.5.
- Nama kelas, method, dan file dalam bahasa Inggris.
- `TreatWarningsAsErrors`. Logika Core punya unit test. App tidak punya proyek tes.
- Batas model:
  - Wait 0 sampai `MacroStep.MaxDurationUs` (1 hari).
  - Tahan selama ≥ `HoldForStep.MinimumDurationUs` (1 ms).
  - Scroll 1–100.
  - Ulangi 1–1.000.000 atau terus.
  - Ketik teks 1–10.000 karakter.
  - Kombinasi maksimal `KeyChord.MaxKeys` (5).
- Desimal memakai pemisah bahasa (koma). Titik dan koma lain ditolak dengan pesan "Pakai koma untuk desimal, tanpa pemisah ribuan".
- Satuan tampilan: satuan terbesar yang membuat angkanya bulat (mnt, dtk, ms). Kalau tidak ada, ms dengan hingga 3 desimal.
- Panel tidak di-scroll. Setiap panel muat di 481 px tinggi inspector (96 DPI) pada ukuran minimum jendela.
- Tidak menjalankan jendela di depan dan tidak menangkap layar selama pemilik memakai komputer. Pengecekan lewat skrip hanya dengan jendela tanpa aktivasi.
- Git: branch `feat/editor-6b`, pesan Conventional Commits bahasa Indonesia. `dotnet build` dan `dotnet test` lulus sebelum commit. Tidak push tanpa diminta.

## Review Focus

1. **Langkah rekaman dipilih lalu fokus melewati kolomnya tanpa diubah** (Wait 16.700 µs). Langkah tidak berubah, tidak ada entri urungkan, dan judul tidak menjadi "belum disimpan". Dites di Task 2 (`From`→`Read` sama) dan Task 3 (`Replace` langkah sama → false).
2. **Angka raksasa atau aneh** di durasi, X/Y, jumlah ("99999999999999999999", "-", "1,2,3", spasi). Hasilnya galat kolom, bukan crash. Dites di Task 1 dan Task 2.
3. **Urungkan atau ulangi setelah perubahan dari panel.** Panel menampilkan nilai langkah yang dipulihkan, bukan nilai lama. Task 9: `Applied` selalu memuat ulang panel. Masuk daftar uji manual.
4. **`Enter` di kolom satu baris** sampai sebagai `IDOK`. Kolom diterapkan, dan tidak ada aksi lain. **`Ctrl+S` di kolom** menerapkan isian dulu. Dites di Task 3 (pintasan per fokus) dan dirangkai di Task 9.
5. **Ganti DPI atau tema saat panel tampil.** Font kolom, bingkai, dan tata letak ikut berubah. Task 8 meneruskan `SetTheme`/DPI ke semua kontrol panel. Masuk daftar uji manual.

---

### Task 1: Format dan parsing durasi

**Files:**
- Create: `src/Precisio.Core/Macros/Editing/DurationText.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/DurationTextTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum DurationUnit { Milliseconds, Seconds, Minutes }
  public enum DurationParseError { None, NotANumber, WrongDecimalSeparator, TooLarge }
  public static class DurationText
  {
      public static (string Number, DurationUnit Unit) Format(long microseconds, char decimalSeparator);
      public static DurationParseError TryParse(string number, DurationUnit unit, char decimalSeparator, out long microseconds);
  }
  ```

- [ ] **Step 1: Tulis tes yang gagal** (`DurationTextTests`, pemisah `','`):
  - `Format`, data teori `(µs → number, unit)`:
    - `0 → ("0", Milliseconds)`
    - `1_000 → ("1", Milliseconds)`
    - `200_000 → ("200", Milliseconds)`
    - `1_500_000 → ("1500", Milliseconds)`
    - `2_000_000 → ("2", Seconds)`
    - `90_000_000 → ("90", Seconds)`
    - `120_000_000 → ("2", Minutes)`
    - `16_700 → ("16,7", Milliseconds)`
    - `16_732 → ("16,732", Milliseconds)`
    - `1 → ("0,001", Milliseconds)`
    - `86_400_000_000 → ("1440", Minutes)`
  - `Format_NeverGroupsThousands`: `Format(1_500_000, ',').Number.Should().NotContain(".")`.
  - `TryParse`, data teori `(text, unit → µs)`:
    - `"2" Seconds → 2_000_000`
    - `"1,5" Seconds → 1_500_000`
    - `"16,7" Milliseconds → 16_700`
    - `" 3 " Minutes → 180_000_000`
    - `"0,0005" Milliseconds → 1` (pembulatan menjauhi nol)
    - `"0" Milliseconds → 0`
  - `TryParse_RoundTripsEveryFormat`: untuk setiap kasus `Format` di atas, `TryParse(Format(x).Number, Format(x).Unit)` memberi `x`.
  - `TryParse` galat:
    - `"1.5"` → `WrongDecimalSeparator`
    - `"1.500"` → `WrongDecimalSeparator`
    - `""`, `"-"`, `"-5"`, `"abc"`, `"1,2,3"` → `NotANumber`
    - `"99999999999999999999"` Minutes → `TooLarge`
    - Batas atas 1 hari **bukan** urusan parser. `"1441"` Minutes memberi `None` dengan µs = 86_460_000_000, dan rentang dicek `StepForm`.

- [ ] **Step 2: Jalankan dan pastikan gagal.**
  Run: `dotnet test --filter "FullyQualifiedName~DurationTextTests"`
  Expected: FAIL, karena `DurationText` belum ada (kompilasi gagal).

- [ ] **Step 3: Implementasikan `DurationText`.**
  - Parsing memakai `decimal` dengan `NumberStyles.AllowDecimalPoint` dan `NumberFormatInfo` yang `NumberDecimalSeparator`-nya `decimalSeparator`.
  - Isian yang memuat `'.'` atau `','` selain pemisah desimal berarti `WrongDecimalSeparator`.
  - Hasil di atas `long.MaxValue` µs, atau `OverflowException`, berarti `TooLarge`.
  - `Format` mencoba Minutes, lalu Seconds, lalu ms bulat, dan bila tidak ada, ms dengan desimal tanpa nol di belakang.

- [ ] **Step 4: Jalankan dan pastikan lulus.**
  Run: `dotnet test --filter "FullyQualifiedName~DurationTextTests"`
  Expected: PASS.

- [ ] **Step 5: Commit.**
  ```bash
  git checkout -b feat/editor-6b
  git add src/Precisio.Core/Macros/Editing/DurationText.cs tests/Precisio.Core.Tests/Macros/Editing/DurationTextTests.cs docs/superpowers
  git commit -m "feat: format dan parsing durasi untuk panel pengaturan"
  ```

### Task 2: Form langkah

**Files:**
- Create: `src/Precisio.Core/Macros/Editing/StepForm.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/StepFormTests.cs`

**Interfaces:**
- Consumes: `DurationText`, `DurationUnit`, `DurationParseError` (Task 1); `StepKind`, `StepDefaults.KindOf` (sudah ada); `PositionMode`, `RepeatMode` dari `Precisio.Core.Clicking` (sudah ada).
- Produces:
  ```csharp
  public enum ClickAction { Single, Double, Down, Up }
  public enum HoldTargetKind { Keys, MouseButton }
  public enum StepField { Duration, Ticks, X, Y, Text, RepeatCount }
  public enum StepFormError { NotANumber, WrongDecimalSeparator, DurationTooLong, DurationTooShort,
      NotAWholeNumber, TicksOutOfRange, RepeatCountOutOfRange, TextEmpty, TextTooLong }
  public readonly record struct StepFieldError(StepField Field, StepFormError Error);
  public sealed record StepFormResult(MacroStep? Step, IReadOnlyList<StepFieldError> Errors);
  public sealed record StepForm
  {
      StepKind Kind; char DecimalSeparator;
      string Duration; DurationUnit Unit;
      MouseButton Button; ClickAction ClickAction;
      ScrollDirection Direction; string Ticks;
      PositionMode Position; string X; string Y;
      KeyChord Keys; KeyAction KeyAction;
      HoldTargetKind Hold;
      string Text;
      RepeatMode Repeat; string RepeatCount;
      public static StepForm From(MacroStep step, char decimalSeparator);
      public StepFormResult Read(MacroStep current);
      public StepForm WithFixedPosition(ScreenPoint cursor);
      public StepForm WithHold(HoldTargetKind hold);
  }
  ```
  Semua properti `{ get; init; }`.

- [ ] **Step 1: Tulis tes yang gagal** (`StepFormTests`, pemisah `','`):
  - **`FromThenRead_GivesTheSameStep`**, teori atas satu langkah per bentuk:
    - `WaitStep(16_700)`, `WaitStep(0)`;
    - `ClickStep(Right, 2, (412, 318))`, `ClickStep(Left, 1, null)`;
    - `MouseButtonStep(X1, Down, (-5, 10))`, `MouseButtonStep(Left, Up, null)`;
    - `ScrollStep(Left, 7, (640, 400))`;
    - `MoveStep((1, 2))`;
    - `KeyStep(Ctrl+S, Press)`, `KeyStep(Shift, Hold)`;
    - `HoldForStep(HeldKeys(W), 2_000_000)`, `HoldForStep(HeldMouseButton(Middle, (3, 4)), 1_000)`;
    - `TypeTextStep("Budi\nSantoso")`;
    - `RepeatStep(5, [Wait])`, `RepeatStep(null, [Wait])`;
    - `HoldWhileStep(HeldKeys(Shift), [Click])`.

    Untuk setiap langkah: `StepForm.From(step, ',').Read(step)` memberi `Step == step` dan tanpa galat.
  - **`From_Wait_ShowsLosslessDuration`**: `From(WaitStep(16_700))` → `Duration == "16,7"`, `Unit == Milliseconds`.
  - **`From_CursorPosition_LeavesCoordinatesEmpty`**: `ClickStep(Left, 1, null)` → `Position == Cursor`, `X == ""`, `Y == ""`.
  - **`Read_ClickActions`**:
    - `ClickAction.Double` → `ClickStep` dengan `Count` 2;
    - `Down` → `MouseButtonStep(…, ButtonAction.Down, …)`;
    - `Up` → `ButtonAction.Up`.

    Tombol dan posisi tetap sama.
  - **`Read_Block_KeepsCurrentChildren`**: form dari `RepeatStep(5, kids)` dengan `RepeatCount = "3"` → `RepeatStep(3, kids)`. `Repeat = UntilStopped` → `Count == null`.
  - **`Read_Errors`** (setiap kasus memberi `Step == null` dan galat persis ini):
    - Wait `Duration = "1.5"` → `(Duration, WrongDecimalSeparator)`
    - Wait `Duration = "abc"` → `(Duration, NotANumber)`
    - Wait `"1441"` Minutes → `(Duration, DurationTooLong)`
    - Wait `"99999999999999999999"` → `(Duration, DurationTooLong)`
    - HoldFor `"0,5"` ms → `(Duration, DurationTooShort)`
    - Scroll `Ticks = "0"` dan `"101"` → `(Ticks, TicksOutOfRange)`; `Ticks = "x"` → `(Ticks, NotAWholeNumber)`
    - Click Fixed `X = "1,5"`, `Y = ""` → `(X, NotAWholeNumber)` dan `(Y, NotAWholeNumber)`
    - X `"99999999999"` → `(X, NotAWholeNumber)`
    - Repeat `RepeatCount = "0"` dan `"1000001"` → `(RepeatCount, RepeatCountOutOfRange)`
    - TypeText `""` → `(Text, TextEmpty)`; 10.001 karakter → `(Text, TextTooLong)`
  - **`Read_IgnoresFieldsTheKindDoesNotUse`**: Wait dengan `Ticks = "x"` dan `X = "?"` tetap memberi `WaitStep` tanpa galat.
  - **`Read_WrongKind_Throws`**: form Wait dengan `current` sebuah `ClickStep` → `ArgumentException`.
  - **`WithFixedPosition_FillsEmptyCoordinatesFromCursor`**: dari `X == ""` → `Position == Fixed`, `X == "100"`, `Y == "-20"` untuk kursor `(100, -20)`.
  - **`WithFixedPosition_KeepsTypedCoordinates`**: `X = "5"`, `Y = "6"` tetap.
  - **`WithHold`**:
    - Keys → MouseButton memberi `Button == Left`, `Position == Cursor`, `X == ""`.
    - MouseButton → Keys memberi `Keys == KeyChord.Of(Keys.Shift)`.
    - Nilai yang sama mengembalikan form yang sama (`Should().Be(form)`).

- [ ] **Step 2: Jalankan dan pastikan gagal.**
  Run: `dotnet test --filter "FullyQualifiedName~StepFormTests"`
  Expected: FAIL (kompilasi).

- [ ] **Step 3: Implementasikan `StepForm`.**
  - `X`/`Y` dibaca seperti `AutoClickerForm.ReadCoordinate`: `int`, boleh minus, `InvariantCulture`.
  - Bilangan bulat lain memakai `int.TryParse` tanpa tanda.
  - `ClickStep` Count 1/2 ↔ `ClickAction.Single`/`Double`.
  - Nilai bawaan untuk kolom yang tidak dipakai jenis langkah ini:
    - `Duration "1"` Seconds;
    - `Button Left`, `ClickAction Single`;
    - `Direction Down`, `Ticks "3"`;
    - `Keys` = `KeyChord.Of(Keys.Shift)`, `KeyAction Press`;
    - `Hold Keys`, `Text ""`;
    - `Repeat Count`, `RepeatCount "5"`.

- [ ] **Step 4: Jalankan dan pastikan lulus.**
  Run: `dotnet test --filter "FullyQualifiedName~StepFormTests"`
  Expected: PASS.

- [ ] **Step 5: Commit.**
  `git commit -m "feat: form langkah untuk panel pengaturan"` (file Task ini saja).

### Task 3: `MacroEditor.Replace` dan pintasan per fokus

**Files:**
- Modify: `src/Precisio.Core/Macros/Editing/MacroEditor.cs`
- Modify: `src/Precisio.Core/Macros/Editing/EditorShortcuts.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/MacroEditorTests.cs`, `tests/Precisio.Core.Tests/Macros/Editing/EditorShortcutsTests.cs`

**Interfaces:**
- Produces:
  - `public bool MacroEditor.Replace(MacroStep step)`
  - `public enum ShortcutFocus { Other, TextField, KeyCapture }`
  - `public static EditorCommand? EditorShortcuts.Find(Key key, ShortcutModifiers modifiers, ShortcutFocus focus)`

  Overload 2-argumen yang lama tetap ada dan sama dengan `focus: Other`.

- [ ] **Step 1: Tulis tes yang gagal.**
  - **`MacroEditorTests`:**
    - `Replace_ChangesSelectedStep`: `[Wait 1 dtk, Click]`, pilih 0, `Replace(WaitStep(2_000_000))` → `true`. `Steps[0]` adalah Wait 2 dtk, `Selected == 0`, `CanUndo`.
    - `Replace_IsOneUndoStep`: setelah itu `Undo()` → `Steps[0]` Wait 1 dtk, `Selected == 0`, `CanUndo == false`. `Redo()` memberi Wait 2 dtk lagi.
    - `Replace_SameStep_ReturnsFalseWithoutHistory`: `Replace(WaitStep(1_000_000))` → `false` dan `CanUndo == false`.
    - `Replace_BlockHeader_KeepsChildren`: `[Repeat 5 {Wait, Click}]`, pilih 0, `Replace(repeat with { Count = 3 })`. Anak tetap 2 dan sama, `Rows.Count` tetap 4. Undo mengembalikan `Count` 5.
    - `Replace_BlockWithOtherChildren_Throws`: `Replace(new RepeatStep(5, StepList.Empty))` → `ArgumentException`.
    - `Replace_BlockWithAction_Throws` dan `Replace_ActionWithBlock_Throws` → `ArgumentException`.
    - `Replace_OnBlockEnd_ReturnsFalse`: pilih baris "akhir ulangi" → `false`, dan langkah tidak berubah.
    - `Replace_Nested_UndoSelectsIt`: ganti langkah di `[0, 1]`, pilih baris lain, lalu `Undo()` → `Selected` kembali ke baris `[0, 1]`.
    - `Replace_ClearsRedo`: `Add`, `Undo`, `Replace(...)` → `CanRedo == false`.
    - `Replace_NoSelection_ReturnsFalse`: editor kosong.
  - **`EditorShortcutsTests`:**
    - `TextField_LeavesEditingKeysToTheField`: `Delete`, `Insert`, `Ctrl+Z`, `Ctrl+Y`, `Alt+Up`, `Alt+Down` dengan `ShortcutFocus.TextField` → `null`.
    - `TextField_KeepsSaveAndDuplicate`: `Ctrl+S` → `Save`, `Ctrl+D` → `Duplicate`.
    - `KeyCapture_TakesEveryKey`: semua pintasan editor dengan `KeyCapture` → `null`.
    - `Other_IsUnchanged`: semua kasus tes lama memberi hasil sama dengan `ShortcutFocus.Other`.

- [ ] **Step 2: Jalankan dan pastikan gagal.**
  Run: `dotnet test --filter "FullyQualifiedName~MacroEditorTests|FullyQualifiedName~EditorShortcutsTests"`
  Expected: FAIL (kompilasi).

- [ ] **Step 3: Implementasikan `Replace` dan `ShortcutFocus`.**
  - `Replace` memakai `Do([Op(false, path, old), Op(true, path, step)], selection)`. Pilihan sebelum dan sesudahnya sama.
  - Pemeriksaan blok: `old is BlockStep != step is BlockStep`, atau anak yang tidak `Equals`, menghasilkan `ArgumentException`.

- [ ] **Step 4: Jalankan dan pastikan lulus**, termasuk semua tes lama.
  Run: `dotnet test`
  Expected: PASS, dengan semua tes lama tetap lulus.

- [ ] **Step 5: Commit.**
  `git commit -m "feat: ganti isi langkah dengan urungkan, dan pintasan per fokus"`

### Task 4: Penyusun kombinasi dan daftar tombol

**Files:**
- Create: `src/Precisio.Core/Input/ChordBuilder.cs`
- Test: `tests/Precisio.Core.Tests/Input/ChordBuilderTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class ChordBuilder
  {
      public bool IsCapturing { get; }
      public void KeyDown(Key key);            // ignores auto-repeat and keys past MaxKeys
      public KeyChord? KeyUp(Key key);         // the chord once every key is up, else null
      public void Reset();
      public static bool IsCapturable(Key key); // false for Tab and Esc
      public static KeyChord Pick(KeyChord current, Key picked);
      public static IReadOnlyList<Key> ListKeys { get; }
  }
  ```

- [ ] **Step 1: Tulis tes yang gagal** (`ChordBuilderTests`):
  - **Penangkapan:**
    - `CtrlThenS_GivesCtrlS_WhicheverIsReleasedFirst`: `Ctrl↓ S↓ S↑` → `null`, lalu `Ctrl↑` → `"Ctrl+S"`. Variasi `Ctrl↑` lebih dulu memberi hasil yang sama.
    - `ShiftAlone_GivesShift`.
    - `ModifiersComeFirst`: `S↓ Shift↓ Ctrl↓`, lalu semua ↑ → `"Ctrl+Shift+S"`.
    - `AutoRepeat_IsIgnored`: `A↓ A↓ A↓ A↑` → `"A"`.
    - `SixthKey_IsIgnored`: enam tombol berbeda ditekan → kombinasi berisi 5 tombol pertama (setelah diurutkan `KeyChord.Of`).
    - `KeyUpWithoutKeyDown_GivesNothing`: `A↑` → `null` dan `IsCapturing == false` (tombol yang sudah tertahan sebelum kolom fokus).
    - `Reset_DropsTheCapture`: `Ctrl↓`, `Reset()`, `Ctrl↑` → `null`.
    - `IsCapturable`: `Tab` dan `Esc` → `false`; `A`, `Ctrl`, `F1` → `true`.
  - **Aturan daftar (`Pick`):**
    - `"Ctrl+A"` + `F6` → `"Ctrl+F6"`; `"A"` + `F6` → `"F6"`; `"Shift"` + `Tab` → `"Shift+Tab"`.
    - `"D"` + `Win` → `"Win+D"`; `"Shift+S"` + `Win` → `"Win+Shift+S"`.
    - `"Win+D"` + `Win` → `"D"`; `"Shift"` + `Shift` → `"Shift"` (satu-satunya tombol, tidak dilepas).
    - `"Ctrl+Shift+Alt+Win+A"` + `RightCtrl` → tidak berubah (sudah 5).
    - `"Ctrl+A+B"` + `F6`: tombol utama adalah tombol non-pengubah **terakhir**, jadi hasilnya `"Ctrl+A+F6"`.
  - **`ListKeys`**, isinya persis berurutan:
    - F6, F8, F9, Esc, Tab;
    - Ctrl, Shift, Alt, Win;
    - LeftCtrl, RightCtrl, LeftShift, RightShift, LeftAlt, RightAlt, RightWin;
    - F13–F24;
    - Pause, PrintScreen, Menu.

- [ ] **Step 2: Jalankan dan pastikan gagal.**
  Run: `dotnet test --filter "FullyQualifiedName~ChordBuilderTests"`
  Expected: FAIL (kompilasi).

- [ ] **Step 3: Implementasikan `ChordBuilder`.**
  - Yang ditekan disimpan dalam urutan tekan.
  - `KeyChord.Of` mengurutkan pengubah lebih dulu.
  - `KeyUp` mengeluarkan kombinasi saat himpunan "masih ditekan" kosong.

- [ ] **Step 4: Jalankan dan pastikan lulus.**
  Run: `dotnet test --filter "FullyQualifiedName~ChordBuilderTests"`
  Expected: PASS.

- [ ] **Step 5: Commit.**
  `git commit -m "feat: penyusun kombinasi tombol dan aturan daftar"`

### Task 5: Urutan baris panel dan uji muat

**Files:**
- Create: `src/Precisio.Core/Windowing/InspectorLayout.cs`
- Test: `tests/Precisio.Core.Tests/Windowing/InspectorLayoutTests.cs`

**Interfaces:**
- Consumes: `StepKind`, `HoldTargetKind`, `PositionMode`, `RepeatMode`.
- Produces:
  ```csharp
  public enum InspectorRow { Header, Choice, Pair, KeyCapture, Number, Coordinates, Text, Summary, Error, Separator, Actions }
  public static class InspectorLayout
  {
      public const int Gap = 16;          // between rows, 96-DPI pixels
      public const int Available = 481;   // inspector height at the minimum window size
      public static int Height(InspectorRow row);
      public static IReadOnlyList<InspectorRow> Rows(StepKind kind, HoldTargetKind hold, PositionMode position,
          RepeatMode repeat, bool error, bool blockEnd);
      public static int TotalHeight(IReadOnlyList<InspectorRow> rows);
  }
  ```
- **Tinggi baris (piksel 96 DPI)**, dari komponen desain:

  | Baris | Tinggi | Isi |
  |---|---|---|
  | Header | 42 | |
  | Choice | 60 | label 16 + 8 + kontrol 36 |
  | Pair | 60 | dua Choice berdampingan |
  | KeyCapture | 152 | label 16 + 8 + kolom 44 + 8 + help 32 + 8 + Select 36 |
  | Number | 38 | label/help di kiri, isian (+ satuan) di kanan |
  | Coordinates | 36 | isian "X", isian "Y", Pilih di layar; "X"/"Y" tampil sebagai awalan di dalam isian |
  | Text | 168 | label 16 + 8 + isian 120 + 8 + help 16 |
  | Summary | 16 | |
  | Error | 20 | |
  | Separator | 1 | |
  | Actions | 36 | |

- **Baris per jenis.** `Header` di awal; `Error` (bila ada), `Separator`, `Actions` di akhir:
  - Wait: Number.
  - Click: Pair (tombol | aksi), Choice (posisi), lalu Coordinates bila `Fixed`.
  - Scroll: Choice (arah), Number (tik), Choice (posisi), lalu Coordinates bila `Fixed`.
  - Move: Coordinates.
  - Key: KeyCapture, Choice (aksi).
  - HoldFor: Choice (yang ditahan), lalu `Keys` → KeyCapture, atau `MouseButton` → Choice (tombol), Choice (posisi), Coordinates bila `Fixed`. Lalu Number (durasi).
  - TypeText: Text.
  - Repeat: Choice (berapa kali), Number bila `Count`, Summary.
  - HoldWhile: sama seperti HoldFor, tanpa Number.
  - `blockEnd`: Header, Separator, Actions saja.

- [ ] **Step 1: Tulis tes yang gagal** (`InspectorLayoutTests`):
  - `EveryPanelFits`: untuk setiap kombinasi `StepKind` × `HoldTargetKind` × `PositionMode` × `RepeatMode` × `error` (true/false) × `blockEnd` → `TotalHeight(Rows(...)) <= Available`.
  - `TotalHeight_AddsGapsBetweenRows`: `[Header, Separator, Actions]` → 42 + 1 + 36 + 2 × 16 = 111.
  - `HoldForMouseFixedWithError_IsTheTallest`:
    - Daftar barisnya `[Header, Choice, Choice, Choice, Coordinates, Number, Error, Separator, Actions]`.
    - `TotalHeight` = 353 + 8 × 16 = **481** (= `Available`, pas).
    - Tidak ada kombinasi lain yang lebih tinggi.
    - Tanpa galat tingginya 445.
  - `Click_Fixed_Rows`: `[Header, Pair, Choice, Coordinates, Separator, Actions]`.
  - `Repeat_UntilStopped_HidesCount`: `[Header, Choice, Summary, Separator, Actions]`.

- [ ] **Step 2: Jalankan dan pastikan gagal.**
  Run: `dotnet test --filter "FullyQualifiedName~InspectorLayoutTests"`
  Expected: FAIL (kompilasi).

- [ ] **Step 3: Implementasikan `InspectorLayout`** sesuai tabel di atas.

- [ ] **Step 4: Jalankan dan pastikan lulus.**
  Run: `dotnet test --filter "FullyQualifiedName~InspectorLayoutTests"`
  Expected: PASS.
  Kalau `EveryPanelFits` gagal, jangan longgarkan tesnya. Naikkan tinggi minimum jendela (`EditorWindow.ClientHeight`) dan `Available` sebesar kekurangannya, lalu catat sebagai Ruling.

- [ ] **Step 5: Commit.**
  `git commit -m "feat: urutan baris panel pengaturan dan uji muat"`

### Task 6: Bagian UI bersama untuk kolom isian dan pilihan

Memindah kode dari `MainWindow` ke `Ui/` supaya dipakai juga oleh editor, **tanpa mengubah tampilan jendela utama**.

**Files:**
- Create: `src/Precisio.App/Ui/FieldPainter.cs`, `src/Precisio.App/Ui/PopupChoice.cs`
- Modify: `src/Precisio.App/Ui/Controls.cs` (`TextField.Prefix`), `src/Precisio.App/MainWindow.cs`, `src/Precisio.App/MainWindow.Drawing.cs`

**Interfaces:**
- Produces:
  - `static void FieldPainter.PaintFrame(ref Canvas canvas, TextField field, bool focused, Palette p, Fonts fonts, uint dpi)`: isi `MainWindow.PaintFieldFrame` sekarang, ditambah awalan (`Prefix`) di kiri.
  - `static LRESULT FieldPainter.ColorEdit(HDC dc, bool enabled, Palette p)`: isi `MainWindow.ColorEdit`.
  - `static T PopupChoice.Choose<T>(HWND owner, HWND anchor, (T Value, string Text)[] options, T current, uint dpi, Func<Func<int>, int> modal) where T : struct, Enum`: isi `MainWindow.Choose`.
  - `static int PopupChoice.ChooseIndex(HWND owner, HWND anchor, string[] items, bool[] isChecked, uint dpi, Func<Func<int>, int> modal)`: untuk daftar tombol. Pemisah memakai item `null`. Mengembalikan -1 bila batal.
  - `string? TextField.Prefix { get; init; }`. Saat ada awalan, margin kiri EDIT digeser selebar awalan + 8.
- Cara memanggil `modal`: `MainWindow.Modal` dan `IEditorHost.Modal` sudah berbentuk `Func<Func<int>,int>`. Sesuaikan bila tanda tangannya generik.

- [ ] **Step 1: Pindahkan kode, lalu ganti pemanggil di `MainWindow`.** Perilaku harus sama persis.
- [ ] **Step 2: Build dan tes.**
  Run: `dotnet build` lalu `dotnet test`
  Expected: 0 warning, semua tes lulus.
- [ ] **Step 3: Commit.**
  `git commit -m "refactor: bagian kolom isian dan pilihan dipakai bersama"`

### Task 7: `KeyCaptureField`

**Files:**
- Create: `src/Precisio.App/Ui/KeyCaptureField.cs`
- Modify: `src/Precisio.App/Resources/Strings.resx`, `src/Precisio.App/NativeMethods.txt` (bila butuh nama baru)

**Interfaces:**
- Consumes: `ChordBuilder` (Task 4), `PopupChoice.ChooseIndex` (Task 6).
- Produces:
  ```csharp
  internal sealed class KeyCaptureField
  {
      public static void Register();
      public static KeyCaptureField Create(HWND parent, int id, string label, Action<KeyChord> changed);
      public HWND Hwnd { get; }
      public KeyChord? Chord { get; set; }      // shown; setting it does not call changed
      public void SetTheme(Palette p, Fonts fonts, uint dpi);
  }
  ```

  Tombol "Atau pilih dari daftar…" adalah `OwnerButton` `ButtonKind.Select` milik jendela pemilik. Ia memanggil `ChordBuilder.Pick`, lalu menyetel `Chord` dan memanggil `changed` lewat editor (Task 8). Jadi komponen ini hanya kolom 44 px.

- **Perilaku kolom:**
  - **Kelas jendela sendiri dengan `WS_TABSTOP`.**
    - `WM_GETDLGCODE` mengembalikan `DLGC_WANTALLKEYS | DLGC_WANTCHARS`, kecuali untuk pesan yang `wParam`-nya `VK_TAB` atau `VK_ESCAPE` (pakai `MSG*` di `lParam`). Dengan begitu `Tab`/`Shift+Tab` tetap pindah fokus dan `Esc` tetap ke dialog manager.
  - **Tombol.**
    - `WM_KEYDOWN`/`WM_SYSKEYDOWN`: tombol yang `IsCapturable` diteruskan ke `ChordBuilder.KeyDown`.
    - `WM_KEYUP`/`WM_SYSKEYUP`: memanggil `KeyUp`. Bila hasilnya kombinasi, `Chord` disetel dan `changed` dipanggil.
    - `WM_SYSKEYDOWN`/`WM_SYSKEYUP`/`WM_SYSCHAR` **tidak** diteruskan ke `DefWindowProc`, supaya `Alt` tidak membuka menu sistem.
  - **Fokus.**
    - `WM_KILLFOCUS` memanggil `Reset()` (tangkapan dibatalkan).
    - `WM_SETFOCUS` dan `WM_KILLFOCUS` menggambar ulang.
    - Klik kiri memberi fokus.
  - **Gambar.**
    - Bingkai: `ControlBorder`, atau `Ring` 2 px saat fokus.
    - Isi: setiap tombol sebagai chip `kbd` (latar `Secondary`, sudut 4, teks `Small`).
    - Saat fokus, di kanan tertulis "Menunggu tombol…" (`MutedForeground`).
  - **Nama aksesibel.** Window text disetel "‹label›: ‹kombinasi›", misalnya "Tombol atau kombinasi: Ctrl+S". Panggil `NotifyWinEvent(EVENT_OBJECT_NAMECHANGE)` saat berubah.
- **Kunci `.resx` baru:**
  - `KeyCaptureListening` = "Menunggu tombol…"
  - `KeyCaptureLabel` = "Tombol atau kombinasi"
  - `KeyCaptureHelp` = "Klik kolom, lalu tekan tombolnya. Hotkey Precisio (F6, F8, F9, Esc) tidak bisa direkam di sini; pilih dari daftar."
  - `KeyCaptureList` = "Atau pilih dari daftar…"

- [ ] **Step 1: Implementasikan `KeyCaptureField`.**
- [ ] **Step 2: Build.**
  Run: `dotnet build`
  Expected: 0 warning.
- [ ] **Step 3: Commit.**
  `git commit -m "feat: kolom penangkap tombol"`

### Task 8: Kontrol panel, tata letak, dan tampilan nilai

**Files:**
- Create: `src/Precisio.App/Editor/EditorWindow.Inspector.cs`
- Modify: `src/Precisio.App/Editor/EditorWindow.cs`, `src/Precisio.App/Editor/EditorWindow.Drawing.cs`, `src/Precisio.App/Resources/Strings.resx`

**Interfaces:**
- Consumes:
  - `StepForm` (Task 2), `InspectorLayout` (Task 5), `KeyCaptureField` (Task 7);
  - `FieldPainter`, `PopupChoice`, `TextField.Prefix` (Task 6);
  - `DurationText` (Task 1), `ChordBuilder.ListKeys`/`Pick` (Task 4).
- Produces (dipakai Task 9):
  - `private StepForm? _form`;
  - `private void LoadInspector()`: membentuk `_form` dari langkah terpilih, lalu menulis nilai ke semua kontrol;
  - `private StepForm ReadControls()`: `_form` dengan teks kolom saat ini;
  - `private void ShowErrors(IReadOnlyList<StepFieldError> errors)`;
  - `private ShortcutFocus FocusKind(HWND focus)`;
  - `private bool IsInspectorEdit(HWND hwnd)`.

- **Kontrol dibuat sekali di `Initialize`**, setelah `_list` dan sebelum `_duplicate`, supaya urutan Tab: daftar → panel → Duplikat → Hapus.
  - **Pilihan:**
    - Segmented `OwnerButton` (`ButtonKind.Segment`): yang ditahan (2), posisi (2), arah (4), aksi tombol keyboard (3), berapa kali (2).
    - Select `OwnerButton`: tombol mouse, aksi klik, satuan durasi, satuan durasi tahan, daftar tombol.
  - **Kolom isian** (`TextField`):
    - durasi; tik; X dan Y (dengan `Prefix` "X"/"Y");
    - jumlah putaran (akhiran "kali", `ES_NUMBER`);
    - teks: `ES_MULTILINE | ES_WANTRETURN | ES_AUTOVSCROLL | WS_VSCROLL`, batas `EM_SETLIMITTEXT` 10.000.
  - **Tombol lain:** `KeyCaptureField`, dan tombol `Outline` "Pilih di layar".

  Kolom durasi dan X/Y **tidak** memakai `ES_NUMBER`, karena perlu koma dan minus.
- **Tata letak.** `LayoutInspector` berjalan baris demi baris dari `InspectorLayout.Rows(...)`:
  - setiap tinggi dikalikan `Scale.By`, dengan jarak `Gap`;
  - kontrol yang tidak dipakai baris mana pun disembunyikan (`SW_HIDE`), sedangkan yang dipakai `SW_SHOWNA`;
  - garis pemisah dan Duplikat/Hapus dipindah ke baris `Separator`/`Actions`, di bawah kolom, sesuai desain. Di 6a posisinya tepat di bawah kepala.
  - Ruling yang sudah diambil: pesan galat ada di baris `Error` tepat di atas pemisah, dan bingkai merah menandai kolomnya. Alasannya, satu tempat pesan menjaga tinggi panel tetap terhitung, dan gayanya sama dengan auto clicker yang memakai satu banner.
- **Label, help, dan ringkasan digambar** di `PaintContent` dari rect yang disimpan saat layout:
  - Label pakai `Fonts.Small` `Foreground`; help pakai `Small` `MutedForeground`.
  - Bingkai kolom lewat `FieldPainter.PaintFrame`.
  - Galat pakai `Small` `DestructiveText`.
  - Help Tahan selama: "Setelah itu ‹kombinasi› dilepas".
  - Ringkasan Ulangi: "Isi blok n langkah · satu putaran x · total y". Pakai `StepText.Duration` dan `MacroAnalyzer.TotalDurationUs`. Untuk Ulangi terus, total ditulis "terus".
- **Pesan ke kontrol.**
  - `WM_CTLCOLOREDIT`/`WM_CTLCOLORSTATIC` lewat `FieldPainter.ColorEdit`.
  - `WM_DRAWITEM` untuk tombol panel lewat `ButtonPainter`.
  - Font kolom disetel `WM_SETFONT` dengan `Fonts.Body`.
  - Tema dan DPI (`WM_SETTINGCHANGE`, `OnDpiChanged`) ikut memperbarui font kolom, `KeyCaptureField.SetTheme`, dan tata letak panel.
- **`LoadInspector`** dipanggil dari `OnSelectionChanged` dan dari `Applied`. Yang dilakukan:
  - menyetel teks setiap kolom tanpa memicu penerapan (tandai `_loading`);
  - menandai segmented yang terpilih (`Checked`);
  - menulis teks Select;
  - menyetel `KeyCaptureField.Chord`;
  - menghapus galat.
- **Kunci `.resx` baru** untuk label dan pilihan. Teks yang dipaku spec:
  - "Yang ditahan", "Tombol keyboard", "Tombol mouse";
  - "Berapa kali", "Sejumlah", "Terus sampai dihentikan";
  - "Jumlah putaran", "1 sampai 1.000.000", "kali";
  - "Durasi", "Setelah itu {0} dilepas";
  - "Isi blok {0} langkah · satu putaran {1} · total {2}";
  - "Baris baru dikirim sebagai Enter.";
  - "Posisi kursor saat itu", "Koordinat tetap", "Pilih di layar".

  Untuk sisanya, nama dan isinya bebas, dengan gaya teks yang sudah ada.

- [ ] **Step 1: Implementasikan kontrol, tata letak, gambar, dan `LoadInspector`.** Belum ada penerapan perubahan.
- [ ] **Step 2: Build dan tes.**
  Run: `dotnet build` lalu `dotnet test`
  Expected: 0 warning, semua lulus.
- [ ] **Step 3: Cek non-intrusif lewat skrip.**
  - Jalankan Debug dengan `dotnet exec --fx-version 8.0.32` dalam keadaan minimized (`cmd /c start "" /min`).
  - Buka editor lewat `BM_CLICK` ke "Edit langkah…" atau "Baru", dan langsung minimize editor dengan `SC_MINIMIZE` tanpa `SetForegroundWindow`.
  - Pilih baris lewat `WM_KEYDOWN` ke daftar.
  - Baca `GetWindowText` kontrol yang terlihat (`IsWindowVisible`).

  Expected: untuk "Tahan selama" terlihat yang ditahan, kolom tangkap, durasi, Duplikat, Hapus. Tidak menangkap layar.
- [ ] **Step 4: Commit.**
  `git commit -m "feat: kontrol dan tata letak panel pengaturan"`

### Task 9: Menerapkan perubahan, pintasan, Pilih di layar, dan dokumen

**Files:**
- Modify: `src/Precisio.App/Editor/EditorWindow.Inspector.cs`, `src/Precisio.App/Editor/EditorWindow.Commands.cs`, `CLAUDE.md`

**Interfaces:**
- Consumes: semua di atas, plus `MacroEditor.Replace`, `EditorShortcuts.Find(..., ShortcutFocus)` (Task 3), `LocationPicker.Show(Action<ScreenPoint?>)` (sudah ada).

- **`Commit(StepForm form)`:**
  1. `form.Read(current)`.
  2. Bila ada galat: tandai `HasError` di kolom terkait, tampilkan pesan pertama di baris `Error`, lalu tata ulang panel. Langkah tidak berubah.
  3. Bila sah dan `_editor.Replace(step)` mengembalikan `true`: jalankan jalur `Applied(true)`, yaitu dokumen, tab, daftar, header, judul, lalu `LoadInspector`.
  4. Bila `Replace` mengembalikan `false` (tidak berubah): **jangan berbunyi**, cukup hapus galat.
- **Kapan `Commit` dipanggil:**
  - Segmented/Select di panel (`BN_CLICKED`): form diperbarui dengan pilihannya, lalu `Commit`.
    - Posisi "Koordinat tetap" memakai `WithFixedPosition(cursor)` (`GetCursorPos`).
    - Yang ditahan memakai `WithHold`.
    - Satuan memilih `DurationUnit`, dan teks angka tetap.
  - Daftar tombol: `PopupChoice.ChooseIndex` atas `ChordBuilder.ListKeys`, dengan pengubah yang ada di kombinasi diberi tanda centang. Lalu `ChordBuilder.Pick(_form.Keys, key)` dan `Commit`.
  - `KeyCaptureField` `changed`: `Commit(_form with { Keys = chord })`.
  - `EN_KILLFOCUS` dari kolom panel, dan `IDOK` saat fokus di kolom panel satu baris: `Commit(ReadControls())`. Abaikan saat `_loading`.
  - `EN_CHANGE`: hapus bingkai merah kolom itu dan pesan galat, seperti `MainWindow.OnFieldNotification`.
  - "Pilih di layar": `LocationPicker.Show`. Bila titik dipilih → `Commit(_form with { Position = Fixed, X, Y })`. Batal → tidak ada apa-apa.
- **Pintasan.** `TranslateShortcut` menentukan `FocusKind(GetFocus())`:
  - kolom panel → `TextField`;
  - `KeyCaptureField` → `KeyCapture`;
  - lainnya → `Other`.

  Lalu memanggil `EditorShortcuts.Find(key, modifiers, focus)`. Untuk `Save` dan `Duplicate` dengan fokus `TextField`, panggil `Commit(ReadControls())` dulu.
- **`OnCommand`:** `IDOK` tidak lagi diabaikan bila fokus di kolom panel satu baris. `IDCANCEL` tetap diabaikan.
- **`CLAUDE.md`:**
  - di "Urutan pengerjaan", 6b sudah ada;
  - satu kalimat di "Editor macro": panel pengaturan langsung menerapkan perubahan, satu perubahan satu urungkan, dan aturan daftar penangkap tombol.

- [ ] **Step 1: Implementasikan.**
- [ ] **Step 2: Build dan tes.**
  Run: `dotnet build` lalu `dotnet test`
  Expected: 0 warning, semua lulus.
- [ ] **Step 3: Cek non-intrusif lewat skrip**, dengan cara Task 8 (editor minimized, tanpa aktivasi):
  - Pilih Wait, kirim `WM_SETTEXT` "2" ke kolom durasi, lalu `WM_KILLFOCUS` lewat `SetFocus` ke daftar dengan `SendMessage`. Ini kalau bisa tanpa aktivasi; kalau tidak bisa, lewati dan catat.
  - Teks baris di daftar dibaca lewat judul jendela / ringkasan header.

  Expected: ringkasan berubah dan judul memuat "belum disimpan". Bila langkah ini butuh aktivasi jendela, **jangan** lakukan. Catat sebagai uji manual.
- [ ] **Step 4: Publish AOT dan ukur.**
  - Publish: `cmd /c "<scratchpad>\publish.cmd"` (vcvars64 + `dotnet publish src/Precisio.App -c Release -r win-x64`).
  - Ukur RAM privat idle dan CPU selama 10 dtk dengan aplikasi dijalankan minimized.

  Expected: exit 0, 0 `IL2xxx`/`IL3xxx`, RAM < 10 MB, CPU 0 ms.
- [ ] **Step 5: Commit.**
  `git commit -m "feat: panel pengaturan langkah menerapkan perubahan"`

## Uji manual untuk pemilik proyek

Dari spec bagian "Verifikasi":
- ubah setiap jenis langkah, dan teks barisnya ikut berubah;
- Wait 16,7 ms tidak berubah saat dipilih;
- `Ctrl+S` dan `Shift` tertangkap;
- `F6` dari daftar, dan "Ctrl+F6" lewat aturan daftar; "Win+D" lewat daftar;
- Tab keluar dari penangkap tombol dan dari kolom teks;
- Pilih di layar, lalu `Esc`;
- setiap perubahan bisa diurungkan satu per satu, dan panel ikut berubah;
- isian salah memberi bingkai merah dan pesan;
- `Enter` menerapkan kolom;
- ↑/↓ di daftar 1.000 langkah tidak berkedip;
- Narrator membaca label dan isi;
- tema terang dan gelap; pindah ke monitor 150%.
