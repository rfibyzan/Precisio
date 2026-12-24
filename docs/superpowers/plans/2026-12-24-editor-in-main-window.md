# Editor Macro di Jendela Utama Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Editor macro tampil di dalam jendela utama dengan pengaturan langkah di bawah daftar, dan jendela Precisio selalu 400 × 662 px di halaman mana pun.

**Architecture:** `EditorWindow` (top-level) menjadi `EditorPage`, jendela anak di bawah title bar seperti `SettingsPage`; tombol bawah dan baris status tetap milik `MainWindow`. Riwayat, pilihan, dan lipatan dipegang `EditorSession` (Core) selama macro yang sama terbuka. Susunan panel, lebar segmen, tombol daftar, dan klik ganda adalah aturan murni di Core; App hanya menempatkan kontrol menurut aturan itu.

**Tech Stack:** C# 14, .NET 10, Win32 lewat CsWin32, GDI/GDI+, Native AOT, xUnit + FluentAssertions 7. Tanpa library baru.

**Spec:** `docs/superpowers/specs/2026-12-24-editor-in-main-window-design.md`

## Global Constraints

- Isi jendela 400 × 662 px (96 DPI) untuk semua halaman; hanya ganti DPI yang mengubahnya.
- Panel 189 px untuk semua jenis langkah, isian paling banyak dua baris.
- Pesan di baris status, paling banyak dua baris, urutan: kesalahan isian, pesan terakhir, peringatan macro. Selama berjalan baris itu selalu menampilkan status dan tombol berhenti.
- `dotnet build` tanpa warning (`TreatWarningsAsErrors`), `dotnet test` lulus, publish AOT tanpa `IL2xxx`/`IL3xxx`.
- Teks UI hanya lewat `Strings`; setiap kunci baru ada di `Strings.resx` dan `Strings.en.resx`, kunci yang tidak dipakai lagi dibuang. Warna dari `Palette`, ukuran lewat `Scale.By`.
- Tombol keyboard hanya digambar lewat `Ui/Keycaps`, setiap `TextField` punya `NameLabel`, kelompok segmen dibungkus `SegmentGroup`. Hindari LINQ atas tipe nilai di App.
- Uji aplikasi sungguhan hanya dengan pesan yang di-post ke jendela Precisio dan `PrintWindow`; jangan `SendKeys`/`SendInput`. Satu instance saja, `settings.json` dikembalikan sesudahnya.
- Branch `feat/editor-in-main-window`, tanpa push. Commit (Conventional Commits berbahasa Indonesia, tanpa atribusi Claude) menunggu izin pemilik proyek; sampai itu setiap task berakhir dengan build dan tes yang lulus.

## Review Focus

1. Klik ganda, klik kanan, atau seret pada kartu selagi panel tertutup: panel yang baru muncul di bawah kursor tidak pernah ikut tertekan, dan seret tetap berjalan (Task 4 `DoubleClick`, Task 8 uji 5).
2. Menutup Precisio (✕ atau Keluar di tray) selagi macro diputar, direkam, atau ada teks yang sedang diketik: yang berjalan berhenti dulu, teks yang sah ikut tersimpan, pertanyaannya terlihat dan hanya satu (Task 9 uji 4–5).
3. `F6`/`F8`/`F9` selagi kolom panel berisi teks yang belum diterapkan: teks yang sah ikut, teks yang salah ditinggal dan tetap merah (Task 9 uji 2–3).
4. Rekaman 350.000 langkah: bolak-balik ← dan "Edit langkah" tidak menumpuk memori, dan barisnya dilepas selama editor tertutup (Task 2 `Leave`, Task 10 uji RAM).
5. Bahasa, tema, atau DPI berganti selagi editor terbuka, juga lewat Pengaturan yang dibuka dari editor: editor ikut berganti, pilihan dan riwayatnya tetap (Task 8 uji 7).

---

### Task 1: Layar resmi di FigCraft

**Files:**
- Modify: `docs/design/Precisio-UI.figcraft`

