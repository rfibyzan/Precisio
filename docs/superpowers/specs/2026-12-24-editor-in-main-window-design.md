# Editor macro di jendela utama, satu ukuran jendela

Status: disetujui (24 Desember 2026).

Mengganti cara editor dibuka dari spec editor macro (`2026-12-09-macro-block-editor-design.md`, "Jendela terpisah") dan susunan panelnya dari spec 6b (`2026-12-11-macro-editor-6b-design.md`). Model macro, format file, perekam, pemutar, kartu langkah, dan pintasan yang sudah ada tidak berubah.

## Tujuan

Dua permintaan pemilik proyek:

1. "Saya masih kurang suka dengan Macro Editor yang membuka Window baru."
2. "Serta dari Autoclicker ke Macro itu jangan berbeda ukuran windowsnya harus sama."

Hasilnya: Precisio hanya punya satu jendela, dan ukurannya tidak berubah, baik saat pindah halaman maupun saat ada pesan.

Yang sudah dipilih pemilik proyek: pengaturan langkah di bawah daftar (tampilan A), dengan ukuran tab Auto Clicker sekarang dan tombol ← di kiri atas. Sisanya usulan Claude, disetujui atau dikoreksi lewat dokumen ini.

Tidak termasuk: jendela yang bisa ditarik lebih besar, dan perubahan lain di tab Auto Clicker dan Macro.

## Pendekatan

Tempat pengaturan langkah:

| Pilihan | Untung | Rugi |
| --- | --- | --- |
| **A. Panel di bawah daftar (dipilih)** | Daftar tidak bergeser saat memilih langkah lain; lebar isian selalu sama | Sekitar 5 kartu terlihat saat panel terbuka |
| B. Kartu terbuka di tempat | Pengaturan menempel di langkahnya | Kartu lain bergeser di setiap pilihan; isian menyempit di blok bersarang |
| C. Halaman tersendiri per langkah | Daftar selalu penuh | Bolak-balik untuk setiap langkah |

Ukuran jendela: semua halaman memakai ukuran tab Auto Clicker. Membesarkan semuanya ke ukuran editor lama (760 px) ditolak, karena Auto Clicker jadi setengah kosong. Jendela yang bisa ditarik ditunda sampai editor terasa sempit.

Cara membuatnya: `EditorWindow` menjadi `EditorPage`, jendela anak di bawah title bar seperti `SettingsPage`. Menulis ulang editor ke dalam `MainWindow` ditolak: hasilnya sama, risikonya lebih besar. Bagian bawah (tombol rekam dan putar, baris status) tetap milik jendela utama, jadi letaknya sama di tab Macro dan editor, dan kodenya tidak ganda.

Gambarnya ada di `docs/design/Precisio-UI.figcraft`: layar Auto Clicker, Macro, Editor Macro, Pengaturan, dan papan "Pengaturan langkah / Setiap jenis".

## Ukuran jendela

- Isi jendela 400 × 662 px (96 DPI) untuk Auto Clicker, Macro, editor, dan Pengaturan. Hanya pindah ke monitor dengan skala lain yang mengubahnya.
- Garis, tombol, dan baris status di bagian bawah dihitung dari tepi bawah, jadi letaknya sama di Auto Clicker, Macro, dan editor. Di tab Macro, sisa ruangnya ada di atas garis itu.

### Pesan

- Pesan dan peringatan tampil di baris status, menggantikan "Siap" dan isinya: ikon peringatan dan teks paling banyak dua baris, merah untuk kesalahan dan kuning untuk peringatan. Semua teks yang ada sudah diukur dan muat dalam kedua bahasa.
- Selama berjalan atau merekam, baris itu selalu menampilkan status dan tombol berhentinya.
- Bila ada beberapa, urutannya: kesalahan isian, pesan terakhir, lalu peringatan macro. Pesan hilang saat isian diubah, pindah halaman, atau sesuatu dimulai. Peringatan macro tetap ada selama masalahnya ada, juga di editor.
- Peringatan interval di bawah 10 ms ditulis kuning di kanan judul "Interval" ("Di bawah 10 ms bisa memperlambat aplikasi lain"), supaya jumlah klik tetap terlihat di baris status.

## Editor

