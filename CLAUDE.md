# CLAUDE.md

Panduan ini untuk Claude Code saat bekerja di repo **Precisio**. Solution dan proyek sudah dibuat (lihat "Bootstrap proyek"); engine auto clicker di Core dan Win32 sudah ada beserta tesnya.

**Bahasa:** aplikasi, desain, README, dan komentar kode hanya berbahasa Inggris (sejak 24 Desember 2026). Catatan internal (file ini, `docs/superpowers`, `docs/research`) dan pesan commit berbahasa Indonesia. Catatan itu menyebut label dengan nama Indonesianya; di aplikasi: Pengaturan = Settings, Simpan = Save, Batal = Cancel, Kembalikan default = Restore defaults, Tampilan = Appearance, Ikuti Windows/Terang/Gelap = Follow Windows/Light/Dark, Selalu di atas = Always on top, Baru = New, Buka… = Open…, Edit langkah = Edit steps, Rekam = Record, Putar = Play, Rekam di sini = Record here, Uji putar = Test play, Siap = Ready, Tambah langkah = Add step, Duplikat = Duplicate, Hapus = Delete, Kelompokkan = Group, Ulangi = Repeat, Tahan sambil = Hold while, Tekan/Tahan/Mulai tahan/Lepas = Press/Hold/Start holding/Release, Klik mouse = Mouse click, Gerak kursor = Move cursor, Tombol keyboard = Keyboard key, Ketik teks = Type text, Pilih di layar = Pick on screen, Tampilkan Precisio/Hentikan/Keluar = Show Precisio/Stop/Exit.

## Tentang proyek

Precisio adalah aplikasi desktop Windows yang menggabungkan dua alat:

1. **Macro recorder & player** (seperti TinyTask): merekam input mouse dan keyboard, lalu memutarnya ulang.
2. **Auto clicker** (seperti OP Auto Clicker): klik otomatis dengan interval, tombol, dan posisi yang bisa diatur.

Prinsip produk: ringan, satu file `.exe` portabel, tanpa instalasi, UI kecil dan cepat dipakai lewat hotkey global. Nama, ikon, dan tampilan harus orisinal (jangan meniru aset atau UI aplikasi lain).

## Fitur

### Auto clicker
- Interval klik: jam, menit, detik, milidetik (minimum 1 ms; peringatkan jika < 10 ms).
- Tombol mouse: kiri, kanan, tengah. Jenis klik: single, double.
- Pengulangan: jumlah tertentu, atau terus sampai dihentikan.
- Posisi: lokasi kursor saat ini, atau koordinat tetap (dengan tombol "pick location").
- Opsi acak (jitter) untuk interval dan posisi agar tidak terlalu seragam.

### Macro recorder/player
- Rekam: mouse move, klik (kiri, kanan, tengah, X1, X2), scroll vertikal dan horizontal, key down/up, beserta jeda waktu antar event.
- Putar: kecepatan 0.25x sampai 100x, ulang N kali / terus / selama durasi tertentu.
- Simpan dan buka macro sebagai file `.precisio` (JSON, berversi).
- Opsi "kompilasi" ke `.exe` mandiri adalah fitur lanjutan, bukan prioritas awal.
- Tab Macro: Baru (membuka editor pada macro baru), Buka…, Simpan (aktif hanya bila ada perubahan atau macro belum pernah disimpan), Edit langkah, kecepatan, pengulangan, Rekam (`F8`), dan Putar (`F9`). Kartu file menulis "belum disimpan" selama macro berubah. File di atas 64 MB ditolak (`MacroFile.MaxBytes`), dan file yang gagal dibuka tidak mengganti macro yang sedang terbuka.

### Editor macro (susun manual)
Macro adalah daftar langkah yang disusun seperti blok kode. Langkah bisa disusun tangan tanpa merekam, diisi dari rekaman, atau campuran keduanya ("Rekam di sini" menyisipkan hasil rekaman setelah langkah terpilih). Editor adalah halaman di dalam jendela utama (`EditorPage`, desain di `docs/superpowers/specs/2026-12-24-editor-in-main-window-design.md`), dibuka dari tab Macro lewat "Edit langkah" atau "Baru". Model macro dan aturan langkahnya ada di `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`.

Halaman editor:
- Menggantikan tab dan isinya sampai ← di title bar (di tempat logo) atau `Alt+←`. Kembali tidak bertanya: perubahan tetap di macro yang terbuka, dan pilihan, lipatan, serta riwayat urungkan disimpan `EditorSession` (Core) sampai macro lain dibuka, dibuat, atau direkam.
- Hanya daftar dan panelnya milik `EditorPage`. Tombol Rekam dan Putar ("Rekam di sini", "Uji putar") serta baris status tetap milik jendela utama. ← nonaktif selama ada yang berjalan; menyunting tetap bisa.
- Boleh tanpa pilihan (`Selected` = -1): langkah baru dan rekaman lalu masuk di akhir. Panel pengaturan muncul di bawah daftar saat ada pilihan, dan ditutup dengan ✕ atau `Esc`. Tingginya selalu 189 px dengan isian paling banyak dua baris; letak dan lebarnya dari `StepPanelLayout` (Core, dites), jangan menaruh kontrol panel dengan angka di App.
- Panel yang tertutup baru terbuka saat tombol mouse dilepas, dan klik kedua dari klik ganda yang jatuh di luar daftar ditelan (`DoubleClick` di Core), supaya tidak menekan Hapus yang baru muncul di bawah kursor.
- `F6` di editor pindah ke tab Auto Clicker lalu mulai; `F9` menerapkan isian yang sedang diketik, lalu memutar.

