# Tampilan dua panel, ditulis ulang dalam Rust

Status: arah A dan Rust dipilih pemilik proyek (25 Desember 2026), dan sudah dibuat di `crates/`. Rincian di bawah adalah usulan Claude dan masih bisa dikoreksi.

## Tujuan

Permintaan pemilik proyek:

1. "UI nya masih kurang suka saya. Tolong rombak", lalu "Saya suka dengan desain A".
2. "Kerjakan dalam rust ya".

Hasilnya: satu `Precisio.exe` dari Rust dengan tampilan dua panel, semua fungsi yang ada sekarang, dan file `.precisio` serta `settings.json` lama tetap terbaca.

Tidak termasuk: fitur baru, jendela yang bisa ditarik lebih besar, dan kompilasi macro ke `.exe`.

Gagal bila: ada fungsi yang hilang, akurasi rekam atau putar turun, atau idle melewati 10 MB RAM privat atau 0% CPU.

## Pendekatan

| Pilihan | Untung | Rugi |
| --- | --- | --- |
| **A. Win32 langsung dari Rust (dipilih)** | Paling ringan; kontrol asli Windows (fokus, keyboard, pembaca layar) tetap dipakai; perilaku yang sudah teruji bisa dipindah apa adanya | Semua gambar ditulis sendiri, seperti sekarang |
| B. Framework UI Rust (egui, Slint, Iced) | Menulis tampilan lebih cepat | Lebih besar dan lebih boros RAM; menggambar kontrol sendiri, bukan kontrol Windows |
| C. Inti Rust, tampilan tetap C# | Sebagian kode tidak disentuh | Dua bahasa dalam satu aplikasi tanpa keuntungan |

A mengikuti prinsip ringan di CLAUDE.md.

## Susunan kode

```
Cargo.toml                workspace
crates/
  precisio-core/          logika murni, tanpa Windows; semua tes ada di sini
  precisio-win32/         hook, SendInput, timer resolusi tinggi
  precisio/               jendela dan gambar; menghasilkan Precisio.exe
```

- Aturan dependensi tetap: `precisio` memakai keduanya, `precisio-win32` memakai `precisio-core`, `precisio-core` tidak bergantung ke siapa pun selain `serde` dan `serde_json`.
- `unsafe` dilarang di `precisio-core` (`#![forbid(unsafe_code)]`).
- API Windows lewat `windows-sys` (deklarasi mentah, tanpa pembungkus). Tidak ada framework UI.
- Target `x86_64-pc-windows-msvc`, CRT statis, `lto = "fat"`, `codegen-units = 1`, `panic = "abort"`, `strip = true`.
- Kode C# di `src/` dan `tests/` tetap ada sebagai acuan sampai versi Rust setara. Menghapusnya adalah langkah terakhir dan menunggu persetujuan pemilik.
- Tes C# dipindah bersama kodenya. Tes perilaku yang sama harus lulus di Rust sebelum bagiannya dianggap selesai.
- Perekam menyimpan kejadian mentah dulu. Tidak ada jeda pembersih memori seperti di C# (terukur sampai sekitar 10 ms).

## Jendela

- Isi 760 × 532 px (96 DPI), sama untuk Auto Clicker, Macro, dan Settings. Hanya skala monitor yang mengubahnya. Usulan pertama 760 × 500 ditambah 32 px, supaya semua jenis langkah muat tanpa digulir.
- Title bar 48 px berisi logo, tab Auto Clicker dan Macro, lalu Settings, Pin, Minimize, Close.
- Panel kiri 452 px adalah pekerjaannya; panel kanan 308 px adalah pengaturannya. Jarak tepi 24 px di semua layar.
- Baris status 36 px: keadaan di kiri, "Emergency stop [Esc]" di kanan. Pesan kesalahan dan peringatan menggantikannya. Saat merekam, Esc tidak ditulis karena memang tidak aktif.

## Auto Clicker

- Interval berupa empat angka besar (Bahnschrift SemiBold 52 px, bawaan Windows 10 ke atas; cadangan Segoe UI Semibold). Setiap angka adalah kolom ketik.
- Setelah kolom ditinggalkan, nilainya dirapikan: 5000 ms menjadi 5 s, 90 min menjadi 1 h 30 min. Karena itu lebarnya selalu cukup sampai 23 h 59 min 59 s 999 ms.
- Penggaris geser logaritmis 1 ms sampai 1 menit, bisa dengan keyboard. Interval yang lebih lama tetap bisa diketik; pegangannya berhenti di ujung. Tiap seperlima penggaris adalah satu kelipatan sepuluh; seperlima terakhir 10 s sampai 1 menit.
- "10 clicks per second" memakai satuan yang membuat angkanya minimal 1: per second, minute, hour, atau day.
- Selama berjalan, angka besar menjadi jumlah klik. Batang kemajuan hanya ada bila pengulangannya berjumlah.

## Macro