```
┌ ← Editor Macro  isi-formulir.precisio •    ⚙ 📌 – ✕ ┐
│ [+ Tambah langkah Ins]             [Simpan Ctrl+S]  │
├─────────────────────────────────────────────────────┤
│  1  [jam]  1 dtk                              Wait  │
│  2  [↻]   11 dtk · 3 langkah         Ulangi 5 kali  │
│  3  │ [F]                                    Tekan  │
│  4  │ [jam]  200 ms                           Wait  │
│  5  │ [W]   2 dtk                            Tahan  │ ← dipilih
├─────────────────────────────────────────────────────┤
│ Tombol keyboard  langkah 5      Duplikat  Hapus  ✕  │
│ Tombol [ W          ▾]    Aksi [ Tekan | Tahan ]    │
│ Durasi [ 2 ] [dtk ▾]      Setelah itu W dilepas     │
├─────────────────────────────────────────────────────┤
│ [   Rekam di sini F8   ]   [     Uji putar F9     ] │
│ (Siap) 7 langkah · total 12 dtk  Berhenti darurat Esc │
└─────────────────────────────────────────────────────┘
```

### Buka dan kembali

- **Buka:** "Edit langkah" (tanpa "…", karena tidak lagi membuka jendela) atau "Baru". Editor menggantikan tab dan isinya, dengan fokus di daftar langkah.
- **Kembali:** tombol ← di tempat logo, atau `Alt+←`. Tab Macro tampil lagi dengan fokus di "Edit langkah". Tidak ada pertanyaan, karena tidak ada yang hilang: perubahannya tetap di macro yang terbuka, kartu file menulis "belum disimpan", dan Simpan aktif.
- **Riwayat urungkan, pilihan, dan lipatan** tetap ada saat editor dibuka lagi, sampai macro lain dibuka, dibuat, atau direkam. Bila semua perubahan diurungkan, macro tidak ditandai berubah, seperti sekarang.
- **Title bar:** "Editor Macro", nama file, dan titik bila belum disimpan. Nama yang panjang dipotong, titiknya tidak. ⚙ dan Pin tetap bekerja; Pengaturan yang dibuka dari editor kembali ke editor.
- **Menutup Precisio** (✕, atau Keluar di tray) menanyakan dulu bila macro berubah dan belum disimpan. Sekarang pertanyaan itu hanya muncul bila editor terbuka, jadi rekaman yang belum disimpan bisa hilang tanpa ditanya.

### Daftar langkah

- Selebar jendela. Kartu lebih lebar daripada di editor sekarang, jadi geser ke samping baru perlu di tingkat keempat.
- Saat sebuah macro pertama kali dibuka di editor, tidak ada langkah yang dipilih dan daftarnya penuh (sekitar 8 kartu). Selama tidak ada yang dipilih, langkah baru dan hasil rekaman masuk di akhir. `↓` atau `Home` memilih langkah pertama, `↑` atau `End` yang terakhir.

### Panel pengaturan

- Muncul saat ada langkah yang dipilih, setinggi 189 px untuk semua jenis langkah. Daftar menyusut di atasnya dan bergeser secukupnya supaya langkah yang dipilih tetap terlihat.
- Ditutup dengan ✕ di panel atau `Esc`: isian yang sedang diketik diterapkan, pilihan dilepas, dan fokus kembali ke daftar. Saat kolom tombol sedang menunggu tombol, `Esc` pertama hanya membatalkan itu.
- Panel yang tertutup baru terbuka saat tombol mouse dilepas, supaya kartu bisa langsung diseret. Klik kedua dari klik ganda pada kartu tidak mengenai panel yang baru muncul di bawah kursor, supaya tidak menekan Hapus tanpa sengaja.
- Baris judul berisi jenis langkah, nomornya, Duplikat, Hapus, dan ✕. `Tab` melewati isian dulu, lalu ketiga tombol itu. Pintasan Duplikat dan Hapus tertulis di menu klik kanan, tidak lagi di tombolnya.
- Isiannya paling banyak dua baris:

| Yang dipilih | Baris 1 | Baris 2 |
| --- | --- | --- |
| Wait | Durasi | |
| Klik mouse | Tombol, Aksi, dan Durasi bila Tahan | Posisi (dropdown), lalu X, Y, Pilih bila koordinat tetap |
| Scroll | Arah, Jumlah tik | Posisi, seperti Klik mouse |
| Gerak kursor | X, Y, Pilih di layar | |
| Tombol keyboard | Tombol, Aksi (Tekan, Tahan) | Durasi bila Tahan; selain itu petunjuk kolom tombol |
| Tombol keyboard dari rekaman | Tombol | Aksi (Tekan, Tahan, Mulai tahan, Lepas) |
| Ketik teks | Kolom teks setinggi dua baris | |
| Ulangi | Berapa kali, Jumlah putaran | Ringkasan isi blok |
| Tahan sambil | Yang ditahan (Keyboard, Mouse) dan tombolnya | Posisi bila Mouse; petunjuk kolom tombol bila Keyboard |
| Beberapa langkah | Petunjuk `Ctrl+G` | |
| Akhir blok | "Pengaturannya ada di langkah pembuka bloknya." | |

- Memilih Tahan di Klik mouse memunculkan Durasi di ruang kosong sebelah kanan; Tombol dan Aksi tidak bergeser.
- Daftar tombol yang tidak bisa ditangkap ("Atau pilih dari daftar…") menjadi tombol ▾ di ujung kanan kolom tombol, dengan nama lengkapnya untuk pembaca layar.
- Kesalahan isian: bingkai merah di kolomnya, dan pesannya di baris status.
- Cara menerapkan perubahan, urungkan, dan pintasan milik kolom ketik tetap seperti di spec 6b.

### Rekam, putar, dan hotkey

- Tombol bawah menjadi "Rekam di sini" dan "Uji putar", keduanya outline karena tombol utama halaman ini "Tambah langkah". Baris status menampilkan jumlah langkah dan total durasi, dan selama berjalan isinya sama dengan di tab Macro.
- Selama berjalan atau merekam, ← nonaktif seperti tab. Menyunting tetap bisa, seperti sekarang.
- `F6` di editor pindah ke tab Auto Clicker lalu mulai, karena tombol berhentinya ada di sana. `F9` dengan isian putar yang salah pindah ke tab Macro dan menunjuk kolomnya. Keduanya sama dengan ←: tidak ada perubahan atau riwayat yang hilang.

## Pengaturan

Isinya tetap, hanya dirapatkan:

- Tema dan Bahasa masing-masing satu baris: label di kiri, pilihannya di kanan.
- "Selalu di atas" dan "Minimize ke system tray" berdampingan.
- Pesan hotkey menjadi teks pendek di bawah nama hotkeynya, di samping kolomnya: "Sama dengan Putar macro" (merah), "Tidak bisa dipakai mengetik", atau "Juga dipakai aplikasi lain" (kuning). Petunjuk di bawah keempat kolom menjelaskan akibatnya: aplikasi lain tidak menerima hotkey ini selama Precisio terbuka.

## Yang berubah di kode

- **Core:** `MacroEditor` bisa tanpa pilihan dan melepas daftar barisnya selama editor tertutup, supaya rekaman panjang tidak menahan memori. `InspectorLayout` diganti aturan panel dua baris. `EditorShortcuts` mendapat `Alt+←`. Semuanya dengan tes, termasuk bahwa setiap jenis langkah muat di dua baris.
- **App:** `EditorWindow` menjadi `EditorPage`; `TitleBar` mendapat tombol kembali dan titik "belum disimpan". Yang dibuang: jendela dan title bar kedua, tinggi jendela yang mengikuti isi, dan kotak pesan di atas tombol.
- **Desain:** layar editor, Macro, Auto Clicker, dan Pengaturan di FigCraft diperbarui sebelum kodenya, dalam bahasa Indonesia dan Inggris, terang dan gelap. Papan usulan lalu dihapus.
- **Dokumen:** CLAUDE.md, dan catatan di spec editor macro, 6b, dan Pengaturan bahwa bagian ini menggantikannya.

Diserahkan ke pembangun: lebar tiap isian di panel, nama kelas dan pembagian filenya, dan urutan pengerjaan, asalkan `main` tidak pernah berisi editor yang setengah pindah.

## Pemeriksaan

- `dotnet build` dan `dotnet test` bersih, publish AOT tanpa peringatan.
- Tangkapan layar setiap halaman dan setiap jenis langkah di panel, dalam dua bahasa dan dua tema, di 100% dan 150%. Ukuran jendela diukur di setiap halaman, dengan dan tanpa pesan, dan harus sama.
- RAM privat dan CPU idle tidak lebih tinggi dari sekarang (6,6 MB, 0%).
