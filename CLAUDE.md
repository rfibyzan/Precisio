# CLAUDE.md

Panduan ini untuk Claude Code saat bekerja di repo **Precisio**. Aplikasinya ditulis dalam **Rust** (keputusan pemilik proyek, 25 Desember 2026) di `crates/`, dengan tampilan dua panel. Desain dan alasannya ada di `docs/superpowers/specs/2026-12-25-two-pane-ui-in-rust-design.md`.

Versi C# lama (`src/`, `tests/`, `Precisio.sln`, `global.json`, `Directory.Build.props`) hanya acuan perilaku. Jangan mengembangkannya. Jangan menghapusnya tanpa persetujuan pemilik proyek; setelah dihapus, buang paragraf ini.

**Bahasa:** aplikasi, desain, README, dan komentar kode hanya berbahasa Inggris (sejak 24 Desember 2026). Catatan internal (file ini, `docs/superpowers`, `docs/research`) dan pesan commit berbahasa Indonesia. Catatan lama menyebut label dengan nama Indonesianya; di aplikasi: Pengaturan = Settings, Simpan = Save, Batal = Cancel, Kembalikan default = Restore defaults, Selalu di atas = Always on top, Baru = New, Buka = Open, Rekam = Record, Putar = Play, Rekam di sini = Record here, Tambah langkah = Add step, Duplikat = Duplicate, Hapus = Delete, Kelompokkan = Group, Ulangi = Repeat, Tahan sambil = Hold while, Tekan/Tahan/Mulai tahan/Lepas = Press/Hold/Start holding/Release, Klik mouse = Mouse click, Gerak kursor = Move cursor, Tombol keyboard = Keyboard key, Ketik teks = Type text, Pilih di layar = Pick on screen, Tampilkan Precisio/Hentikan/Keluar = Show Precisio/Stop/Exit.

## Tentang proyek

Precisio adalah aplikasi desktop Windows yang menggabungkan dua alat:

1. **Macro recorder & player** (seperti TinyTask): merekam input mouse dan keyboard, lalu memutarnya ulang.
2. **Auto clicker** (seperti OP Auto Clicker): klik otomatis dengan interval, tombol, dan posisi yang bisa diatur.

Prinsip produk: ringan, satu file `.exe` portabel, tanpa instalasi, UI kecil dan cepat dipakai lewat hotkey global. Nama, ikon, dan tampilan harus orisinal (jangan meniru aset atau UI aplikasi lain).

## Fitur

### Auto clicker
- Interval klik: jam, menit, detik, milidetik (1 ms sampai 24 jam; peringatkan jika < 10 ms). Empat angka besar yang masing-masing kolom ketik, ditambah penggaris geser logaritmis 1 ms sampai 1 menit. Setelah kolom ditinggalkan, nilainya dirapikan (5000 ms menjadi 5 s).
- Tombol mouse: kiri, tengah, kanan. Jenis klik: single, double.
- Pengulangan: jumlah tertentu, atau terus sampai dihentikan.
- Posisi: lokasi kursor saat ini, atau koordinat tetap (dengan tombol "Pick").
- Opsi acak (jitter) untuk interval dan posisi agar tidak terlalu seragam.
- Selama berjalan, angka besar menjadi jumlah klik. Batang kemajuan hanya ada bila pengulangannya berjumlah.

### Macro recorder/player
- Rekam: mouse move, klik (kiri, kanan, tengah, X1, X2), scroll vertikal dan horizontal, key down/up, beserta jeda waktu antar event.
- Putar: kecepatan 0.25x sampai 100x, ulang N kali / terus / selama durasi tertentu.
- Simpan dan buka macro sebagai file `.precisio` (JSON, berversi).
- Opsi "kompilasi" ke `.exe` mandiri adalah fitur lanjutan, bukan prioritas awal.
- File di atas 64 MB ditolak (`macros::file::MAX_BYTES`), begitu pula blok yang bersarang lebih dari 8 tingkat. File yang gagal dibuka tidak mengganti macro yang sedang terbuka.
- Rekaman ditambahkan setelah langkah terpilih ("Record here"), atau di akhir bila tidak ada pilihan. Macro baru dimulai dengan New.
- Hanya satu hal yang berjalan pada satu waktu: klik, putar, atau rekam.