Jenis langkah:
- **Wait:** membiarkan waktu berlalu. Selain aksi "Tahan", hanya langkah ini yang memakan waktu.
- **Klik mouse:** tombol kiri, kanan, tengah, X1, X2; aksi klik sekali, klik ganda, tahan.
- **Scroll:** arah atas, bawah, kiri, kanan; jumlah tik roda (1 tik = `WHEEL_DELTA` 120).
- **Gerak kursor:** pindah ke posisi tanpa klik.
- **Tombol keyboard:** satu tombol atau kombinasi (misalnya `Ctrl+S`); aksi tekan, tahan.
- **Ketik teks:** satu string, dikirim sebagai karakter Unicode (`KEYEVENTF_UNICODE`), tidak bergantung layout keyboard.

Jenis blok (berisi langkah lain, boleh bersarang sampai 8 tingkat):
- **Ulangi:** N kali (1–1.000.000) atau terus sampai dihentikan.
- **Tahan sambil:** menahan tombol keyboard atau mouse selama isi blok berjalan, lalu melepasnya.

Tiap langkah tampil sebagai kartu: kiri menunjukkan alatnya (tombol keyboardnya sendiri sebagai keycap, atau logo mouse dengan tombol yang dipakai terisi penuh), di sebelahnya keterangan kecil, dan di tepi kanan aksinya (desain di `docs/superpowers/specs/2026-12-23-simpler-hold-design.md`). "Tahan" punya durasi dan lepas sendiri (`HoldForStep`, di file `holdFor`); "Mulai tahan" menahan sampai langkah "Lepas". Keduanya bentuk hasil rekaman, dan hanya ditawarkan di panel selama langkahnya memang salah satunya (`StepForm.OfferedKeyActions`, `OfferedClickActions`); susunan tangan memakai Tahan atau Tahan sambil, yang lepas sendiri. Jangan menambah jenis langkah tersendiri untuk menahan: `StepDefaults.KindOf` memasukkan `HoldForStep` ke Tombol keyboard atau Klik mouse.

Aturan:
- Klik dan scroll punya posisi: koordinat tetap atau "posisi kursor saat itu". Koordinat tetap dipilih lewat mode "Pilih di layar" (overlay crosshair dengan koordinat live; klik untuk memilih, `Esc` untuk batal).
- Hotkey milik Precisio (yang sedang dipakai, default `F6`, `F8`, `F9`, `Esc`) tidak bisa ditangkap lewat kolom tombol; sediakan daftar pilihan tombol sebagai gantinya (`ChordBuilder.ListKeyGroups` mengikuti hotkey yang dipakai). Macro boleh menekan tombol-tombol itu, dan hotkey Precisio hanya bereaksi pada keyboard fisik.
- Peringatkan sebelum diputar bila macro berakhir dengan tombol yang masih ditahan, ada blok kosong, ada langkah sesudah "Ulangi terus", atau "Ulangi terus" tanpa Wait (`MacroAnalyzer`).
- Di akhir setiap putaran macro, dan saat playback berhenti (selesai, dibatalkan, darurat, atau gagal), lepaskan semua tombol keyboard dan mouse yang masih ditahan, supaya setiap putaran berjalan sama.
- Pintasan editor: `Alt+←` kembali, `Ins` tambah langkah, `Ctrl+D` duplikat, `Del` hapus, `Ctrl+G` kelompokkan ke blok, `Ctrl+Shift+G` buka kelompok, `Shift+klik`/`Shift+↑↓` pilih banyak, `←/→` lipat dan buka lipatan, `Alt+↑/↓` pindah, `Ctrl+Z`/`Ctrl+Y` urungkan/ulangi, `F8` rekam di sini, `F9` uji putar, `Ctrl+S` simpan.
- Pilihan (6c) adalah satu langkah atau deretan langkah berurutan di tingkat yang sama (`MacroEditor`); Hapus, Duplikat, Pindah, seret, dan Kelompokkan bekerja pada seluruh pilihan, panel pengaturan hanya untuk satu langkah. Lipatan blok hanya tampilan: tidak masuk riwayat urungkan dan tidak menandai macro berubah. Seret menjatuhkan pilihan di garis di atas sebuah baris (`MacroEditor.MoveTo`); di atas baris akhir blok berarti masuk ke blok itu. Klik kanan membuka menu baris. Baris yang menyebut tombol keyboard (Tombol keyboard, serta Tahan sambil dengan tombol keyboard) tidak punya logo: keycap tiap tombol menempati tempat logo (setinggi logo, 32 px). Semua kartu memakai susunan yang sama dalam satu baris: keycap atau logo, keterangan kecil `Muted`, lalu satu teks jelas di tepi kanan, yaitu aksinya: [F] … Press, [jam] 1 s … Wait (`StepText.Uses` dan `CardText`). Jangan menaruh teks jelas di kiri. Keterangan dimulai dengan waktu atau jumlahnya, karena kartu sempit memotong ujungnya. Baris tombol mouse tidak menulis nama tombolnya, karena logonya sudah menunjukkannya (`StepIcon.PaintMouse`; X1 dan X2 memakai namanya sebagai keycap), begitu pula arah Scroll. Kombinasi yang tidak muat memakai keycap kecil di baris pertama, lalu keterangan dan aksinya di baris kedua dengan susunan yang sama. Nomor langkah dan tanda lipat berada di luar kartu; kartu terpilih memakai `AccentMuted` dengan tepi `Primary`, dan cincin fokus daftar hanya tampil saat memakai keyboard (`ShowsFocus`). Kartu tidak menyempit di bawah 248 px (`LeastCard`): kartu yang bersarang lebih dalam melewati tepi kanan, dan daftarnya digeser ke samping (bilah geser, `Shift`+roda, atau roda/touchpad samping). Nomor langkah tetap di tempat. Memilih langkah menggeser daftar secukupnya sampai kartunya terlihat (`ListScroll.Reveal` di Core); tanda "sedang diputar" tidak menggeser ke samping. Jangan mengecilkan inden (32 px per tingkat). Nama untuk pembaca layar tetap kalimat `StepText.Title` ("Press F"). Semua tombol yang ditampilkan sebagai kotak (daftar langkah, penangkap tombol, kolom hotkey, baris status) digambar lewat `Ui/Keycaps`, jangan menggambar kotak sendiri; logo langkah (mouse, jam, Ulangi, dan lainnya) berdiri di keycap kosong yang sama (`Keycaps.PaintBlank`). Gerak kursor berturut-turut dengan hanya Wait di antaranya tampil terlipat sebagai satu baris "Move cursor ×N" (`StepRow.Run`): memilih baris itu memilih semua langkahnya, Shift+panah melompatinya, dan pilihan yang memotong lipatan membukanya.
- Panel pengaturan (6b, desain di `docs/superpowers/specs/2026-12-11-macro-editor-6b-design.md`) langsung menerapkan perubahan: pilihan saat dipilih, kolom ketik saat fokus keluar atau `Enter`, dan setiap perubahan menjadi satu langkah urungkan. Isian dibaca lewat `StepForm` (Core). Durasi memakai titik sebagai desimal (koma ditolak dengan pesan) dan satuan terbesar yang membuat angkanya bulat, jadi Wait rekaman tidak kehilangan presisi. Di kolom ketik, `Del`, `Ins`, `Ctrl+Z/Y`, dan `Alt+↑/↓` milik kolom (`EditorShortcuts` dengan `ShortcutFocus`). Isian yang salah diberi bingkai merah, dan pesannya tampil di baris status. Penangkap tombol (`Ui/KeyCaptureField`, `ChordBuilder`) menangkap satu kombinasi setelah diklik (atau `Space`/`Enter`), lalu berhenti sampai diklik lagi; selama tidak menangkap, pintasan editor tetap bekerja. Ia tidak menangkap `Tab` dan `Esc`; tombol dari daftar mengganti tombol utama, dan pengubah dari daftar ditambahkan atau dilepas dari kombinasi.

