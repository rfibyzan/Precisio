# Pengaturan 7.3: hotkey yang bisa diatur

Tahap 7.3 dari "Tray dan settings". Melanjutkan jendela Pengaturan 7.2 (`2026-12-12-settings-window-design.md`).

## Tujuan

Pengguna bisa mengganti keempat hotkey Precisio (mulai/berhenti auto clicker, rekam, putar, berhenti darurat) dari
jendela Pengaturan, tanpa restart. Hotkey darurat boleh diganti tapi tidak bisa dikosongkan, supaya selalu ada jalan
untuk berhenti.

Bukan tujuan: hotkey per macro, hotkey dengan klik mouse, atau urutan tombol (tekan A lalu B).

## Keputusan pemilik

- Tombol ketik tanpa pengubah (A, Space, Enter) boleh dipakai sebagai hotkey, dengan peringatan kuning: hook
  menelan tombol itu di semua aplikasi selama Precisio terbuka, jadi tombol itu tidak bisa diketik di mana pun.
- Sisanya diserahkan ke implementer ("kerjakan dengan pilihan kamu"); keputusan di bawah adalah pilihan implementer.

## Pendekatan

Dipertimbangkan:

1. **Tangkap lewat hook keyboard (dipilih).** Selama kolom menunggu, `HotkeyFilter.Capturing` menyala: setiap tombol
   fisik ditelan dan dikirim ke kolom lewat `PostMessage`. Hanya cara ini yang bisa menangkap hotkey yang sedang
   dipakai (hook menelannya sebelum sampai ke jendela), tombol Win, Alt (yang jika tidak akan membuka menu), dan
   kombinasi yang didaftarkan aplikasi lain lewat `RegisterHotKey` (Windows tidak mengirimnya ke jendela biasa).
2. Tangkap dari `WM_KEYDOWN` seperti `KeyCaptureField` di editor. Hotkey yang sedang dipakai, Win, dan hotkey
   aplikasi lain tidak bisa ditangkap, sehingga butuh daftar pilihan seperti di editor. Ditolak: kolom hotkey justru
   harus bisa menerima tombol-tombol itu.
3. Matikan hook selama Pengaturan terbuka. Ditolak: hotkey darurat harus selalu bekerja, dan hotkey milik aplikasi
   lain tetap tidak sampai.

## Perilaku

### Model (Core, dites)

- `HotkeyBindings(StartStop?, Record?, Play?, Emergency)`, dengan `Default` F6, F8, F9, Esc.
- `Conflicts()` / `ConflictsOf(action)`: dua hotkey bentrok jika `HotkeyFilter` akan menembakkan keduanya pada tekanan
  yang sama, yaitu tombol utama sama dan kelompok pengubah sama. Kiri dan kanan dianggap sama. Hotkey darurat cocok
  walau ada pengubah tambahan, jadi ia bentrok dengan hotkey lain yang tombol utamanya sama dan pengubahnya mencakup
  pengubah darurat.
- `BlocksTyping(chord)`: benar untuk tombol ketik tanpa pengubah (huruf, angka, tanda baca, numpad, Space, Enter,
  Tab, Esc, Backspace, Insert, Delete, Home/End/PgUp/PgDn, panah), dan untuk chord yang tombol utamanya pengubah
  (misalnya `Ctrl` saja), yang menelan semua pintasan dengan pengubah itu.
- `ForHotkey(chord)`: arti chord hasil tangkapan sebagai hotkey, yaitu pengubahnya tanpa sisi (`LeftCtrl` menjadi
  `Ctrl`) ditambah tombol non-pengubah terakhir. `Ctrl+A+B` menjadi `Ctrl+B`. Chord yang isinya pengubah saja tidak
  diubah.
- `RegisterModifiers(chord)`: flag `MOD_*` untuk `RegisterHotKey`.

### Hook (Core, dites)

- `HotkeyDecision` mendapat `Captured`. Selama `Capturing`, setiap tombol fisik turun dan naik ditelan dan ditandai
  `Captured`, kecuali hotkey darurat yang sedang dipersenjatai, yang tetap menghentikan semuanya. Input dari Precisio
  sendiri tidak pernah ditangkap.