- [ ] **Step 1:** Pastikan frame resmi 166 dan 2407 belum tersentuh oleh papan usulan (bandingkan dengan salinan sebelum usulan).
- [ ] **Step 2:** Perbarui frame resmi, Indonesia dan Inggris, terang dan gelap, semuanya 400 × 664 px (isi jendela 662 px, title bar sudah termasuk, ditambah garis tepi 1 px di atas dan bawah): Auto Clicker (peringatan interval di judul "Interval"), Macro (berisi, kosong, dengan pesan), editor (berisi dengan panel, bersarang, kosong), menu Tambah langkah, Pengaturan (dan keadaan kolom hotkey dengan pesan pendek), serta satu papan berisi panel untuk setiap baris tabel "Panel pengaturan" di spec. Pakai lebar isian dari Task 3.
- [ ] **Step 3:** Tangkap semua frame dan periksa: tidak ada teks terpotong, tepi kiri dan kanan sejajar (16 px), garis bawah, tombol, dan baris status di tempat yang sama di Auto Clicker, Macro, dan editor.

### Task 2: Core: tanpa pilihan, dan `EditorSession`

**Files:**
- Modify: `src/Precisio.Core/Macros/Editing/MacroEditor.cs`
- Create: `src/Precisio.Core/Macros/Editing/EditorSession.cs`
- Test: `tests/Precisio.Core.Tests/Macros/Editing/MacroEditorSelectionTests.cs`, `EditorSessionTests.cs` (baru)

**Interfaces (Produces):**
- `MacroEditor.ClearSelection()`: tidak ada yang dipilih (`Selected`, `SelectionStart`, `SelectionEnd` = -1, `SelectedCount` = 0). Bukan suntingan, jadi tidak masuk riwayat.
- `MacroEditor.ReleaseRows()`: membuang `Rows`; pembacaan berikutnya membangunnya lagi dengan lipatan yang sama.
- `EditorSession(MacroDocument document)` dengan `Document`, `Editor` (dibuka tanpa pilihan), `Apply()` (langkah editor masuk ke dokumen; bila isinya sama dengan saat dibuka atau terakhir disimpan, `Document.Restore` dengan tanda berubah semula), `Saved()`, `Leave()` (melepas baris).

- [ ] **Step 1: Tulis tes yang gagal.** `ClearSelection_selects_nothing_and_is_not_an_edit`; `Commands_on_steps_do_nothing_without_a_selection` (`Delete`, `Duplicate`, `MoveUp`, `MoveDown`, `Unwrap`, `Wrap`, `SetFolded` memberi `false`, langkah tetap); `Add_without_a_selection_goes_to_the_end` (makro berisi, sesudah `ClearSelection`; juga `AddRange`); `ReleaseRows_keeps_the_selection_and_the_folds`; `Rows_are_built_once_per_change` (`BeSameAs`). Untuk sesi: `A_new_session_selects_nothing`; `Apply_marks_the_document_changed`; `Undoing_everything_makes_the_document_clean_again`; `Undoing_everything_keeps_an_unsaved_recording_unsaved`; `Undoing_past_a_save_marks_the_document_changed`; `Redoing_back_to_the_saved_steps_makes_it_clean`; `Leave_keeps_history_selection_and_folds`.
- [ ] **Step 2:** `dotnet test --filter "FullyQualifiedName~MacroEditor|FullyQualifiedName~EditorSession"` → gagal dikompilasi karena anggota di atas belum ada.
- [ ] **Step 3:** Tulis keduanya. `Rows` menjadi `_rows ??= BuildRows()`; setiap tempat yang mengisi `Rows` mengosongkan `_rows`. Komentar `Selected` tidak lagi berkata "hanya bila tidak ada baris". Konstruktor tetap memilih baris pertama.
- [ ] **Step 4:** Semua tes lulus.

### Task 3: Core: susunan panel dan lebar segmen

**Files:**
- Create: `src/Precisio.Core/Windowing/StepPanelLayout.cs`, `src/Precisio.Core/Windowing/SegmentTrack.cs`
- Test: `tests/Precisio.Core.Tests/Windowing/StepPanelLayoutTests.cs`, `SegmentTrackTests.cs`
- Delete (di Task 8, saat App tidak memakainya lagi): `InspectorLayout.cs`, `InspectorLayoutTests.cs`