### Umum
- Satu jendela dengan satu ukuran: isi 400 × 662 px (96 DPI) untuk Auto Clicker, Macro, editor, dan Pengaturan, dengan atau tanpa pesan. Hanya skala monitor yang mengubahnya. Halaman baru harus muat di ukuran ini, jangan mengubah tinggi jendela mengikuti isi.
- Pesan tampil di baris status, menggantikan "Ready" (`StatusMessage`): kesalahan isian, lalu pesan terakhir, lalu peringatan macro; paling banyak dua baris 346 px. Selama berjalan atau merekam, baris itu selalu menampilkan status dan tombol berhentinya. Peringatan interval di bawah 10 ms ada di kanan judul "Interval".
- Menutup Precisio (✕, `Alt+F4`, atau Keluar di tray) menghentikan yang berjalan, memasukkan rekaman yang sedang berjalan ke macro (`RecordingCut.WindowClose` membuang tekanan yang menutup jendela), lalu bertanya bila macro belum disimpan.
- Hotkey global yang bisa diatur (default: `F6` start/stop auto clicker, `F8` rekam, `F9` putar, `Esc` darurat stop semua).
- Selalu ada jalan untuk berhenti: hotkey darurat harus tetap bekerja walau macro sedang berjalan. Hotkey darurat boleh diganti, tapi tidak bisa dikosongkan.
- Pengaturan disimpan di `%APPDATA%\Precisio\settings.json` (`SettingsFile` di Core, dites): tema, selalu di atas, minimize ke tray, hotkey, tab terakhir, posisi jendela utama, dan isian tab Auto Clicker serta Macro. Disimpan saat Simpan di Pengaturan, saat Pin ditekan, saat jendela utama ditutup, dan saat logoff (`WM_ENDSESSION`). Membaca tidak pernah gagal: file rusak memberi default, nilai yang tidak dikenal memberi default untuk nilai itu saja.
- Opsi "always on top" (tombol Pin di title bar) dan minimize ke system tray.

