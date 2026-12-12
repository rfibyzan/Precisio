# Pengaturan di Jendela Utama Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ⚙ menampilkan Pengaturan di dalam jendela utama, menggantikan isi tab sampai Batal atau Simpan, bukan membuka jendela kedua.

**Architecture:** `SettingsWindow` (top-level) menjadi `SettingsPage`, jendela anak (`WS_CHILD`, `WS_EX_CONTROLPARENT`) yang diletakkan `MainWindow` di bawah title bar-nya. Selama halaman terbuka, `MainWindow` menyembunyikan kontrol tab, tidak menggambar isi tab, dan menyesuaikan tingginya ke halaman. Title bar milik `MainWindow`: ⚙ tampak aktif, Pin nonaktif.

**Tech Stack:** C# 14, .NET 10, Win32 lewat CsWin32, Native AOT. Tanpa library baru.

**Spec:** `docs/superpowers/specs/2026-12-12-settings-in-main-window-design.md`; desain di `docs/design/Precisio-UI.figcraft` (frame "Pengaturan (ID)", "Settings (EN)", dan versi Dark).

## Global Constraints

- `dotnet build` (0 warning, `TreatWarningsAsErrors`) dan `dotnet test` lulus sebelum tiap commit; publish AOT bersih dari `IL2xxx`/`IL3xxx`.
- Teks UI hanya lewat `Strings` (`Resources/Strings.resx` + `Strings.en.resx`); tidak ada kunci baru yang dibutuhkan (`TitleSettings`, `AppTitle` sudah ada).
- Pengaturan baru berlaku setelah Simpan; Esc tidak membatalkan (Esc bisa dipilih sebagai hotkey).
- Selama Pengaturan terbuka hotkey tidak memulai apa pun (`_modalDepth`); berhenti darurat tetap bekerja.
- Warna dari `Palette`, ukuran desain 96 DPI lewat `Scale.By`.
- Uji di aplikasi sungguhan hanya dengan pesan yang di-post ke jendela Precisio dan `PrintWindow`; jangan `SendKeys`/`SendInput` (pengguna memakai PC yang sama).
- Commit pakai Conventional Commits berbahasa Indonesia di branch `feat/settings-in-main-window`.

## Review Focus

1. Enter di halaman: pada tombol yang fokus menekan tombol itu, di tempat lain menyimpan. `IsDialogMessage` mengirim IDOK ke jendela utama (root), bukan ke panel, jadi jendela utama harus meneruskannya (Task 2, langkah uji 3).
2. Kolom hotkey sedang menangkap lalu halaman ditutup lewat ⚙ atau ✕: tangkapan berhenti dan hook tidak lagi meneruskan tombol ke kolom yang sudah hilang (Task 2, langkah uji 5).
3. Tab berputar di kontrol halaman dan tombol title bar saja, tidak masuk ke kontrol tab yang tersembunyi (Task 2, langkah uji 4).
4. Tinggi jendela: bertambah saat pesan bentrok hotkey muncul di halaman, lalu kembali ke tinggi tab saat halaman ditutup (Task 2, langkah uji 2 dan 6).
5. Tema Windows berganti saat halaman terbuka: halaman ikut berganti warna (Task 2, langkah uji 7).

---

### Task 1: Title bar: ⚙ aktif dan fokus ke tombol title bar

**Files:**
- Modify: `src/Precisio.App/Ui/TitleBar.cs`

**Interfaces:**
- Produces: `public bool SettingsActive { get; set; }` (⚙ digambar dengan isian aktif seperti Pin saat `Pinned`), `public void Focus(TitleButtons kind)` (`SetFocus` ke tombol itu bila ada). `SetEnabled(TitleButtons, bool)` sudah ada.

- [ ] **Step 1:** Tambah `SettingsActive`: setter menyimpan nilai dan meng-invalidate tombol ⚙; cat ⚙ memakai isian yang sama dengan Pin saat `Pinned` (cari cabang gambar Pin di `TryDrawItem`/painter tombol title bar).
- [ ] **Step 2:** Tambah `Focus(TitleButtons kind)` memakai `Find(kind)`.
- [ ] **Step 3:** `dotnet build` → 0 warning, 0 error.
- [ ] **Step 4:** Commit `feat: title bar menandai ⚙ aktif`.