### Editor macro (susun manual)
Macro adalah daftar langkah yang disusun seperti blok kode. Langkah bisa disusun tangan tanpa merekam, diisi dari rekaman, atau campuran keduanya. Editornya menyatu dengan tab Macro: daftar kartu di kiri (`step_list.rs`), pengaturan langkah terpilih di kanan atas (`step_panel.rs`), Playback di kanan bawah. Model macro dan aturan langkahnya ada di `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md`. Riwayat urungkan, pilihan, dan lipatan milik `MacroDocument` (Core) sampai macro lain dibuka atau dibuat.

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

Tiap langkah tampil sebagai kartu: kiri menunjukkan alatnya (tombol keyboardnya sendiri sebagai keycap, atau logo mouse dengan tombol yang dipakai terisi penuh), di sebelahnya keterangan kecil, dan di tepi kanan aksinya (desain di `docs/superpowers/specs/2026-12-23-simpler-hold-design.md`). "Tahan" punya durasi dan lepas sendiri (`Step::HoldFor`, di file `holdFor`); "Mulai tahan" menahan sampai langkah "Lepas". Keduanya bentuk hasil rekaman, dan hanya ditawarkan di panel selama langkahnya memang salah satunya; susunan tangan memakai Tahan atau Tahan sambil, yang lepas sendiri. Jangan menambah jenis langkah tersendiri untuk menahan.

Aturan:
- Klik dan scroll punya posisi: koordinat tetap atau "posisi kursor saat itu". Koordinat tetap dipilih lewat mode "Pilih di layar" (overlay crosshair dengan koordinat live; klik untuk memilih, `Esc` untuk batal).
- Hotkey milik Precisio (yang sedang dipakai, default `F6`, `F8`, `F9`, `Esc`) tidak bisa ditangkap lewat kolom tombol; daftar pilihan tombol menggantikannya (`ChordBuilder::list_key_groups`). Macro boleh menekan tombol-tombol itu, dan hotkey Precisio hanya bereaksi pada keyboard fisik.
- Peringatkan sebelum diputar bila macro berakhir dengan tombol yang masih ditahan, ada blok kosong, ada langkah sesudah "Ulangi terus", atau "Ulangi terus" tanpa Wait (`macros::analyze`).
- Di akhir setiap putaran macro, dan saat playback berhenti (selesai, dibatalkan, darurat, atau gagal), lepaskan semua tombol keyboard dan mouse yang masih ditahan, supaya setiap putaran berjalan sama.
- Pintasan editor (`EditorCommand::of`): `Ins` tambah langkah, `Ctrl+D` duplikat, `Del` hapus, `Ctrl+G` kelompokkan ke blok, `Ctrl+Shift+G` buka kelompok, `Shift+klik`/`Shift+↑↓` pilih banyak, `←/→` lipat dan buka lipatan, `Alt+↑/↓` pindah, `Ctrl+Z`/`Ctrl+Y` urungkan/ulangi, `Ctrl+S` simpan, `Esc` melepas pilihan, `F8` rekam di sini, `F9` putar. Di kolom ketik hanya `Ctrl+S` dan `Ctrl+D` yang milik editor.
- Pilihan adalah satu langkah atau deretan langkah berurutan di tingkat yang sama (`MacroEditor`); Hapus, Duplikat, Pindah, seret, dan Kelompokkan bekerja pada seluruh pilihan, panel pengaturan hanya untuk satu langkah. Lipatan blok hanya tampilan: tidak masuk riwayat urungkan dan tidak menandai macro berubah. Seret menjatuhkan pilihan di garis di atas sebuah baris; di atas baris akhir blok berarti masuk ke blok itu. Klik kanan membuka menu baris.
- Semua kartu memakai susunan yang sama: keycap atau logo, keterangan kecil yang redup, lalu satu teks jelas di tepi kanan, yaitu aksinya: [F] … Press, [jam] 1 s … Wait (`macros/card.rs` di Core). Jangan menaruh teks jelas di kiri. Keterangan dimulai dengan waktu atau jumlahnya, karena kartu sempit memotong ujungnya. Tombol keyboard tidak punya logo: keycapnya menempati tempat logo. Baris tombol mouse tidak menulis nama tombolnya, karena logonya sudah menunjukkannya (X1 dan X2 memakai namanya sebagai keycap), begitu pula arah Scroll. Kombinasi panjang memakai keycap lebih kecil, lalu "…" sebelum tombol utamanya; tombol utama tidak pernah terpotong.
- Kartu tidak menyempit di bawah 248 px: kartu yang bersarang lebih dalam melewati tepi kanan, dan daftarnya digeser ke samping (bilah geser, `Shift`+roda, atau roda samping). Inden 28 px per tingkat, jangan dikecilkan. Nama untuk pembaca layar tetap kalimat ("Press F").
- Semua tombol yang ditampilkan sebagai kotak digambar lewat `draw_cap` dan `draw_chord` (`ui/icons.rs`), jangan menggambar kotak sendiri. Gerak kursor berturut-turut dengan hanya Wait di antaranya tampil terlipat sebagai satu baris "Move cursor ×N"; memilih baris itu memilih semua langkahnya, dan pilihan yang memotong lipatan membukanya.
- Panel pengaturan langsung menerapkan perubahan: pilihan saat dipilih, kolom ketik saat fokus keluar atau `Enter`, dan setiap perubahan menjadi satu langkah urungkan. Isian dibaca lewat `StepForm` (Core). Durasi memakai titik sebagai desimal dan satuan terbesar yang membuat angkanya bulat, jadi Wait rekaman tidak kehilangan presisi. Pesan salah tampil di baris label kolomnya. Penangkap tombol (`ui/key_field.rs`) menangkap satu kombinasi setelah diklik (atau `Space`/`Enter`), tidak menangkap `Tab` dan `Esc`; tombol dari daftar mengganti tombol utama, dan pengubah dari daftar ditambahkan atau dilepas.