### Pengaturan
Halaman di dalam jendela utama (`SettingsPage`, desain di `docs/superpowers/specs/2026-12-12-settings-in-main-window-design.md`), dibuka dari tombol ⚙ di title bar (di kiri tombol pin). Halaman menggantikan tab dan isinya sampai Batal atau Simpan; ⚙ lagi sama dengan Batal, lalu tab terakhir (atau editor) kembali. Isinya:
- **Hotkey:** satu kolom per hotkey (mulai/berhenti auto clicker, rekam, putar, berhenti darurat). Klik kolom lalu tekan tombol atau kombinasi baru; klik di luar kolom untuk batal (Esc tidak dipakai untuk batal karena Esc sendiri bisa dipilih sebagai hotkey). Kolom diberi bingkai merah dan pesan pendek di bawah nama hotkeynya bila tombolnya sudah dipakai hotkey Precisio lain, dan Simpan ditolak. Hotkey dibaca lewat hook `WH_KEYBOARD_LL` (lihat spec editor macro), yang menang atas hotkey aplikasi lain. Jadi kombinasi yang sudah didaftarkan aplikasi lain (dicek dengan mencoba `RegisterHotKey` lalu melepasnya) hanya diberi peringatan: aplikasi itu tidak menerimanya selama Precisio aktif.
- **Tampilan:** tema Ikuti Windows (default), Terang, atau Gelap. Perubahan langsung berlaku tanpa restart.
- **Umum:** selalu di atas, minimize ke system tray.
- Tombol Kembalikan default, Batal, dan Simpan. Pengaturan baru berlaku setelah Simpan.
- Yang sudah ada (7.2, desain di `docs/superpowers/specs/2026-12-12-settings-window-design.md`): Tema dan Selalu di atas. Hotkey (7.3, desain di `docs/superpowers/specs/2026-12-12-hotkey-settings-design.md`): `HotkeyBindings` (Core) memegang chord dan aturan bentrok; kolom `Ui/HotkeyField` menerima tombol dari hook (`HotkeyFilter.Capturing`), jadi hotkey yang sedang dipakai, Win, dan hotkey aplikasi lain bisa ditangkap. Tombol ketik tanpa pengubah boleh dengan peringatan kuning. Hotkey disimpan di `settings.json` dan langsung berlaku lewat `HotkeyFilter.SetBindings`. Minimize ke tray (7.4, desain di `docs/superpowers/specs/2026-12-12-tray-design.md`): saat aktif, setiap minimize jendela utama menyembunyikannya dan menambah ikon tray (`Ui/TrayIcon`). Ikon tray hanya ada selama jendela tersembunyi; ia digambar saat berjalan: logo yang warnanya selalu sama, dengan titik hijau (berjalan) atau merah (merekam) yang mengikuti mode taskbar (`SystemUsesLightTheme`). Klik ikon untuk menampilkan jendela; menu klik kanan berisi Tampilkan Precisio, Hentikan atau Berhenti merekam selama ada yang berjalan, dan Keluar. Bila taskbar tidak menerima ikon, jendela tetap minimized di taskbar. Pilihan bahasa (7.5) dihapus pada 24 Desember 2026; `language` di `settings.json` lama diabaikan dan hilang saat disimpan lagi. Bagian lain ditambahkan di tahapnya, tidak ditampilkan mati. Judul di title bar adalah "Precisio" di tab, nama file macro di editor (titik di belakangnya berarti belum disimpan), dan "Settings" di Pengaturan. Selama Pengaturan terbuka ⚙ tampak aktif, Pin nonaktif (Simpan yang memegang "Selalu di atas"), dan hotkey tidak memulai apa pun; ⚙ nonaktif selama ada yang berjalan. Tema dibaca lewat `Ui/AppTheme`, bukan `Palette.FromSystem` langsung.

## Stack

