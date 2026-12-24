# 7.4: logo `.ico`, ikon tray, minimize ke tray

Tahap 7.4 dari "Tray dan settings". Melanjutkan Pengaturan 7.2 dan 7.3.

## Tujuan

- Precisio punya ikon sendiri di `.exe`, taskbar, Alt+Tab, dan tray. Saat ini Windows memakai ikon bawaannya.
- Pilihan "Minimize ke system tray" di Pengaturan › Umum. Saat aktif, minimize menyembunyikan jendela ke tray, dan
  hotkey tetap bekerja.
- Selama tersembunyi, ikon tray memberi tahu apakah ada yang berjalan, dan menyediakan jalan untuk berhenti.

Bukan tujuan: menutup (✕) ke tray, mulai tersembunyi saat Windows menyala, satu instance saja, notifikasi balon,
atau memulai auto clicker atau macro dari menu tray (hotkey sudah melakukannya).

## Keputusan pemilik

- Opsi **B**: ikon tray adalah jalan kembali ditambah status. Ikon berubah selama auto clicker, rekam, atau putar
  berjalan; tooltip menyebut apa yang berjalan; menu punya "Hentikan" selama ada yang berjalan.
- Sisanya diserahkan ke implementer ("kerjakan dengan pilihan kamu"); keputusan di bawah adalah pilihan implementer.

## Pendekatan

Dipertimbangkan (dari percakapan):

1. **A. Jalan kembali saja:** ikon hanya untuk menampilkan jendela, menu Tampilkan dan Keluar.
2. **B. Jalan kembali plus status (dipilih pemilik):** seperti A, ditambah tanda berjalan di ikon, tooltip, dan
   Hentikan. Saat jendela tersembunyi, ikon itu satu-satunya tanda bahwa Precisio sedang mengklik atau memutar.
3. **C. Panel kendali:** seperti B, ditambah Mulai, Rekam, Putar, dan Pengaturan di menu. Mengulang hotkey.

Cara menggambar ikon tray:

1. **Digambar saat berjalan dengan kode logo yang sama dengan title bar (dipilih).** Ukurannya pas dengan DPI
   taskbar, warnanya mengikuti tema taskbar, dan tanda status ditambahkan tanpa file ikon per keadaan.
2. Beberapa file `.ico` per keadaan dan tema. Ditolak: empat sampai enam file yang harus selalu sama dengan logo.

## Perilaku

### Logo `.ico` (aplikasi, taskbar, Alt+Tab)

- Bentuknya sama dengan logo title bar (`2026-12-11-custom-title-bar-design.md`): kotak sudut 5/18, cincin
  diameter 9/18 tebal 1,5/18, titik diameter 2/18. Kotak `#18181B`, cincin dan titik `#FAFAFA` (Primary dan
  PrimaryForeground mode terang), ditambah tepi dalam `#52525B` setebal 1/48 ukuran (minimal 1 px) supaya kotak
  gelap tetap terlihat di taskbar gelap.
- Di bawah 18 px, cincin dan titik tetap berukuran seperti pada 18 px dan cincin setebal 2 px; lebih tipis dari itu
  cincinnya menjadi abu-abu kabur di 16 px. Aturan ini juga di `Ui/Logo`, jadi title bar pada 100% tidak berubah.
- `src/Precisio.App/Resources/Precisio.ico`, ukuran 16, 20, 24, 32, 40, 48, 64, 256 (PNG di dalam ICO). Dibuat oleh
  `tools/logo/New-PrecisioIcon.ps1` (GDI+ lewat System.Drawing, anti-alias dan pixel offset half seperti `Canvas`),
  hasilnya di-commit. Jalankan ulang skrip itu bila logo berubah.
- Dipasang lewat `<ApplicationIcon>` (resource ikon ID 32512), yang ikut ke `.exe` Native AOT. Semua kelas jendela
  memakainya (`hIcon` dan `hIconSm`), jadi taskbar dan Alt+Tab memakai ikon ini.

### Ikon tray

- Ada **hanya selama jendela utama tersembunyi** di tray. Jendela yang terlihat sudah tampak di taskbar.
- Digambar saat berjalan (`Ui/TrayIcon`) pada ukuran ikon kecil DPI sistem (`SM_CXSMICON`), dengan kode logo yang
  sama dengan title bar (`Ui/Logo`). Warna mengikuti tema **taskbar** (`SystemUsesLightTheme`, bukan tema aplikasi):
  taskbar terang memakai kotak gelap, taskbar gelap memakai kotak terang, seperti logo title bar di tiap mode.
  Digambar ulang saat tema Windows berubah.
- Tanda status: titik di pojok kanan bawah, diameter 7/16, dengan celah transparan 1,5/16 di sekelilingnya. Hijau
  (`Success`) selama auto clicker atau macro berjalan, merah (`DestructiveText`) selama merekam, sama dengan titik di
  baris status. Tanpa titik saat diam.