**Interfaces (Produces):**
- `enum PanelField { HoldTarget, RepeatMode, Direction, Keys, MouseButton, KeyAction, ClickAction, Ticks, Rounds, Duration, Unit, Position, X, Y, Pick, Text, DurationHelp, KeyHelp, Summary, SelectionHelp, BlockEndHelp }`: urutan baca, sekaligus urutan pembuatan kontrol dan `Tab`.
- `readonly record struct PanelCell(PanelField Field, int Row, int Left, int Width)`.
- `StepPanelLayout`: `Width` 368, `Height` 189, `HeaderTop` 9, `HeaderHeight` 32, `LabelTop` 49, `LabelHeight` 16, `FieldTop` 69, `FieldHeight` 36, `RowStep` 68, `TextHeight` 104 (kolom teks memakai kedua baris), `KeyListWidth` 32 (tombol ▾ di ujung kanan sel `Keys`); `IReadOnlyList<PanelCell> For(StepForm form)`, `Several`, `BlockEnd`.
- `int[] SegmentTrack.Ends(IReadOnlyList<int> labels, int width, int space)`: tepi kanan tiap segmen; sama lebar kecuali label terlebar + `space` melebihi bagiannya, lalu ruang di sekeliling tiap label yang disamakan. Tepi terakhir selalu `width`.

Lebar (`kiri/lebar`, px 96 DPI, dari tepi kiri isi panel):

| Yang dipilih | Baris 1 | Baris 2 |
| --- | --- | --- |
| Wait | Duration 0/102, Unit 110/68, DurationHelp 190/178 | |
| Klik mouse | MouseButton 0/88, ClickAction 96/124; bila Tahan Duration 228/64, Unit 300/68 | Position 0/152; bila tetap X 160/70, Y 238/70, Pick 316/52 |
| Scroll | Direction 0/260, Ticks 272/96 | seperti Klik mouse |
| Gerak kursor | X 0/116, Y 124/116, Pick 248/120 | |
| Tombol keyboard | Keys 0/178, KeyAction 190/178 | bila Tahan seperti Wait; selain itu KeyHelp 0/368 |
| Mulai tahan, Lepas | Keys 0/368 | KeyAction 0/368 |
| Ketik teks | Text 0/368 | (dipakai Text) |
| Ulangi | RepeatMode 0/232; bila sejumlah Rounds 244/124 | Summary 0/368 |
| Tahan sambil | HoldTarget 0/178, lalu Keys atau MouseButton 190/178 | KeyHelp 0/368 atau seperti Klik mouse |
| Beberapa langkah / akhir blok | SelectionHelp 0/368 / BlockEndHelp 0/368 | |

- [ ] **Step 1: Tulis tes yang gagal.** Atas setiap kombinasi jenis, aksi, posisi, yang ditahan, dan pengulangan: `Every_panel_fits_two_rows_inside_the_width`; `Fields_in_a_row_never_touch` (jarak ≥ 8); `Fields_come_in_reading_order` (urutan sel = urutan `PanelField`). Lalu `Choosing_a_timed_click_moves_nothing` (sel `MouseButton` dan `ClickAction` sama untuk `Single` dan `Hold`); `Coordinates_show_only_for_a_fixed_position`; `A_recorded_key_offers_its_four_actions_on_a_row_of_their_own`; `The_rows_fill_the_height` (`FieldTop + RowStep + FieldHeight + 16 == Height`). Segmen: `Equal_widths_when_every_label_fits`; `Equal_space_around_labels_when_one_does_not`; `The_last_segment_ends_at_the_width`.
- [ ] **Step 2:** Tes gagal dikompilasi. **Step 3:** Tulis keduanya. **Step 4:** Tes lulus.

### Task 4: Core: `Alt+←`, tombol daftar, dan klik ganda