- **Bahasa/runtime:** C# 14, .NET 10 (LTS, dukungan sampai November 2028), target `net10.0-windows`. `global.json` meminta SDK minimal 10.0.405 (servis Desember 2026, sudah berisi tambalan keamanan).
- **Prinsip ringan:** target idle di bawah 10 MB RAM privat dan 0% CPU, satu `.exe` sekitar 2 MB. Ukur RAM privat dan CPU setelah perubahan besar di UI atau timing. Jangan menambah framework UI (WPF, WinForms, WinUI) atau library besar tanpa keputusan eksplisit pemilik proyek. Hasil ukur: WPF 47–64 MB RAM, WinForms 13–14 MB, Win32 + AOT 4,5 MB. Setelah pindah ke .NET 10 (Desember 2026): `.exe` 3,28 MB (dari 4,08 MB di .NET 8), RAM privat idle 5,6 MB (dari 6,0 MB), CPU idle 0 ms per 10 detik.
- **UI:** Win32 murni + **Native AOT** (`PublishAot`), tanpa framework UI.
  - Jendela, kontrol, dan pesan lewat CsWin32 di `Precisio.App` (`NativeMethods.json`: `allowMarshaling: false`, jadi semua tipe blittable dan aman untuk AOT; `CsWin32PlatformTarget` x64 karena `OPENFILENAMEW` berbeda per arsitektur). Kontrol bawaan Windows: `BUTTON` dengan `BS_OWNERDRAW` (fokus, keyboard, dan aksesibilitas dari Windows, gambar dari kita) dan `EDIT` untuk input teks. Navigasi Tab lewat `IsDialogMessage`.
  - Menu (Tambah langkah, pilihan dropdown, menu klik kanan baris) memakai `Ui/PopupMenu`, bukan menu Windows yang tetap terang di mode gelap: jendela popup bertema berisi `LISTBOX` owner-draw, jadi fokus dan pembaca layar melihat daftar sungguhan. Loop pesannya sendiri menggerakkan sorotan seperti menu Windows (`MenuNavigation` di Core, dites) dan menutup menu saat memilih, `Esc`, `Alt`, klik di luar (klik itu tidak diteruskan), atau pindah aplikasi. Selama menu terbuka, title bar pemiliknya tetap tampak aktif. Menu ikon tray tetap menu Windows.
  - Gambar: GDI dengan double-buffering; GDI+ flat API untuk bentuk anti-alias (sudut bulat, lingkaran); teks dengan GDI `DrawText` (ClearType). Lihat `src/Precisio.App/Ui/Canvas.cs`.
  - Title bar digambar sendiri (`Ui/TitleBar`, desain di `docs/superpowers/specs/2026-12-11-custom-title-bar-design.md`). Bingkai dan style jendela tetap bawaan Windows; `WM_NCCALCSIZE` hanya membuang caption, jadi geser, snap, menu sistem, bayangan, dan sudut bulat Windows 11 tetap dari Windows. Area caption dan tepi atas untuk resize ditentukan `TitleBarHitTest` (Core, dites). Panggil `TitleBar.ApplyFrame()` setelah objeknya disimpan di field jendela.
  - Logo: huruf P putih di kotak biru bersudut bulat; sudut kiri atasnya siku, lengkungnya terbuka, dan titik sasaran ada di dalamnya. Bentuk itu sengaja dibedakan dari logo P lain (Picsart), jangan mengubahnya menjadi cincin tertutup. Tepinya dibulatkan ke piksel utuh supaya tajam di 16 px, dan warnanya sama di mode terang dan gelap. Digambar dengan kode di `Ui/Logo` (title bar dan ikon tray). Ikon aplikasi `Resources/Precisio.ico` (16–256 px, `ApplicationIcon`, ikut ke `.exe` AOT) dibuat dari bentuk yang sama oleh `tools/logo/New-PrecisioIcon.ps1`; jalankan ulang skrip itu bila logo berubah, jangan menggambar ikon terpisah.
  - Font: Segoe UI (`Segoe UI Variable Text`, cadangan `Segoe UI`), bawaan Windows, tidak di-bundle. Hanya dua bobot: Regular (400) untuk teks biasa dan label, Semibold (600) untuk judul dan nilai penting. Angka Segoe UI sudah selebar sama, jadi angka yang berubah (koordinat, hitungan, durasi) tidak bergeser.
  - Warna dan ukuran mengikuti token di desain (palet zinc dengan aksen biru, mode terang dan gelap) di `Ui/Palette.cs`, bukan nilai hardcode di view. Mode dipilih di Pengaturan. Default-nya mengikuti pengaturan Windows (`AppsUseLightTheme`) dan berubah langsung saat pengguna menggantinya; pilihan Terang atau Gelap mengabaikan Windows.
  - Permukaan: halaman memakai `Page`; title bar, tab, footer, panel, menu, dan kartu memakai `Card`; isi kolom, dropdown, radio, dan checkbox memakai `Field`; pil segmen memakai `Raised`. Pengaturan yang sekelompok berada dalam satu kartu (`Ui/Card`: jarak isi 13 px, antar kartu 12 px), tanpa garis pemisah. Biru (`Primary`) hanya untuk aksi utama, pilihan yang aktif, dan langkah terpilih; cincin fokus tetap netral (`Ring`) supaya beda dari pilihan.
  - Ikon tombol (tab, Rekam, Putar, Berhenti) lewat `OwnerButton.Icon` dan `Ui/ButtonIcons`. Hotkey di tombol yang tidak muat dihilangkan utuh, tidak dipotong.
  - Kontras: teks dan ikon merah di atas latar memakai `DestructiveText`; `Destructive` hanya untuk isian berwarna di bawah teks putih (tidak ada satu merah yang lolos 4,5:1 untuk keduanya di mode gelap). Batas kolom isian, dropdown, radio, checkbox, dan kolom hotkey memakai `ControlBorder` (minimal 3:1 terhadap latar, karena batas itulah satu-satunya penanda kolomnya); `Input` hanya untuk tombol outline, yang sudah dikenali dari labelnya.
  - Ukuran desain dalam piksel 96 DPI, diskalakan per monitor lewat `Scale.By` (`WM_DPICHANGED`).
  - Gerak (desain di `docs/superpowers/specs/2026-12-23-ui-motion-accessibility-design.md`): pil segmen bergeser 250 ms (`Ui/SegmentGroup`), hover 150 ms dan centang 350 ms (`Ui/ButtonMotion`), dengan `Tween` di Core. Isi tab dan menu tampil seketika. Hanya bergerak bila pengguna memilih di kontrol itu, dan tidak sama sekali bila efek animasi Windows dimatikan. Timer hanya hidup selama ada yang bergerak; jangan menambah animasi yang berulang terus. Kelompok segmen baru dibungkus `SegmentGroup`, tanpa itu pilnya tidak tergambar.
  - Pembaca layar: radio, segmen, dan checkbox mendapat peran dan keadaannya dari `Ui/ButtonAccessibility`. Setiap `TextField` wajib punya `NameLabel` (STATIC tepat sebelum EDIT), dan pesan salahnya dipasang lewat `SetError`.
  - Native AOT berarti tidak ada reflection bebas: serialisasi JSON wajib memakai source generator `System.Text.Json` (`JsonSerializerContext`). Publish harus bersih dari warning trimming/AOT (`IL2xxx`, `IL3xxx`).
  - Desain referensi: `docs/design/Precisio-UI.figcraft` (dibuka dengan FigCraft). Berisi layar Auto Clicker, Macro, Editor Macro (blok), Pengaturan, dan komponennya, semuanya dalam bahasa Inggris, terang dan gelap, serta keadaan kosong (tab Macro tanpa macro, Editor tanpa langkah). Bingkai berawalan "Current /" dan "App icon" menunjukkan tampilan sekarang; layar lain masih memakai warna lama (hitam, tanpa kartu) dan hanya menjadi acuan susunan dan keadaannya. Usulan baru diberi awalan "Proposal /".