- Tooltip: "Precisio" saat diam; "Precisio: auto clicker berjalan", "Precisio: macro diputar", atau "Precisio:
  merekam macro".
- Klik kiri, atau Enter/Space saat ikon terpilih dengan keyboard: tampilkan jendela.
- Klik kanan, atau tombol menu/Shift+F10: menu
  - **Tampilkan Precisio** (item default, tebal)
  - **Hentikan** selama auto clicker atau macro berjalan (sama dengan hotkey darurat), atau **Berhenti merekam**
    selama merekam
  - pemisah
  - **Keluar**
- Menu tray dihitung sebagai dialog (`Modal`): hotkey tidak memulai apa pun selama menu terbuka; hotkey darurat
  tetap bekerja.
- Explorer dimulai ulang (`TaskbarCreated`): ikon ditambahkan lagi. Bila gagal, jendela muncul minimized di taskbar
  supaya Precisio tetap terlihat.
- Ikon pakai `uID`, bukan GUID (GUID terikat ke path `.exe`, padahal Precisio portabel).

### Minimize ke tray

- Pengaturan baru `MinimizeToTray`, default mati, disimpan di `settings.json` (`minimizeToTray`). Checkbox
  "Minimize ke system tray" di Pengaturan › Umum, di bawah "Selalu di atas" dengan jarak 12, seperti desain.
  Kembalikan default mematikannya.
- Saat aktif, setiap minimize jendela utama (tombol title bar, klik tombol taskbar, Win+↓, Win+M, menu sistem)
  menyembunyikan jendela dan menambah ikon tray. Ditangkap di `WM_SIZE` dengan `SIZE_MINIMIZED`, jadi semua jalan
  tertangani. Bila ikon gagal ditambahkan, jendela tetap minimized di taskbar.
- Nama dan tooltip tombol minimize menjadi "Minimize ke tray" selama pilihan ini aktif.
- Editor dan Pengaturan adalah halaman di jendela utama, jadi ikut tersembunyi dan tampil bersamanya.
- Tampilkan: `SW_RESTORE`, lalu jendela dibawa ke depan (klik pada ikon tray memberi Precisio izin itu). Ikon
  tray dihapus setiap kali jendela muncul lagi (`WM_WINDOWPOSCHANGED` dengan `SWP_SHOWWINDOW`; `WM_SHOWWINDOW`
  tidak dikirim saat jendela tersembunyi yang minimized dipulihkan).
- Keluar: sama dengan menutup jendela utama. Bila macro berubah dan belum disimpan, jendela ditampilkan dulu supaya
  pertanyaan "simpan perubahan?" terlihat.
- Hotkey yang gagal memulai auto clicker karena isian salah saat jendela tersembunyi: jendela ditampilkan tanpa
  diaktifkan, supaya pesan kesalahannya terlihat.
- Posisi jendela: posisi terakhir yang tidak minimized diingat (`WM_MOVE`), jadi keluar dari tray menyimpan posisi
  yang benar, bukan posisi saat aplikasi dibuka.

### Berhenti merekam dari menu tray (Core, dites)

Klik kanan pada ikon tray dan klik pada item menu terekam oleh hook mouse. `MacroRecorder.Finish` menerima
`RecordingCut`:

- `None`: hotkey, penuh, atau jendela ditutup. Semua disimpan.
- `LastPress`: tombol Rekam/Berhenti Precisio. Tekanan terakhir yang bisa menekan tombol (klik kiri, Space, Enter)
  dan sesudahnya dibuang. Sama dengan perilaku sebelumnya.
- `MenuOpen`: menu tray. Tekanan terakhir yang membuka menu konteks (tombol kanan mouse atau tombol Menu `0x5D`) dan
  sesudahnya dibuang. Bila tidak ada, sama dengan `LastPress`.

## Batasan yang diketahui

- Klik kiri pada ikon tray untuk menampilkan jendela saat merekam tetap terekam, sama dengan klik pada tombol
  taskbar sekarang.
- Auto clicker "posisi kursor" yang berjalan saat menu tray terbuka bisa mengklik item menu yang ditunjuk kursor.
- Menjalankan `Precisio.exe` lagi saat satu sudah di tray membuka instance kedua.
- Teks baru hanya bahasa Indonesia; bahasa Inggris di 7.5.

## Yang diubah

- Core: `AppSettings.MinimizeToTray`, `SettingsDto`, `SettingsFile`; `RecordingCut` dan `MacroRecorder.Finish`.
- App: `Ui/Logo` (dipakai `TitleBar` dan `TrayIcon`), `Ui/TrayIcon`, `Canvas` (gambar di bitmap ARGB),
  `Window.RegisterClass` (ikon), `TitleBar.MinimizesToTray`, `MainWindow` (tray, minimize, posisi),
  `SettingsWindow` dan `SettingsChoice`, `RecordingSession`, `Strings.resx`, csproj (`ApplicationIcon`).
- `tools/logo/New-PrecisioIcon.ps1`, `Resources/Precisio.ico`.