### Umum
- Satu jendela dengan satu ukuran: isi 760 × 532 px (96 DPI) untuk Auto Clicker, Macro, dan Settings, dengan atau tanpa pesan. Hanya skala monitor yang mengubahnya. Halaman baru harus muat di ukuran ini, dan tidak ada jendela kedua.
- Panel kiri 452 px adalah pekerjaannya, panel kanan 308 px adalah pengaturannya, dengan jarak tepi 24 px. Title bar 48 px, baris status 36 px.
- Baris status: keadaan di kiri, tombol berhenti darurat di kanan. Kesalahan dan peringatan menggantikannya. Selama merekam, tombol darurat tidak ditulis karena memang tidak aktif.
- Menutup Precisio (✕, `Alt+F4`, atau Keluar di tray) menghentikan yang berjalan, memasukkan rekaman yang sedang berjalan ke macro (`RecordingCut::WindowClose` membuang tekanan yang menutup jendela), lalu bertanya bila macro belum disimpan.
- Hotkey global yang bisa diatur (default: `F6` start/stop auto clicker, `F8` rekam, `F9` putar, `Esc` darurat stop semua).
- Selalu ada jalan untuk berhenti: hotkey darurat harus tetap bekerja walau macro sedang berjalan. Hotkey darurat boleh diganti, tapi tidak bisa dikosongkan.
- Pengaturan disimpan di `%APPDATA%\Precisio\settings.json` (`settings.rs` di Core, dites): tema, selalu di atas, minimize ke tray, hotkey, tab terakhir, posisi jendela, dan isian tab Auto Clicker serta Macro. Disimpan saat Simpan di Pengaturan, saat Pin ditekan, saat jendela ditutup, dan saat logoff (`WM_ENDSESSION`). Membaca tidak pernah gagal: file rusak memberi default, nilai yang tidak dikenal memberi default untuk nilai itu saja.
- Opsi "always on top" (tombol Pin di title bar) dan minimize ke system tray.