- **Input:** Win32 API via P/Invoke (`CsWin32` source generator lebih disarankan daripada deklarasi manual).
  - Rekam: low-level hooks `SetWindowsHookEx` dengan `WH_MOUSE_LL` dan `WH_KEYBOARD_LL`, masing-masing di thread sendiri (`HookThread`). Hook mouse hanya terpasang selama merekam; tombol keyboard datang dari hook hotkey yang sama, dan yang diambil hotkey (termasuk `F8` untuk berhenti) tidak ikut terekam. Event diubah jadi langkah oleh `MacroRecorder` (Core, dites): lepas tanpa tekan sebelum rekaman dibuang, pecahan scroll touchpad dikumpulkan sampai satu tik (format file tetap tik bulat), dan rekaman berhenti sendiri di `MacroRecorder.MaxSteps` (350.000) supaya filenya tetap di bawah 64 MB. Berhenti lewat tombol Precisio membuang klik kiri, Space, atau Enter terakhir (yang menekan tombol itu). Selama merekam `Esc` tidak dipersenjatai: rekaman tidak mengirim input, dan `Esc` layak direkam. Posisi direkam absolut, jadi game yang mengunci kursor (kamera dari gerak relatif) belum didukung. Hook tidak melihat input ke jendela administrator (UIPI) atau ke desktop lain.
  - Putar dan klik: `SendInput`.
  - Hotkey global: hook `WH_KEYBOARD_LL` di thread tersendiri (`KeyboardHook` di Win32), dengan keputusannya di `HotkeyFilter` (Core, dites). Input bertanda Precisio sendiri diabaikan, supaya macro yang menekan `Esc` atau `F6` tidak menghentikan dirinya. Selama auto clicker atau macro berjalan, `Esc` juga didaftarkan lewat `RegisterHotKey` sebagai cadangan, karena hook tidak dipanggil saat jendela administrator ada di depan (UIPI); tekanan `Esc` dari Precisio sendiri dikenali lewat waktu pesannya dan diabaikan.
  - Timing: `HighResolutionClock` di `Precisio.Win32`, yaitu waitable timer `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` yang ditunggu secara blocking di thread latar belakang. Terlambat median ~0,3 ms, CPU di bawah 1%. Jangan memakai spin-wait yang membakar CPU, dan jangan menyalakan `timeBeginPeriod(1)` secara global; itu hanya cadangan bila timer resolusi tinggi tidak tersedia.
- **Tes:** xUnit + FluentAssertions.
- **Distribusi:** `dotnet publish` dengan Native AOT, `win-x64`: satu `Precisio.exe` native, tanpa runtime .NET terpasang. Butuh MSVC Build Tools (workload "Desktop development with C++") untuk linker.

## Struktur yang direncanakan

```
Precisio.sln
src/
  Precisio.Core/        # Logika murni, tanpa UI: model macro, serialisasi, penjadwal klik, engine playback, validasi form
  Precisio.Win32/       # P/Invoke input dan timing: hooks, SendInput, waitable timer, virtual screen
  Precisio.App/         # UI Win32 + AOT: jendela, kontrol owner-draw, menggambar (Ui/), hotkey, tray, settings
tests/
  Precisio.Core.Tests/
docs/
  research/             # Catatan riset perilaku aplikasi lain (bukan kode mereka)
  design/               # File desain UI (FigCraft)
```

Aturan dependensi: `App -> Core, Win32`; `Win32 -> Core`; `Core` tidak bergantung ke siapa pun. Core berkomunikasi dengan dunia luar lewat interface (`IInputSimulator`, `IInputRecorder`, `IClock`) supaya bisa dites tanpa menyentuh mouse sungguhan.

