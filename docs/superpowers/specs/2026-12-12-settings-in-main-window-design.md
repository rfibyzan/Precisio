# Desain: Pengaturan di dalam jendela utama

> Catatan: tinggi halaman dan letak pesan hotkey di sini sudah diganti oleh `2026-12-24-editor-in-main-window-design.md`: jendela tidak lagi berubah ukuran saat Pengaturan dibuka. Aturan lainnya tetap.

Mengganti cara Pengaturan dibuka dari spec 7.2 (`2026-12-12-settings-window-design.md`). Isi Pengaturan, aturan hotkey (7.3), tray (7.4), dan bahasa (7.5) tidak berubah.

## Tujuan

Tombol ⚙ tidak lagi membuka jendela kedua. Pengaturan tampil di jendela utama yang sama, menggantikan isinya sampai Batal atau Simpan.

Bukan tujuan: mengubah isi Pengaturan, menjadikan Pengaturan tab ketiga, atau menerapkan perubahan tanpa Simpan.

## Pendekatan

Dua cara dipertimbangkan:

1. **Panel anak (dipilih).** `SettingsWindow` menjadi `SettingsPage`, jendela anak (`WS_CHILD`, `WS_EX_CONTROLPARENT`) di area klien jendela utama, di bawah title bar. Kode Pengaturan sebagian besar tetap dan tetap terpisah dari `MainWindow`.
2. **Halaman ketiga di `MainWindow`**, seperti `Page.AutoClicker` dan `Page.Macro`. Ditolak karena hampir semua kode Pengaturan harus ditulis ulang ke `MainWindow` yang sudah besar, dengan risiko regresi lebih besar untuk hasil yang sama.

Bentuk di layar (pilihan pemilik proyek): halaman pengganti, bukan tab ketiga.

Desain referensi: frame "Pengaturan (ID)", "Settings (EN)", dan versi Dark-nya di `docs/design/Precisio-UI.figcraft`. Title bar-nya sama dengan jendela utama: ⚙ tampak aktif, Pin pudar (nonaktif), lalu minimize dan tutup.

## Perilaku

- **Buka:** ⚙ (nonaktif selama ada yang berjalan, seperti sekarang). Baris tab, isi tab, dan baris status disembunyikan; panel Pengaturan mengisi area di bawah title bar. Tinggi jendela mengikuti panel, sudut kiri atas tetap (seperti saat pindah tab). Title bar menulis "Pengaturan" / "Settings" (`Strings.TitleSettings`). Fokus ke kolom hotkey pertama.
- **Tutup:** Batal, Simpan, atau ⚙ ditekan lagi (sama dengan Batal). Tab yang terakhir dibuka tampil lagi dengan tingginya sendiri, dan fokus kembali ke ⚙.
- **Selama terbuka:** hotkey tidak memulai apa pun (`_modalDepth`), berhenti darurat tetap bekerja. Pin nonaktif, karena "Selalu di atas" ada di panel dan baru berlaku setelah Simpan. Tutup (✕) membatalkan Pengaturan lalu menutup aplikasi seperti sekarang. Minimize dan tray tetap bekerja; panel masih terbuka saat jendela ditampilkan lagi.
- **Esc** tidak membatalkan, sama seperti sekarang, karena Esc bisa dipilih sebagai hotkey.
- **Klik di luar kolom hotkey** membatalkan tangkapannya, termasuk klik di title bar jendela utama.
- **Tema Windows dan DPI:** jendela utama meneruskan perubahan tema (`WM_SETTINGCHANGE`) dan DPI ke panel. Panel memakai palet, font, dan DPI jendela utama.
- **Navigasi Tab:** `IsDialogMessage` di jendela utama menjangkau kontrol panel lewat `WS_EX_CONTROLPARENT`. `Program` tidak perlu lagi memeriksa `SettingsWindow.Current`.

## Yang dibuang

Title bar sendiri, `CenterOnOwner`, penanganan `WM_DPICHANGED` sendiri, dan pengaktifan/penonaktifan jendela utama.

## Diserahkan ke pembangun

Nama dan pembagian method, cara jendela utama menyembunyikan kontrol tab (boleh memakai `ShowPage` yang ada), dan pemindahan string yang hanya dipakai jendela lama.

## Dokumen yang ikut diubah

CLAUDE.md (bagian "Pengaturan": "Jendela terpisah" menjadi halaman di jendela utama) dan catatan di spec 7.2 bahwa cara membuka diganti spec ini.