### Pengaturan
Halaman di dalam jendela (`settings_page.rs`), dibuka dari tombol ⚙ di title bar. Halaman menggantikan tab dan isinya sampai Batal atau Simpan; ⚙ lagi sama dengan Batal. Tidak ada yang berlaku sebelum Simpan. Selama terbuka, ⚙ tampak aktif, Pin nonaktif, dan hotkey tidak memulai apa pun; ⚙ nonaktif selama ada yang berjalan.
- **Hotkey:** satu kolom per hotkey (`ui/hotkey_field.rs`). Klik kolom lalu tekan tombol atau kombinasi baru; klik di luar kolom untuk batal (`Esc` tidak dipakai untuk batal karena bisa dipilih sebagai hotkey). Tombolnya datang dari hook (`KeyDecision::Capture`), jadi hotkey yang sedang dipakai, Win, dan hotkey aplikasi lain bisa ditangkap. Bentrok dengan hotkey Precisio lain diberi bingkai merah dan Simpan nonaktif. Tombol ketik tanpa pengubah, dan kombinasi yang sudah didaftarkan aplikasi lain (dicek dengan `RegisterHotKey` lalu dilepas), hanya diberi peringatan. Berhenti darurat tidak bisa dikosongkan.
- **Tema:** Windows (default), Light, atau Dark, sebagai tiga gambar kecil. Berlaku tanpa restart.
- **Jendela:** selalu di atas, minimize ke system tray. Saat aktif, setiap minimize menyembunyikan jendela dan menambah ikon tray (`tray.rs`). Ikon hanya ada selama jendela tersembunyi, digambar saat berjalan: logo dengan titik hijau (berjalan) atau merah (merekam) yang mengikuti mode taskbar. Klik ikon menampilkan jendela; menu klik kanan berisi Show Precisio, Stop atau Stop recording selama ada yang berjalan, dan Exit. Bila taskbar tidak menerima ikon, jendela tetap minimized di taskbar. Pesan kesalahan memunculkan jendelanya lagi.

## Stack