## Perintah

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project src/Precisio.App
dotnet publish src/Precisio.App -c Release -r win-x64
```

`dotnet publish` (Native AOT) harus berjalan di environment MSVC: dari "x64 Native Tools Command Prompt", atau setelah memanggil `vcvars64.bat`. Kalau `vcvars64.bat` gagal dengan "\Common was unexpected at this time", PATH berisi tanda kurung yang mematahkan skripnya. Jalankan dari `cmd` dengan PATH bersih: System32, Windows, folder `dotnet`, dan `C:\Program Files (x86)\Microsoft Visual Studio\Installer`. `dotnet build` dan `dotnet run` tidak butuh MSVC.

Semua perintah butuh SDK .NET 10 di `C:\Program Files\dotnet` (lihat `global.json`); SDK yang lebih lama menolak dengan pesan "A compatible .NET SDK was not found".

Menjalankan satu tes: `dotnet test --filter "FullyQualifiedName~NamaKelasTes"`.

Build dan run butuh Windows. Di Linux/macOS hanya `Precisio.Core` dan tesnya yang bisa di-build.

## Bootstrap proyek

Sudah dijalankan (solution, empat proyek, paket, dan konfigurasi di bawah sudah ada). Bagian ini untuk referensi kalau perlu membuat ulang. Perintahnya kompatibel dengan PowerShell maupun bash:

```bash
dotnet new sln -n Precisio
dotnet new classlib -n Precisio.Core -o src/Precisio.Core -f net10.0
dotnet new classlib -n Precisio.Win32 -o src/Precisio.Win32 -f net10.0
dotnet new wpf -n Precisio.App -o src/Precisio.App -f net10.0
dotnet new xunit -n Precisio.Core.Tests -o tests/Precisio.Core.Tests -f net10.0
dotnet new gitignore
dotnet sln add src/Precisio.Core/Precisio.Core.csproj src/Precisio.Win32/Precisio.Win32.csproj src/Precisio.App/Precisio.App.csproj tests/Precisio.Core.Tests/Precisio.Core.Tests.csproj
dotnet add src/Precisio.Win32 reference src/Precisio.Core
dotnet add src/Precisio.App reference src/Precisio.Core src/Precisio.Win32
dotnet add tests/Precisio.Core.Tests reference src/Precisio.Core
dotnet add src/Precisio.App package Microsoft.Windows.CsWin32
dotnet add src/Precisio.Win32 package Microsoft.Windows.CsWin32
dotnet add tests/Precisio.Core.Tests package FluentAssertions --version 7.2.0
```

Langkah manual setelahnya:

- `src/Precisio.Win32/Precisio.Win32.csproj`: ganti `TargetFramework` menjadi `net10.0-windows` (template `classlib` tidak menerima `-f net10.0-windows`) dan tambahkan `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` (wajib untuk kode hasil CsWin32).
- `src/Precisio.Win32/NativeMethods.txt`: daftar API Win32 yang dibuatkan CsWin32, satu nama per baris. Tambahkan nama baru di sini, jangan menulis `[DllImport]` manual. Nama yang salah muncul sebagai warning, jadi build gagal.
- `src/Precisio.App/app.manifest` dengan `dpiAwareness` `PerMonitorV2`, dipasang lewat `<ApplicationManifest>` di csproj, ditambah dependensi Common Controls 6. Template `wpf` sudah otomatis menghasilkan `net10.0-windows`; setelah itu hapus file XAML dan `UseWPF`, lalu tambahkan `PublishAot`, `InvariantGlobalization`, `AllowUnsafeBlocks`, serta `NativeMethods.txt` dan `NativeMethods.json` milik App.
- `Directory.Build.props` di root: `Nullable=enable`, `TreatWarningsAsErrors=true`, `LangVersion=latest`.
- Hapus `Class1.cs` bawaan template.

Catatan paket: **FluentAssertions dikunci di 7.x.** Versi 8 ke atas memakai lisensi komersial Xceed. Jangan naikkan ke 8 tanpa keputusan eksplisit dari pemilik proyek.

Urutan pengerjaan yang disarankan: (1) auto clicker, (2) hotkey global + darurat stop, (3) recorder, (4) player, (5) simpan/buka file, (6) editor macro manual, (7) tray dan settings. Recorder (3), player (4), dan simpan/buka (5) sudah ada, termasuk tab Macro di App. Editor (6) sudah ada: 6a (daftar, Tambah, Duplikat, Hapus, pindah, urungkan/ulangi, simpan), 6b (pengaturan tiap langkah di panel), 6c (Kelompokkan, pilih banyak, lipat blok, seret, Uji putar), lalu "Rekam di sini" dan lipatan gerak kursor bersama recorder; editor pindah dari jendela sendiri ke jendela utama pada 24 Desember 2026. Tray dan settings (7) dibagi lima: (7.1) title bar custom, sudah ada; (7.2) Pengaturan dasar, sudah ada; (7.3) hotkey yang bisa diatur, sudah ada; (7.4) logo `.ico`, ikon tray, minimize ke tray, sudah ada; (7.5) bahasa Inggris, sudah ada; sejak 24 Desember 2026 satu-satunya bahasa. 7.1 dan 7.2 dirilis bersama; tombol ⚙ ditambahkan di 7.2.

## Konvensi kode

- Nama kelas, method, dan file dalam bahasa Inggris. Teks UI berbahasa Inggris dan ada di `Resources/Strings.resx`; jangan hardcode string di kode UI. Kelas `Strings` dibuat dari file itu saat build, dan `ResourceFilesTests` menolak file bahasa lain, teks kosong, serta placeholder pasangan tunggal yang berbeda. Teks berisi hitungan yang bisa bernilai 1 punya pasangan tunggal berakhiran `One` (`ClickCount`/`ClickCountOne`), dipilih dengan `Plural.Pick`.
- `OwnerButton.Label` dan `AccessibleName` adalah fungsi, karena sebagian teksnya berubah selama jendela terbuka (nilai pilihan, hotkey, keadaan Pin); `OwnerButton.Relabel` membacanya lagi.
- Angka dan durasi yang tampil diformat seperti bahasa Inggris, apa pun pengaturan Windows: "1,284 clicks", "2.2 s".
- Proyek memakai `InvariantGlobalization`; format angka memakai `InvariantCulture`. Hindari LINQ atas tipe nilai baru di App: satu `Select` atas enum menambah sekitar 30 KB.
- `async`/`await` untuk operasi panjang; playback dan auto clicker berjalan di thread latar belakang dengan `CancellationToken`, tidak pernah memblokir UI thread.
- Hook callback harus secepat mungkin: salin event ke antrean (`Channel<T>`) lalu kembalikan `CallNextHookEx`. Jangan melakukan I/O atau update UI di dalam callback.
- Simpan referensi delegate hook di field agar tidak di-garbage-collect.
- Koordinat disimpan dalam piksel fisik layar; aplikasi harus `PerMonitorV2` DPI aware.
- Event yang dihasilkan oleh `SendInput` milik Precisio sendiri ditandai lewat `dwExtraInfo` dan diabaikan oleh recorder.
- Format file macro punya field `version`; perubahan skema wajib menulis migrasi dan tesnya.
- Isi file `.precisio` adalah daftar langkah (lihat "Editor macro"), satu model untuk rekaman dan susunan manual. Event rekaman disimpan sebagai langkah tingkat rendah (gerak, tekan/lepas tombol, scroll) dengan posisi apa adanya, dengan langkah Wait berisi selisih waktu di antaranya. Jangan digabung jadi "klik" atau "ketik teks" secara otomatis tanpa opsi eksplisit dari pengguna.
- Durasi (Wait dan aksi Tahan) disimpan sebagai bilangan bulat mikrodetik. Pemutar menjalankan waktu virtual yang bertambah dengan setiap durasi, termasuk melewati pengulangan. Aksi dijalankan pada `mulai + waktu_virtual / kecepatan`, dihitung dengan integer sehingga tidak ada error yang menumpuk.
- Tombol keyboard disimpan dengan nama stabil (`Key.Name`, misalnya `Ctrl`, `NumPad5`, `Vk7E`), bukan angka VK, supaya file terbaca dan bisa ditampilkan sebagai teks nanti.
- Setiap logika di `Precisio.Core` punya unit test. Kode di `Precisio.Win32` cukup dibungkus tipis tanpa logika.

## Akurasi rekam dan putar

Aturan ini berasal dari analisis kenapa TinyTask tidak akurat (lihat `docs/research/tinytask.md`). Jangan dilanggar demi kesederhanaan.

- **Jadwal absolut, bukan relatif.** Event ke-i diputar pada `start + t_i / speed`, dengan `t_i` dihitung dari awal rekaman (untuk langkah manual: jumlah kumulatif jeda). Jangan menunggu `t_i - t_(i-1)` setelah event sebelumnya, karena error pembulatan akan menumpuk. Tunggu dengan `IClock.WaitUntilAsync` sampai waktu target (di produksi: waitable timer resolusi tinggi, lihat "Stack"), bukan spin-wait. Hitung kecepatan dengan `double` atau tick QPC, bukan pembagian integer.
- **Klik selalu membawa koordinat.** Setiap event tombol mouse menyimpan posisinya. Saat diputar, gerak dan klik dikirim dalam satu panggilan `SendInput` dengan `MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`. Normalisasi koordinat terhadap virtual screen (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN`) dengan pembulatan yang benar, bukan terhadap monitor utama saja.
- **Rekam semua input mouse.** `WM_MOUSEWHEEL`, `WM_MOUSEHWHEEL`, tombol tengah, dan X1/X2 dicatat dan diputar sebagai event mouse, bukan keyboard. Jangan membuang gerakan berdasarkan checksum atau heuristik "posisi tidak berubah"; catat setiap event yang dikirim hook.
- **Jangan pernah membuang event tombol.** Pada kecepatan berapa pun, semua klik dan key down/up wajib diputar dengan urutan yang sama. Penggabungan gerakan mouse boleh sebagai opsi, tapi posisi kursor tepat sebelum setiap klik harus sama dengan rekaman.
- **Timestamp dari QPC di dalam callback.** Ambil `Stopwatch.GetTimestamp()` saat hook callback dipanggil, sebelum event masuk antrean. Jangan memakai `GetTickCount`, `DateTime.Now`, atau waktu saat event dibaca dari antrean.

Setiap aturan di atas punya unit test di `Precisio.Core.Tests` dengan `IClock` palsu. Daftar kasusnya ada di `docs/research/tinytask.md`.

## Hal yang harus diperhatikan

- Jangan menambahkan fitur yang menyembunyikan proses, menghindari anti-cheat, atau berjalan tanpa terlihat oleh pengguna. Aplikasi harus selalu tampak di taskbar atau tray saat aktif.
- `SendInput` tidak bisa mengirim input ke jendela yang berjalan sebagai administrator jika Precisio tidak juga berjalan sebagai administrator (UIPI). Tampilkan pesan yang jelas, jangan diam-diam gagal.
- Uji perubahan timing dengan tes berbasis `IClock` palsu, bukan dengan `Thread.Sleep` di tes.

## Git

- Branch: `feat/...`, `fix/...`, `chore/...`.
- Pesan commit gaya Conventional Commits (`feat: tambah jitter interval`).
- Pastikan `dotnet build` dan `dotnet test` lulus sebelum commit.