**Files:**
- Modify: `src/Precisio.Core/Macros/Editing/EditorShortcuts.cs`
- Create: `src/Precisio.Core/Windowing/ListNavigation.cs`, `src/Precisio.Core/Windowing/DoubleClick.cs`
- Test: `EditorShortcutsTests.cs`, `ListNavigationTests.cs`, `DoubleClickTests.cs`

**Interfaces (Produces):**
- `EditorCommand.Back` untuk `Alt+←` (0x25), juga dari kolom ketik; tidak selama kolom tombol menangkap.
- `enum ListKey { Up, Down, PageUp, PageDown, Home, End }`; `int ListNavigation.Target(ListKey key, int selected, int count, int page)`: -1 bila daftar kosong; tanpa pilihan (`selected` = -1) `Down`, `PageDown`, `Home` memberi baris pertama dan `Up`, `PageUp`, `End` yang terakhir; selain itu berhenti di ujung.
- `readonly record struct ClickPoint(int X, int Y, uint Time)`; `bool DoubleClick.Completes(ClickPoint first, ClickPoint second, uint maxMs, int width, int height)`: seperti Windows, dalam `maxMs` dan di dalam kotak `width` × `height` yang berpusat di klik pertama; waktu boleh berputar melewati `uint.MaxValue`.

- [ ] **Step 1:** Tes: tambah `Alt+←` ke `SpecShortcuts` dan `Text_field_keeps_save_duplicate_and_back`; `Target` untuk setiap tombol dengan pilihan -1, 0, tengah, dan akhir, serta `count` 0; `Completes` pada batas waktu dan jarak, sesudahnya, dan saat waktu berputar.
- [ ] **Step 2:** Gagal. **Step 3:** Tulis. **Step 4:** Lulus.

### Task 5: App: satu ukuran jendela, pesan di baris status

**Files:**
- Modify: `src/Precisio.App/MainWindow.cs`, `MainWindow.Drawing.cs`, `MainWindow.Macro.cs`, `MainWindow.MacroLayout.cs`, `Ui/Canvas.cs` atau tempat `TextStyle` berada, kedua `Strings.resx`

**Interfaces (Produces):**
- `Layout()` tanpa parameter; `_clientHeight = S(662)`. Dari bawah: garis 553, tombol 570–610, baris status 616–652 (satu baris berpusat di 634).
- `StatusMessage()`: pesan yang tampil sekarang menurut urutan di Global Constraints, atau `null` saat tidak ada atau sedang berjalan. Task 8 menambahkan kesalahan panel di urutan pertama.
- `ClearMessage()`: dipanggil saat isian diubah, pindah halaman, membuka Pengaturan, dan memulai sesuatu.

- [ ] **Step 1:** Ganti `Layout(bool)`, buang `BannerHeight`, `PaintBanner`, ketiga rect banner, `_sharedHotkeyWarning`, `SettingsPage.PageHeight`/`heightChanged`. `StopRecording` memasang pesannya setelah hasilnya dimasukkan, supaya tidak langsung terhapus.
- [ ] **Step 2:** `PaintStatus`: ikon segitiga 14 px + 8 px + teks 346 px, dua baris, berpusat di 634; `DestructiveText` untuk kesalahan, warna peringatan untuk yang lain. Peringatan interval menjadi teks kuning rata kanan di baris judul "Interval" (`WarningFastInterval` = "Di bawah 10 ms bisa memperlambat aplikasi lain" / "Under 10 ms can slow other apps down").
- [ ] **Step 3:** Build, tes. Jalankan aplikasi: ukuran jendela sama di kedua tab, dengan interval 5 ms, `Ulangi` kosong lalu `F9`, macro berakhir dengan tombol tertahan, dan selama auto clicker berjalan.

### Task 6: App: Pengaturan setinggi jendela

**Files:**
- Modify: `src/Precisio.App/SettingsPage.cs`, `src/Precisio.App/Ui/HotkeyField.cs` (bila tingginya ikut berubah), kedua `Strings.resx`