- **Bahasa:** Rust 1.99 ke atas, edisi 2024, target `x86_64-pc-windows-msvc` dengan CRT statis (`.cargo/config.toml`). Toolchain tidak dikunci ke satu versi.
- **Crate:** hanya `windows-sys` (deklarasi mentah), `serde`, `serde_json`, dan `winresource` saat build. Jangan menambah crate atau framework UI (egui, Slint, Iced, Tauri, dan sejenisnya) tanpa keputusan pemilik proyek.
- **Prinsip ringan:** target idle di bawah 10 MB RAM privat dan 0% CPU. Hasil ukur versi rilis, 25 Desember 2026: `.exe` 0,9 MB (C# 3,28 MB), RAM privat idle 3,0 MB (C# 5,6 MB), CPU idle 0 ms per 10 detik, juga di tray. Dialog Buka/Simpan milik Windows menambah sekitar 12 MB setelah pertama kali dipakai. Ukur lagi setelah perubahan besar di UI atau timing.
- **UI:** Win32 langsung, tanpa framework.
  - Setiap kontrol adalah jendela Windows sungguhan: `BUTTON` dengan `BS_OWNERDRAW`, `EDIT`, `LISTBOX` untuk menu, dan beberapa kelas sendiri (penggeser, daftar langkah, kolom tombol). Fokus, keyboard, dan pembaca layar dari Windows, gambar dari kita. Navigasi Tab lewat `IsDialogMessage`; urutan pembuatan kontrol adalah urutan Tab.
  - `App` hidup selama program dan dipakai sebagai `&'static`. Keadaannya di `Cell` dan `RefCell`. **Jangan menahan pinjaman `RefCell` saat memanggil Win32 yang bisa mengirim pesan** (`SetWindowText`, `SetFocus`, `ShowWindow`, dialog, menu), karena pesannya masuk lagi ke kode yang sama dan program panik.
  - Menu memakai `ui/menu.rs`, karena menu Windows tetap terang di mode gelap. Menu ikon tray dan kotak pesan tetap milik Windows.
  - Gambar: GDI dengan double-buffering, GDI+ flat API untuk bentuk halus, teks dengan `DrawText` (`ui/canvas.rs`). `ui/picture.rs` menggambar ikon transparan.
  - Title bar digambar sendiri; `WM_NCCALCSIZE` hanya membuang caption, jadi geser, snap, menu sistem, bayangan, dan sudut bulat tetap dari Windows.
  - Logo: huruf P putih di kotak biru bersudut bulat; sudut kiri atasnya siku, lengkungnya terbuka, dan titik sasaran ada di dalamnya. Bentuk itu sengaja dibedakan dari logo P lain, jangan mengubahnya menjadi cincin tertutup. Tepinya dibulatkan ke piksel utuh supaya tajam di 16 px. Digambar oleh `draw_logo` (`ui/icons.rs`); `crates/precisio/resources/Precisio.ico` dibuat dari bentuk yang sama oleh `tools/logo/New-PrecisioIcon.ps1`. Ubah keduanya bersama.
  - Font: `Segoe UI Variable Text` (cadangan `Segoe UI`), Regular dan Semibold. Angka besar Auto Clicker memakai `Bahnschrift`. Semuanya bawaan Windows.
  - Warna hanya dari `ui/palette.rs`, terang dan gelap. Biru hanya untuk aksi utama, pilihan yang aktif, dan langkah terpilih; cincin fokus berwarna teks. Teks minimal 4,5:1, batas kontrol dan ikon minimal 3:1; ukur lagi bila warna berubah.
  - Ukuran ditulis dalam piksel 96 DPI dan diskalakan per monitor (`WM_DPICHANGED`).
  - Gerak: garis tab, pil segmen, dan sakelar 250 ms, hover 150 ms, `cubic-bezier(0.22, 1, 0.36, 1)` (`Tween` di Core). Isi tab, menu, dan panel langkah tampil seketika. Tidak ada gerak bila efek animasi Windows dimatikan. Timer hanya hidup selama ada yang bergerak; jangan menambah animasi yang berulang terus.
  - Pembaca layar: peran dan keadaan radio, segmen, dan checkbox dari `ui/access.rs`. Setiap kolom ketik wajib punya label `STATIC` tepat sebelumnya. Tombol ikon punya nama dan tooltip.
  - Desain: `docs/design/Precisio-UI.figcraft` (dibuka dengan FigCraft). Bingkai "Proposal A / …" adalah tampilan sekarang; "Current / …" dan layar lama adalah versi C#. Perombakan tampilan digambar di sana dulu, baru ditulis kodenya.
- **Input:**
  - Rekam: hook `WH_MOUSE_LL` dan `WH_KEYBOARD_LL`, masing-masing di thread sendiri (`hook.rs`). Hook mouse hanya terpasang selama merekam; tombol keyboard datang dari hook hotkey yang sama, dan yang diambil hotkey tidak ikut terekam. Event diubah jadi langkah oleh `MacroRecorder` (Core): lepas tanpa tekan sebelum rekaman dibuang, pecahan scroll touchpad dikumpulkan sampai satu tik, dan rekaman berhenti sendiri di `MacroRecorder::MAX_STEPS` (350.000). Berhenti lewat tombol Precisio membuang tekanan yang menekan tombol itu (`RecordingCut`). Selama merekam `Esc` tidak dipersenjatai, karena layak direkam. Posisi direkam absolut, jadi game yang mengunci kursor belum didukung. Hook tidak melihat input ke jendela administrator (UIPI) atau ke desktop lain.
  - Putar dan klik: `SendInput` (`send.rs`).
  - Hotkey global: keputusannya di `HotkeyFilter` (Core, dites). Input bertanda Precisio sendiri diabaikan. Selama auto clicker atau macro berjalan, tombol darurat juga didaftarkan lewat `RegisterHotKey` sebagai cadangan, karena hook tidak dipanggil saat jendela administrator ada di depan.
  - Timing: `RunClock` (`clock.rs`), waitable timer `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` yang ditunggu secara blocking di thread latar belakang. Terlambat median ~0,35 ms, p99 di bawah 1 ms, dan tidak menumpuk. Jangan memakai spin-wait yang membakar CPU, dan jangan menyalakan `timeBeginPeriod(1)`.
- **Distribusi:** `cargo build --release` menghasilkan satu `Precisio.exe` tanpa runtime apa pun.

## Struktur

```
Cargo.toml                workspace, lint, dan profil rilis
crates/
  precisio-core/          logika murni tanpa Windows, dengan tesnya
    clicking/ hotkeys/ input/ macros/ recording.rs settings.rs text.rs time.rs view/
  precisio-win32/         hook, SendInput, timer resolusi tinggi
  precisio/               Precisio.exe
    app.rs, app/          jendela: pesan, tab Macro, Settings, dan tray
    clicker_page.rs macro_page.rs step_list.rs step_panel.rs settings_page.rs
    session.rs            thread untuk klik, putar, dan rekam
    strings.rs            semua teks aplikasi
    ui/                   kontrol, gambar, warna, dan font
docs/
  research/               catatan riset perilaku aplikasi lain (bukan kode mereka)
  design/                 file desain UI (FigCraft)
  superpowers/            spec dan rencana
tools/logo/               pembuat ikon aplikasi
```

Aturan dependensi: `precisio` memakai `precisio-core` dan `precisio-win32`; `precisio-win32` memakai `precisio-core`; `precisio-core` tidak bergantung ke crate lain di sini dan melarang `unsafe`. Core berhubungan dengan dunia luar lewat trait `InputSimulator` dan `Clock`, supaya bisa dites tanpa menyentuh mouse sungguhan.

## Perintah

```bash
cargo run                       # versi debug
cargo test --workspace
cargo clippy --workspace --all-targets
cargo fmt
cargo build --release           # target/x86_64-pc-windows-msvc/release/Precisio.exe
```

Menjalankan satu tes: `cargo test -p precisio-core nama_tes`.

Butuh Rust dari rustup, serta MSVC Build Tools dengan workload "Desktop development with C++" (linker dan `rc.exe` dari Windows SDK untuk ikon dan manifest). `precisio-core` dan tesnya tidak memakai Windows.

Menguji aplikasinya: versi debug yang dijalankan dengan `PRECISIO_DRY_RUN` di environment tidak mengirim input sama sekali. Uji dengan pesan ke jendela Precisio dan `PrintWindow`, dengan `APPDATA` sendiri supaya pengaturan pengguna tidak tersentuh. Jangan menggerakkan mouse atau keyboard sungguhan tanpa izin pengguna.

## Konvensi kode

- Nama, komentar, dan teks UI berbahasa Inggris. Teks UI ada di `strings.rs`, jangan ditulis langsung di kode UI. Teks berisi hitungan memakai `text::count`, yang memilih bentuk tunggalnya. Teks memakai tanda petik lengkung (’).
- Angka dan durasi yang tampil diformat seperti bahasa Inggris, apa pun pengaturan Windows: "1,284 clicks", "2.2 s".
- Peringatan compiler dan clippy menggagalkan build. Pengecualian ditulis dengan `#[expect(…, reason = "…")]`.
- Setiap blok `unsafe` punya komentar `// SAFETY:` yang menyebut kenapa aman.
- Playback dan auto clicker berjalan di thread latar belakang dan dihentikan lewat `Stopper`; keduanya tidak pernah memblokir thread jendela.
- Hook callback harus secepat mungkin: salin event ke antrean lalu kembalikan `CallNextHookEx`. Jangan melakukan I/O atau update UI di dalam callback.
- Koordinat disimpan dalam piksel fisik layar; aplikasi `PerMonitorV2` DPI aware.
- Event yang dihasilkan oleh `SendInput` milik Precisio sendiri ditandai lewat `dwExtraInfo` (`INPUT_TAG`) dan diabaikan oleh recorder.
- Format file macro punya field `version`; perubahan skema wajib menulis migrasi dan tesnya. File `.precisio` dan `settings.json` dari versi C# harus tetap terbaca.
- Isi file `.precisio` adalah daftar langkah, satu model untuk rekaman dan susunan manual. Event rekaman disimpan sebagai langkah tingkat rendah (gerak, tekan/lepas tombol, scroll) dengan posisi apa adanya, dengan langkah Wait berisi selisih waktu di antaranya. Jangan digabung jadi "klik" atau "ketik teks" secara otomatis tanpa opsi eksplisit dari pengguna.
- Durasi (Wait dan aksi Tahan) disimpan sebagai bilangan bulat mikrodetik. Pemutar menjalankan waktu virtual yang bertambah dengan setiap durasi, termasuk melewati pengulangan. Aksi dijalankan pada `mulai + waktu_virtual / kecepatan`, sehingga tidak ada error yang menumpuk.
- Tombol keyboard disimpan dengan nama stabil (`Key::name`, misalnya `Ctrl`, `NumPad5`, `Vk7E`), bukan angka VK.
- Setiap logika di `precisio-core` punya unit test. Kode di `precisio-win32` cukup dibungkus tipis tanpa logika.

## Akurasi rekam dan putar

Aturan ini berasal dari analisis kenapa TinyTask tidak akurat (lihat `docs/research/tinytask.md`). Jangan dilanggar demi kesederhanaan.

- **Jadwal absolut, bukan relatif.** Event ke-i diputar pada `start + t_i / speed`, dengan `t_i` dihitung dari awal rekaman (untuk langkah manual: jumlah kumulatif jeda). Jangan menunggu `t_i - t_(i-1)` setelah event sebelumnya, karena error pembulatan akan menumpuk. Tunggu dengan `Clock::wait_until` sampai waktu target (di produksi: waitable timer resolusi tinggi, lihat "Stack"), bukan spin-wait. Jangan membulatkan jeda satu per satu.
- **Klik selalu membawa koordinat.** Setiap event tombol mouse menyimpan posisinya. Saat diputar, gerak dan klik dikirim dalam satu panggilan `SendInput` dengan `MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`. Normalisasi koordinat terhadap virtual screen (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN`) dengan pembulatan yang benar, bukan terhadap monitor utama saja.
- **Rekam semua input mouse.** `WM_MOUSEWHEEL`, `WM_MOUSEHWHEEL`, tombol tengah, dan X1/X2 dicatat dan diputar sebagai event mouse, bukan keyboard. Jangan membuang gerakan berdasarkan checksum atau heuristik "posisi tidak berubah"; catat setiap event yang dikirim hook.
- **Jangan pernah membuang event tombol.** Pada kecepatan berapa pun, semua klik dan key down/up wajib diputar dengan urutan yang sama. Penggabungan gerakan mouse boleh sebagai opsi, tapi posisi kursor tepat sebelum setiap klik harus sama dengan rekaman.
- **Timestamp dari QPC di dalam callback.** Ambil `precisio_win32::now()` saat hook callback dipanggil, sebelum event masuk antrean. Jangan memakai `GetTickCount`, `SystemTime`, atau waktu saat event dibaca dari antrean.

Setiap aturan di atas punya unit test di `precisio-core` dengan jam palsu (`fakes.rs`). Daftar kasusnya ada di `docs/research/tinytask.md`.

## Hal yang harus diperhatikan

- Jangan menambahkan fitur yang menyembunyikan proses, menghindari anti-cheat, atau berjalan tanpa terlihat oleh pengguna. Aplikasi harus selalu tampak di taskbar atau tray saat aktif.
- `SendInput` tidak bisa mengirim input ke jendela yang berjalan sebagai administrator jika Precisio tidak juga berjalan sebagai administrator (UIPI). Tampilkan pesan yang jelas, jangan diam-diam gagal.
- Uji perubahan timing dengan jam palsu, bukan dengan `thread::sleep` di tes.

## Git

- Branch: `feat/...`, `fix/...`, `chore/...`.
- Pesan commit gaya Conventional Commits (`feat: tambah jitter interval`).
- Pastikan `cargo clippy --workspace --all-targets` dan `cargo test --workspace` lulus sebelum commit.