- Tombol yang masih ditahan saat tangkapan selesai tetap ditelan saat dilepas.
- `SetBindings` mengganti tabel hotkey secara utuh (`Volatile`), jadi hook tidak pernah melihat perubahan setengah
  jadi.

### Kolom hotkey (`Ui/HotkeyField`)

- Menampilkan chord sebagai keycap kecil seperti petunjuk di tombol. "Tidak ada" bila dikosongkan.
- Klik, Space, atau Enter memulai tangkapan ("Tekan tombol…"). Tombol dikumpulkan sampai semua dilepas
  (`ChordBuilder`), lalu chord disimpan lewat `ForHotkey`.
- Batal: klik di luar kolom (termasuk area kosong dan title bar jendela), fokus pindah, atau jendela ditutup. Esc
  tidak membatalkan karena Esc bisa dipilih sebagai hotkey.
- ✕ di kanan, `Delete`, atau `Backspace` mengosongkan hotkey, kecuali Berhenti darurat.
- Bingkai merah (`DestructiveText`) untuk bentrok, kuning (`Warning`) untuk peringatan. Nama aksesibel:
  "Rekam macro: F8".

### Jendela Pengaturan

- Bagian Hotkey di atas Tampilan: empat baris (label kiri, kolom 160 px kanan), pesan per baris di bawah kolomnya,
  lalu teks bantuan.
- Pesan, urut prioritas: bentrok ("Sudah dipakai untuk {aksi}.", merah, Simpan nonaktif); tombol ketik ("{chord}
  tidak bisa diketik atau dipakai di aplikasi lain selama Precisio terbuka.", kuning, tidak untuk Berhenti darurat
  karena ia hanya aktif saat ada yang berjalan); dipakai aplikasi lain (`HotkeyShared`, kuning, dicek dengan
  `RegisterHotKey` lalu dilepas, dilewati untuk chord pengubah saja).
- Kembalikan default juga mengembalikan hotkey. Batal tidak mengubah apa pun.

### Jendela utama

- Hotkey dibaca dari `settings.json` saat mulai dan diterapkan dengan `SetBindings` setelah Simpan. Petunjuk tombol
  (Mulai, Rekam, Putar, Rekam di sini, Uji putar), tombol di baris status, teks bantuan tab Macro, editor kosong,
  dan bantuan penangkap tombol di editor mengikuti hotkey yang dipakai. Hotkey yang dikosongkan tidak punya petunjuk.
  Saat merekam tanpa hotkey rekam, baris status tidak menampilkan tombol (berhenti lewat tombol Berhenti).
- Daftar tombol di penangkap tombol editor diawali tombol utama hotkey yang sedang dipakai, lalu Esc dan Tab
  (`ChordBuilder.ListKeyGroups`).
- Cadangan `RegisterHotKey` untuk darurat memakai tombol utama darurat dengan setiap kombinasi pengubah yang mencakup
  pengubah darurat.
- Peringatan "dipakai aplikasi lain" di jendela utama dicek ulang setelah hotkey berubah.

### File

`settings.json` mendapat `"hotkeys": { "startStop": "F6", "record": "F8", "play": "F9", "emergency": "Esc" }`.
String kosong berarti dikosongkan, hilang berarti default. Nama tombol tidak dikenal memberi default untuk hotkey itu
saja. Darurat kosong memberi default. Bila hotkey di file saling bentrok, semuanya kembali ke default. Versi tetap 1
(field baru yang opsional). `+` ditulis apa adanya (`UnsafeRelaxedJsonEscaping`, aman karena file lokal, bukan HTML).

## Batasan yang diketahui

- Ctrl+Alt+Del tidak bisa ditangkap (Windows mengambilnya sebelum hook).
- Tombol yang sudah ditahan sebelum tangkapan mulai tidak masuk chord.
- Teks bahasa Inggris menyusul di 7.5.