- [ ] **Step 1:** Susun ulang dalam 622 px: judul "Hotkey", empat baris 46 px (nama, dan pesan pendek `Small` di bawah nama; kolom 160 px di kanan), petunjuk `HotkeyHelp`, garis, "Tampilan" dengan Tema dan Bahasa masing-masing satu baris (label kiri, kontrol 272 px di kanan; segmen Tema memakai `SegmentTrack.Ends`), garis, "Umum" dengan kedua checkbox berdampingan, dan baris tombol 64 px di tepi bawah.
- [ ] **Step 2:** Teks: `HotkeyConflict` "Sama dengan {0}" / "Same as {0}" (`HotkeyStartStopShort` "Mulai/berhenti" / "Start/stop" untuk nama auto clicker), `HotkeyBlocksTyping` "Tidak bisa dipakai mengetik" / "Can't be used for typing", `HotkeySharedShort` "Juga dipakai aplikasi lain" / "Also used by another app", `HotkeyHelp` "Klik kolom, lalu tekan tombol atau kombinasi baru; klik di luar kolom untuk batal. Aplikasi lain tidak menerima hotkey ini selama Precisio terbuka." / "Click a field, then press the new key or combination; click outside to cancel. Other apps don't receive these hotkeys while Precisio is open."
- [ ] **Step 3:** Build, tes, lalu tangkapan layar: normal, bentrok, tombol ketik, dan menangkap; dua bahasa, dua tema. Ukuran jendela sama dengan tab.

### Task 7: App: tombol kembali dan titik di title bar

**Files:**
- Modify: `src/Precisio.App/Ui/TitleBar.cs`, kedua `Strings.resx` (`TitleBack` "Kembali ke Macro (Alt+←)" / "Back to Macro (Alt+←)")

**Interfaces (Produces):**
- `TitleButtons.Back`: dibuat pertama (pertama di `Tab`), tersembunyi sampai `ShowBack = true`; menempati tempat logo (kotak 28 px berpusat di logo), tidak ikut dihitung di deretan tombol kanan, dan bukan area caption.
- `bool ShowBack { get; set; }`, `bool Unsaved { get; set; }` (titik sesudah `Detail`; `Detail` dipotong dengan "…" lebih dulu, titiknya selalu tampil).

- [ ] **Step 1:** Tulis; `SetEnabled`, `Focus`, tooltip, dan nama pembaca layar bekerja untuk `Back` seperti tombol lain.
- [ ] **Step 2:** Build, tes. Diperiksa di aplikasi bersama Task 8.

### Task 8: App: `EditorPage`

**Files:**
- Rename + modify: `Editor/EditorWindow.cs`, `.Commands.cs`, `.Drawing.cs` → `EditorPage…`; `EditorWindow.Inspector.cs` → `EditorPage.Panel.cs`
- Modify: `Editor/StepListView.cs`, `Editor/IEditorHost.cs`, `Ui/KeyCaptureField.cs`, `Ui/Controls.cs`, `Ui/FieldPainter.cs`, `Ui/ButtonPainter.cs`, `Program.cs`, semua `MainWindow*.cs`, kedua `Strings.resx`
- Delete: `Core/Windowing/InspectorLayout.cs` dan tesnya

**Interfaces:**
- Consumes: `EditorSession`, `StepPanelLayout`, `SegmentTrack`, `EditorCommand.Back`, `ListNavigation`, `DoubleClick`, `TitleBar.ShowBack`/`Unsaved`, `StatusMessage()`.
- Produces (`EditorPage`, kelas jendela "Precisio.EditorPage", `WS_CHILD` + `WS_EX_CONTROLPARENT`, dari bawah title bar sampai garis bawah): `static EditorPage Open(IEditorHost host, HWND parent, RECT bounds, Palette palette, Fonts fonts, uint dpi)`, `string? Error` (kesalahan isian panel), `TranslateShortcut(MSG*)`, `SwallowsClick(MSG*)`, `PressEnter()`, `PressEscape()`, `CommitFocusedField()`, `InsertRecording(StepList)`, `PlaybackChanged()`, `HotkeysChanged()`, `ApplyLanguage()`, `SetTheme(Palette, Fonts, uint, RECT)`, `Close()`. Font dan palet dipinjam dari jendela utama.
- `IEditorHost` menjadi: `Session`, `Hotkeys`, `Window` (pemilik menu dan dialog), `Save()`, `DocumentChanged()`, `Modal<T>`, `ErrorChanged()`, `Back()`, `IsPlaying`, `PlaybackPosition`.