### Task 2: SettingsPage di dalam MainWindow

**Files:**
- Rename + modify: `src/Precisio.App/SettingsWindow.cs` → `src/Precisio.App/SettingsPage.cs` (`git mv`)
- Modify: `src/Precisio.App/MainWindow.cs`, `MainWindow.Drawing.cs`, `MainWindow.Tray.cs:53`, `src/Precisio.App/Program.cs:73-76`

**Interfaces:**
- Consumes: Task 1 (`SettingsActive`, `Focus`, `SetEnabled`).
- Produces (`internal sealed unsafe class SettingsPage : Window`):
  - `public static SettingsPage Open(HWND parent, int top, SettingsChoice current, Palette palette, Fonts fonts, uint dpi, Action<SettingsChoice> onSave, Action<HWND?> setCapture, Action heightChanged, Action onClosed)`: membuat panel di `(0, top)` selebar `S(400)`, fokus ke kolom hotkey pertama.
  - `public int PageHeight { get; }`: tinggi panel dalam piksel fisik (dari `LayoutWith`, tanpa title bar; isi mulai `S(16)` dari atas panel).
  - `public void Cancel()`, `public void PressEnter()`, `public void CancelCapture()`, `public void SetTheme(Palette palette, Fonts fonts, uint dpi, int top)`.

- [ ] **Step 1: Ubah kelasnya.** `SettingsWindow` → `SettingsPage`, `ClassName` `"Precisio.SettingsPage"`. Gaya `WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN`, ex-style `WS_EX_CONTROLPARENT`, parent = jendela utama. Buang: `TitleBar` dan semua pemakaiannya, `CenterOnOwner`, `WindowSize`/`AdjustWindowRectExForDpi`, `WM_DPICHANGED`, `WM_SETTINGCHANGE`, `WM_CLOSE`, `WindowTheme.ApplyTitleBar`, `Current`, dan pemilikan `_fonts` (font dipinjam dari jendela utama; jangan di-`Dispose` di `WM_NCDESTROY`). `Layout()` mengubah ukuran panel (`SetWindowPos` lebar `S(400)` × `PageHeight`) dan memanggil `heightChanged` bila tinggi berubah. `OnCommand` tidak lagi menerima `IdOk`/`IdCancel`; logika Enter pindah ke `PressEnter()` (tombol terfokus milik panel selain Simpan → `BM_CLICK`, selain itu `Save()`). `Close()` memanggil `onClosed` lalu `DestroyWindow`. `WM_LBUTTONDOWN` tetap membatalkan tangkapan; `CancelCapture()` melakukan hal yang sama dari luar. `SetTheme` menyimpan nilai baru, memanggil `HotkeyField.SetTheme`, memindah panel ke `top`, `Layout()`, dan menggambar ulang. Menu bahasa memakai `PopupChoice.ChooseIndex(parent, ...)` dengan owner jendela utama.
- [ ] **Step 2: Sambungkan di MainWindow.** Field `SettingsPage? _settingsPage`.
  - `OpenSettings()`: bila `_settingsPage` ada → `_settingsPage.Cancel()` dan selesai (⚙ kedua = Batal). Bila `IsRunning` → tidak apa-apa. Selain itu: `_modalDepth++`, sembunyikan tombol tab dan semua kontrol halaman tab (`ShowWindow(SW_HIDE)` untuk `_tabAutoClicker`, `_tabMacro`, dan semua `_buttons`/`_fields` yang punya `Page`), `_titleBar.Title = Strings.TitleSettings`, `SettingsActive = true`, `SetEnabled(TitleButtons.Pin, false)`, buka halaman di `top = _titleBar.Bottom(_dpi)`, lalu `Layout()`. Jendela utama tidak lagi di-`EnableWindow(false)`.
  - `heightChanged` → `Layout()`. `onClosed` → `SetCaptureTarget(null)`, `_modalDepth--`, `_settingsPage = null`, judul `Strings.AppTitle`, `SettingsActive = false`, `SetEnabled(Pin, true)`, tampilkan tombol tab, `ShowPage(_page)`, `Layout()`, `Invalidate`, `_titleBar.Focus(TitleButtons.Settings)`.
  - `LayoutWith`: bila `_settingsPage` terbuka, `_titleBar.Layout(...)`, `_texts.Clear()`, `_clientHeight = _titleBar.Bottom(_dpi) + _settingsPage.PageHeight`, kosongkan rect yang dicat (`_tabTrack`, `_footerLine`, `_statusRect`, banner), lalu return.
  - `Paint`: bila halaman terbuka, cukup latar dan title bar.
  - `OnCommand(IdOk)`: bila halaman terbuka dan fokus bukan tombol title bar → `_settingsPage.PressEnter()`. Esc (IDCANCEL, id 2) tidak melakukan apa pun selama halaman terbuka.
  - `WM_LBUTTONDOWN` dan `WM_NCLBUTTONDOWN` di jendela utama → `_settingsPage?.CancelCapture()` sebelum penanganan biasa.
  - `ApplyTheme()` dan `OnDpiChanged()` → `_settingsPage?.SetTheme(_palette, _fonts, _dpi, _titleBar.Bottom(_dpi))` sebelum `Layout()`; font lama baru di-`Dispose` setelah halaman memegang yang baru.
  - `WM_CLOSE`: `SettingsWindow.Current?.Cancel()` → `_settingsPage?.Cancel()`.
  - `MainWindow.Tray.cs:53`: `SetForegroundWindow(Handle)`. `Program.cs`: hapus cabang `SettingsWindow.Current` dari `dialogLike`.