- Editor menyatu dengan tab Macro. Tidak ada lagi halaman "Edit steps" dan tombol kembali. Riwayat urungkan, lipatan, dan pilihan milik `MacroDocument` sampai macro lain dibuka atau dibuat.
- Kiri: nama file, jumlah langkah, New, Open, Save, daftar kartu langkah, lalu Record, Add step, Play. Dengan langkah terpilih, Record menjadi "Record here".
- Kanan atas: pengaturan langkah terpilih. Kanan bawah: Playback (Speed dan Repeat), selalu terlihat.
- Record tanpa langkah terpilih menambahkan rekaman di akhir macro. Macro baru dimulai dengan New. Dulu Record di tab Macro selalu mengganti macro; perubahan ini membuat satu tombol berarti satu hal.
- Kartu langkah mengikuti aturan yang ada: tombol atau logo di kiri, keterangan kecil, aksi di kanan. Inden 28 px per tingkat, digeser ke samping bila kartu akan lebih sempit dari 248 px. Tanda lipat ada di luar kartu, dan setiap blok punya baris penutup.
- Kombinasi tombol yang panjang memakai keycap lebih kecil, lalu "…" sebelum tombol utamanya, supaya tombol utama selalu terlihat.
- Kesalahan isian langkah tampil di baris label kolomnya, bukan di bawah kolom seperti di gambar, supaya kolom di bawahnya tidak bergeser.
- Pengulangan paling banyak 8 digit; kolomnya 84 px dan pilihannya 168 px.
- Selama diputar, langkah yang sedang berjalan ditandai, termasuk Wait.
- File dengan blok yang bersarang lebih dari 8 tingkat ditolak saat dibuka. Versi C# membukanya dengan peringatan.
- Hanya satu hal yang berjalan pada satu waktu: klik, putar, atau rekam.
- Semua jenis langkah dan pintasan keyboard yang ada tetap ada. `Alt+←` hilang karena halamannya hilang.

## Settings

- Halaman di jendela yang sama: Hotkeys di kiri, Theme dan Window di kanan, lalu Restore defaults, Cancel, Save.
- Pilihan tema tampil sebagai tiga gambar kecil. "Follow Windows" ditulis "Windows".
- Kaki halaman (Restore defaults, Cancel, Save) mulai di 468 px dan menggantikan baris status.
- Seluruh baris sakelar bisa diklik. ✕ di kolom hotkey adalah tombol sungguhan, jadi bisa dicapai dengan Tab.
- Catatan hotkey (bentrok, dipakai aplikasi lain, tombol ketik) tampil di bawah nama hotkeynya.

## Warna dan gerak

- Warna di `docs/design/Precisio-UI.figcraft`, bingkai "Proposal A / …". 60 pasangan warna diukur dan memenuhi 4,5:1 untuk teks serta 3:1 untuk batas dan ikon.
- Garis tab dan pil segmen bergeser 250 ms, hover 150 ms, sakelar 250 ms, semuanya `cubic-bezier(0.22, 1, 0.36, 1)`. Isi tab, menu, dan panel langkah tampil seketika karena sering dipakai.
- Tidak ada gerak bila efek animasi Windows dimatikan, dan tidak ada animasi yang berulang terus.

## Aksesibilitas

- Setiap kontrol adalah jendela Windows sungguhan dengan nama, peran, dan keadaan. Tombol ikon punya nama dan tooltip.
- Cincin fokus 2 px berwarna teks, 2 px di luar kontrol.
- Nama file yang terpotong tampil lengkap di tooltip.

## Urutan pengerjaan

1. `precisio-core` beserta tesnya.
2. `precisio-win32`: timer, SendInput, hook.
3. Jendela, title bar, dan tab Auto Clicker.
4. Tab Macro dengan editor, perekam, dan pemutar.
5. Settings, tray, dan hotkey.
6. Ukur RAM, CPU, ukuran `.exe`, dan ketepatan waktu; perbarui README dan CLAUDE.md; minta persetujuan untuk menghapus kode C# dan mengganti Precisio yang terpasang.

## Hasil ukur

Versi rilis, 25 Desember 2026, di komputer pemilik proyek:

| | Rust | C# (.NET 10, Native AOT) |
| --- | --- | --- |
| Ukuran `.exe` | 0,9 MB | 3,28 MB |
| RAM privat idle | 3,0 MB | 5,6 MB |
| CPU idle | 0 ms per 10 detik | 0 ms per 10 detik |
| Terlambat, median | 0,30–0,35 ms | ~0,3 ms |

- Terlambat p99: 0,91 ms pada klik setiap 1 ms (5.000 kali), 0,65 ms pada setiap 10 ms (1.000 kali). Keterlambatan yang terakhir setara mediannya, jadi tidak ada yang menumpuk.
- Setelah dialog Buka atau Simpan milik Windows dipakai, RAM privat menjadi sekitar 15 MB karena Windows memuat komponennya sendiri ke dalam proses.
- Belum diuji: klik, tombol, dan rekaman dengan mouse serta keyboard sungguhan, pembaca layar sungguhan, dan monitor dengan skala lain. Semua uji sejauh ini memakai pesan ke jendela dan mode tanpa input.