- [ ] **Step 1: Halaman.** Bilah alat 56 px (Tambah langkah `Primary` di kiri, Simpan `Secondary` di kanan, 36 px), garis, daftar sampai garis bawah. `MainWindow` memegang `EditorSession? _editing` (dibuat saat "Edit langkah"/"Baru", dibuang di `SetDocument`) dan `EditorPage? _editorPage`; satu fungsi menentukan kontrol mana yang tampil dari `_settingsPage`, `_editorPage`, `_page`, dan satu fungsi menentukan judul, `Detail`, `Unsaved`, dan `ShowBack`. Halaman berada tepat setelah tombol tab di urutan z, jadi `Tab`: title bar, halaman, Rekam, Putar. `_record`/`_play` tetap tombol jendela utama; labelnya dibaca dari keadaan ("Rekam di sini", "Uji putar", "Berhenti") dan `_play` menjadi `Outline` di editor. Baris status yang diam menampilkan "Siap" dan `StepText.Summary`.
- [ ] **Step 2: Panel.** Kontrol dibuat menurut urutan `PanelField`, lalu Duplikat, Hapus, ✕, dan ditempatkan dari `StepPanelLayout`. Judul: jenis langkah (`BodyStrong`) + "langkah n" (`Small`, `Muted`). Nama singkat di label (Tombol, Pilih, Keyboard, Mouse; `InspectorPositionCursor` Indonesia menjadi "Kursor saat itu"), nama lengkap untuk pembaca layar. ▾ di ujung kolom tombol: kolom dan tombolnya masing-masing menggambar separuh bingkai yang sama. Jarak dalam kolom panel 10/8/6 px, teks `Select` berakhir 28 px dari kanan.
- [ ] **Step 3: Buka dan tutup panel.** Terbuka bila ada pilihan, tertutup lewat ✕, `Esc`, atau pilihan yang hilang; daftar lalu memanggil `ListScroll.Reveal`. Selama tombol mouse ditekan di daftar, panel yang tertutup menunggu sampai dilepas atau menu klik kanannya ditutup. Klik kedua yang memenuhi `DoubleClick.Completes` dan jatuh di luar daftar ditelan. Tanda lipat bekerja tanpa membuka panel.
- [ ] **Step 4: Pesan dialog.** `IsDialogMessage` mengirim `IDOK`/`IDCANCEL` ke jendela utama, yang meneruskannya ke halaman yang terbuka (`PressEnter`, `PressEscape`). `Program` memanggil `window.TranslateShortcut` dan `window.SwallowsClick`; cabang `EditorWindow.Current` dihapus. Pintasan editor mati selama Pengaturan terbuka.
- [ ] **Step 5:** `dotnet build`, `dotnet test`, lalu uji di aplikasi:
  1. "Edit langkah" tidak membuat jendela top-level baru; ukuran jendela sama; daftar penuh, tidak ada yang dipilih, fokus di daftar.
  2. Setiap jenis langkah dan setiap keadaan panel di tabel spec: tangkapan layar dibandingkan dengan FigCraft.
  3. ←, `Alt+←` (juga dari kolom ketik): kembali ke tab Macro, fokus di "Edit langkah", kartu file "· belum disimpan"; buka lagi: pilihan dan `Ctrl+Z` masih ada; urungkan semuanya: titik dan "belum disimpan" hilang.
  4. `Esc` dari kolom ketik menerapkan isian dan menutup panel; `Esc` selagi menangkap hanya membatalkan tangkapan.
  5. Klik ganda, klik kanan, dan seret pada kartu terbawah selagi panel tertutup: tidak ada langkah yang terhapus, seret memindahkan langkah.
  6. Urutan `Tab`: title bar (← dulu), Tambah langkah, Simpan, daftar, isian panel, Duplikat, Hapus, ✕, Rekam di sini, Uji putar.
  7. Pengaturan dari editor, Simpan dengan bahasa dan tema lain: kembali ke editor yang sudah berganti bahasa dan tema, pilihan dan riwayat tetap. `WM_DPICHANGED` 144 dan kembali 96: susunan sama.
  8. Pembaca layar: nama semua kontrol halaman tidak kosong (dump MSAA), kolom salah menyebut kesalahannya.

