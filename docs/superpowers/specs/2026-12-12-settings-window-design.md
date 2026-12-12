# Desain: jendela Pengaturan dasar (7.2)

Tanggal: 2026-12-12. Status: pemilik proyek memilih B ("ingat juga nilai tab") dan menyerahkan sisanya ("kerjakan dengan pilihan kamu").

> Catatan: cara membuka Pengaturan di sini (jendela terpisah) sudah diganti oleh `2026-12-12-settings-in-main-window-design.md`: Pengaturan sekarang halaman di dalam jendela utama. Isi dan aturan simpannya tetap.

Bagian 2 dari 5 pekerjaan "tray dan pengaturan" (lihat `2026-12-11-custom-title-bar-design.md`). Dirilis bersama title bar custom: tombol ⚙ baru muncul sekarang.

## Maksud

Precisio dipakai cepat lewat hotkey. Saat ini semua pilihan kembali ke default setiap kali dibuka: tema selalu mengikuti Windows, Pin lepas, interval auto clicker dan kecepatan macro harus diisi ulang. Tahap ini menambah jendela Pengaturan dan `settings.json` yang mengingat semuanya.

## Sasaran

1. Tombol ⚙ di title bar jendela utama (kiri Pin) membuka jendela Pengaturan.
2. Isi jendela hanya pilihan yang sudah bekerja: **Tampilan › Tema** (Ikuti Windows, Terang, Gelap) dan **Umum › Selalu di atas**. Hotkey (7.3), Minimize ke tray (7.4), dan Bahasa (7.5) ditambahkan di tahapnya, tidak ditampilkan mati sekarang.
3. Tombol Kembalikan default, Batal, Simpan. Pilihan baru berlaku setelah Simpan, tanpa restart.
4. `%APPDATA%\Precisio\settings.json` mengingat: tema, selalu di atas, tab terakhir, posisi jendela utama, semua isian tab Auto Clicker, dan kecepatan serta pengulangan tab Macro.

## Bukan sasaran

- Mengingat macro yang terakhir dibuka (file macro punya alurnya sendiri).
- Ukuran atau posisi editor.
- Pratinjau tema sebelum Simpan.

## Perilaku (keputusan saya)

- **Kapan disimpan:** saat Simpan di Pengaturan, saat Pin ditekan, saat jendela utama ditutup, dan saat Windows logoff/shutdown (`WM_ENDSESSION`, karena `WM_CLOSE` tidak datang). Penulisan atomik: file sementara lalu `File.Move(..., overwrite: true)`.
- **Gagal menulis:** dari Simpan muncul pesan peringatan, pilihan tetap berlaku untuk sesi ini. Saat keluar atau logoff, gagal menulis diabaikan (tidak ada yang bisa dilakukan pengguna).
- **Membaca toleran:** file tidak ada, lebih dari 1 MB, JSON rusak, atau tipe salah → semua default. Nilai yang tidak dikenal (nama tema, tombol, kecepatan di luar preset, angka di luar batas kolom) → default untuk nilai itu saja, sisanya tetap terbaca. File dari versi Precisio yang lebih baru dibaca sebisanya.
- **Isian tab:** disimpan sebagai angka JSON. Isian yang tidak berupa bilangan bulat saat disimpan (misalnya kosong) kembali ke default. Batas baca sama dengan kolomnya: paling banyak 9 karakter, angka tanpa tanda kecuali X dan Y.
- **Posisi jendela:** sudut kiri atas dalam piksel fisik. Dipakai hanya bila title bar di posisi itu masih kelihatan di salah satu monitor; kalau tidak, Windows memilih posisi.
- **Pin dan "Selalu di atas"** adalah satu nilai. Pin langsung berlaku dan langsung tersimpan.
- **Selama Pengaturan terbuka** jendela utama nonaktif dan hotkey tidak memulai apa pun (seperti dialog lain); berhenti darurat tetap bekerja. ⚙ nonaktif selama auto clicker, playback, atau rekaman berjalan, supaya tombol Berhenti tidak pernah terkunci di balik jendela.
- **Keyboard:** Tab berpindah antarkontrol, Enter = Simpan (kecuali fokus di tombol lain), Esc = Batal. Panah kiri/kanan berpindah pilihan tema (seperti segmented control).
- **Tema:** satu sumber `AppTheme` di App. "Ikuti Windows" tetap ikut perubahan Windows secara langsung; Terang/Gelap mengabaikannya. Editor yang terbuka ikut berganti saat Simpan.
- **Kembalikan default** hanya mengembalikan pilihan di jendela ini (Ikuti Windows, tidak selalu di atas), belum disimpan sampai Simpan. Isian tab tidak disentuh.

## Tampilan

Mengikuti "Pengaturan (ID)" di `docs/design/Precisio-UI.figcraft`, lebar 400 px, dengan bagian yang belum ada dihilangkan:

```
┌ ◎ Pengaturan                         ✕ ┐
│ Tampilan                               │
│ Tema                                   │
│ [Ikuti Windows][  Terang  ][  Gelap  ] │
│ ────────────────────────────────────── │
│ Umum                                   │
│ ☑ Selalu di atas                       │
├────────────────────────────────────────┤
│ Kembalikan default      [Batal][Simpan]│
└────────────────────────────────────────┘
```

Judul bagian Semibold 14, label kolom 12 `MutedForeground`, segmented control 36 px dengan latar `Muted`, checkbox 16 px dengan batas `ControlBorder`. Footer 64 px dengan garis atas; Kembalikan default Ghost, Batal Outline, Simpan Primary. Petunjuk "F6" pada tombol footer di desain adalah sisa komponen dan tidak dipakai. Jendela tidak bisa di-resize, tanpa tombol taskbar (dimiliki jendela utama), dan muncul di tengah jendela utama.

## Pendekatan

- **A (dipilih): model di Core, berkas di App.** `AppSettings` dan `SettingsFile` (baca/tulis JSON, source generator) di `Precisio.Core/Settings`, dites. `SettingsStorage` di App hanya membaca dan menulis file. Isian tab memakai `AutoClickerForm` dan `MacroPlaybackForm` yang sudah ada, jadi tidak ada model kedua untuk nilai yang sama.
- B: simpan teks kolom apa adanya. Ditolak: file berisi angka sebagai string, dan teks rusak bisa masuk kembali ke kolom.
- C: registry. Ditolak: CLAUDE.md menetapkan `settings.json`, dan aplikasi portabel lebih mudah dibersihkan dengan satu file.

## Format

```json
{
  "version": 1,
  "theme": "system",
  "alwaysOnTop": false,
  "tab": "autoClicker",
  "mainWindow": { "x": 120, "y": 80 },
  "autoClicker": {
    "hours": 0, "minutes": 0, "seconds": 0, "milliseconds": 100, "intervalJitterMs": 0,
    "button": "left", "clickType": "single",
    "repeat": "untilStopped", "repeatCount": 10,
    "position": "cursor", "x": 0, "y": 0, "positionJitterPx": 0
  },
  "macro": { "speed": 1, "repeat": "count", "repeatCount": 1, "durationMinutes": 5 }
}
```

## Yang diserahkan ke pembangun

Nama kunci resource, pembagian file di App, dan detail gambar checkbox, selama mengikuti token `Palette` dan aturan kontras di CLAUDE.md.