- [ ] **Step 3: Build.** `dotnet build` → 0 warning; `dotnet test` → semua lulus (743).
- [ ] **Step 4: Uji di aplikasi (pesan di-post saja, tangkapan `PrintWindow`).** Jalankan build Debug, klik ⚙ dengan `BM_CLICK`. Harus:
  1. Tidak ada jendela top-level baru milik proses; jendela utama berjudul "Settings", tab tersembunyi, isi Pengaturan terlihat (bandingkan dengan frame FigCraft).
  2. Tinggi jendela = title bar + halaman.
  3. Post `WM_KEYDOWN VK_RETURN` ke tombol Batal yang difokus → halaman tertutup tanpa menyimpan; buka lagi, Enter di kolom hotkey → Simpan.
  4. Tab berpindah hanya di antara kontrol halaman dan tombol title bar (cek `GetFocus` setelah beberapa `WM_KEYDOWN VK_TAB` ke root lewat `IsDialogMessage`).
  5. Klik kolom hotkey (mulai menangkap), lalu `BM_CLICK` ⚙ → halaman tertutup, `HotkeyFilter.Capturing` mati (F6 sungguhan tidak diperlukan; cek bahwa kolom tidak ada dan tab tampil).
  6. Buat bentrok hotkey (dua aksi dengan tombol sama lewat kolom) → jendela memanjang; Batal → tinggi kembali sama dengan sebelum ⚙.
  7. Post `WM_SETTINGCHANGE "ImmersiveColorSet"` setelah mengganti tema lewat halaman tidak perlu; cukup Simpan dengan tema Gelap lalu buka lagi → halaman gelap.
- [ ] **Step 5:** Commit `feat: Pengaturan tampil di jendela utama`.

### Task 3: Dokumen dan ukuran

**Files:**
- Modify: `CLAUDE.md` (bagian "Pengaturan" dan "Umum" yang menyebut jendela terpisah), `docs/superpowers/specs/2026-12-12-settings-window-design.md` (catatan di atas: cara membuka diganti spec 2026-12-12-settings-in-main-window), `docs/design/Precisio-UI.figcraft` (sudah diubah, ikut di-commit).

- [ ] **Step 1:** CLAUDE.md: "Jendela terpisah, dibuka dari tombol ⚙ …" → halaman di jendela utama (⚙ membuka, ⚙ lagi = Batal, Pin nonaktif, tab kembali setelah Batal/Simpan). "Selama Pengaturan terbuka jendela utama nonaktif" → "isi tab tersembunyi dan hotkey tidak memulai apa pun".
- [ ] **Step 2:** Publish AOT (`publish10.cmd` di scratchpad; tutup dulu instance yang mengunci `publish\Precisio.exe` hanya bila milik sesi ini) → tanpa warning IL; catat ukuran `.exe` dan RAM privat idle (target < 10 MB).
- [ ] **Step 3:** `dotnet build` + `dotnet test` lulus, commit `docs: Pengaturan di jendela utama` beserta spec, plan, dan file desain.