### Task 9: App: rekam, putar, hotkey, dan menutup dari editor

**Files:**
- Modify: `src/Precisio.App/MainWindow.cs`, `MainWindow.Macro.cs`, `MainWindow.Tray.cs`

- [ ] **Step 1:** `RecordOrStop` dan `PlayOrStop` menerapkan kolom panel yang fokus lebih dulu, lalu tetap di editor. `StartOrStop` (`F6`) menutup editor dan menampilkan tab Auto Clicker; isian putar yang salah menutup editor dan menunjuk kolomnya di tab Macro. ← nonaktif selama berjalan. `_recordIntoEditor` diganti "editor sedang terbuka", karena editor tidak bisa ditutup selagi merekam.
- [ ] **Step 2:** `WM_CLOSE`: abaikan bila dialog lain masih terbuka; hentikan yang berjalan (rekaman yang sedang berjalan disimpan dulu ke macro); terapkan kolom yang fokus; bila macro berubah, tampilkan jendelanya lalu `ConfirmDiscard()`; Batal atau simpan yang gagal membiarkan jendela terbuka. Kartu file menulis "· belum disimpan" selama `IsDirty`.
- [ ] **Step 3:** Build, tes, lalu uji di aplikasi (hotkey dikirim sebagai pesan `HotkeyMessage`):
  1. Uji putar dan Rekam di sini dari editor: status, tombol Berhenti, dan tanda langkah yang diputar tampil; ← nonaktif lalu aktif lagi.
  2. Ketik durasi baru tanpa `Enter`, lalu `F9`: durasi baru yang diputar. Ketik "abc", lalu `F9`: durasi lama yang diputar, kolom tetap merah, pesannya kembali setelah selesai.
  3. `F6` dari editor: tab Auto Clicker, jendela seukuran, perubahan macro tetap ada.
  4. ✕ dengan macro berubah, dari tab Auto Clicker, Macro, editor, dan Pengaturan: satu pertanyaan; Batal membiarkan semuanya. Tanpa perubahan: langsung tertutup.
  5. ✕ selagi macro diputar dan selagi merekam; Keluar dari tray dengan macro berubah: jendelanya tampil dulu.

### Task 10: Pemeriksaan, dokumen, dan bersih-bersih

**Files:**
- Modify: `CLAUDE.md` (tab Macro, editor di jendela utama, panel, ukuran jendela tetap, pesan di baris status, Pengaturan), catatan di `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`, `2026-12-11-macro-editor-6b-design.md`, `2026-12-12-settings-in-main-window-design.md`, `2026-12-12-tray-design.md`; `docs/design/Precisio-UI.figcraft`

- [ ] **Step 1:** Publish AOT tanpa warning; catat ukuran `.exe`. RAM privat dan CPU idle di tab Auto Clicker dan di editor: tidak lebih dari 6,6 MB dan 0%. Dengan macro 350.000 langkah: RAM setelah sepuluh kali bolak-balik ← tidak naik terus.
- [ ] **Step 2:** Tangkapan layar setiap halaman dan setiap jenis langkah, dua bahasa, dua tema, 100% dan 150%; ukuran jendela diukur di setiap halaman, dengan dan tanpa pesan, dan sama.
- [ ] **Step 3:** Perbarui dokumen. Cari sisa `EditorWindow`, `InspectorLayout`, "jendela terpisah", dan kunci `Strings` yang tidak dipakai.
- [ ] **Step 4:** Hapus ketiga papan "Usulan 2026-12-24" di FigCraft (gambarnya sudah jadi layar resmi); periksa lagi frame resmi.
- [ ] **Step 5:** `dotnet build` dan `dotnet test` sekali lagi, lalu lapor dan minta izin commit.
