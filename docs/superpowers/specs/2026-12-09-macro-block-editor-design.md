# Desain: editor macro blok visual

Tanggal: 2026-12-09. Status: menunggu persetujuan pemilik proyek.

## Maksud

Macro di Precisio tidak hanya dibuat dengan merekam gerakan pengguna. Pengguna juga bisa **menyusunnya sendiri langkah demi langkah**, seperti menulis potongan kode, tanpa harus menulis kode:

```
Wait 1 dtk
Tekan F
Wait 2 dtk
```

Sistemnya harus lengkap untuk berbagai kondisi: tekan sekilas, tahan dengan durasi, tahan sambil menjalankan langkah lain, dan pengulangan di dalam macro.

Rekaman dan susunan manual memakai **satu model yang sama**. Hasil rekaman bisa diedit dengan editor ini, dan rekaman bisa disisipkan di tengah susunan manual ("Rekam di sini").

## Sasaran

1. Langkah **Wait** berdiri sendiri, menggantikan "jeda sebelum langkah".
2. Tombol keyboard dan tombol mouse bisa:
   - **Tekan** (turun lalu naik);
   - **Tahan selama durasi** ("Tahan W selama 2 dtk");
   - **Tahan sambil** menjalankan blok langkah ("Tahan Shift sambil: klik, klik"), lalu dilepas otomatis;
   - **Tahan** dan **Lepas** sebagai dua langkah terpisah, untuk kasus yang tidak cocok dengan dua bentuk di atas.
3. Blok **Ulangi N kali** dan **Ulangi terus**, boleh bersarang.
4. Langkah lain dari desain lama tetap ada: klik mouse, scroll, gerak kursor, ketik teks.
5. Editor blok visual: daftar menjorok seperti blok kode, panel pengaturan di kanan, semua bisa dipakai dengan keyboard.
6. Ketepatan waktu sama ketatnya dengan playback rekaman (aturan "Akurasi rekam dan putar" di CLAUDE.md tetap berlaku).

## Bukan sasaran (versi ini)

- **Editor teks/skrip.** Ditunda. Model data harus bisa dicetak dan dibaca sebagai teks nanti tanpa diubah (lihat "Persiapan tampilan teks").
- **Kondisi dan logika:** "jika warna piksel…", "tunggu sampai gambar muncul", variabel, percabangan.
- **Jalur waktu paralel:** dua hal berjalan bebas bersamaan di luar blok "Tahan sambil".
- **Wait acak** (jitter) di dalam macro.
- **Hotkey per macro** dan kompilasi ke `.exe`.

## Anti-sasaran (gagal walau "berfungsi")

- Macro selesai atau dihentikan **dengan tombol masih tertahan** di Windows.
- Macro yang **tidak bisa dihentikan** dengan `Esc`, termasuk "Ulangi terus" di dalam "Ulangi terus".
- Jadwal yang **bergeser** makin lama makin jauh pada pengulangan panjang.
- Editor menjadi berat: target tetap di bawah 10 MB RAM privat dengan 10.000 langkah, dan 0% CPU saat diam.
- Langkah yang dibuat editor diam-diam berbeda dari yang dikirim saat diputar.

## Pendekatan yang dipertimbangkan

| Pendekatan | Kelebihan | Kekurangan |
|---|---|---|
| **A. Editor blok visual** (dipilih) | Tidak ada salah sintaks; "Pilih di layar" dan penangkap tombol menyatu dengan langkah; melanjutkan desain Editor Macro yang ada | Menyusun macro panjang lebih lambat daripada mengetik |
| B. Editor teks (skrip) | Paling cepat untuk yang biasa menulis kode; mudah di-copy-paste | Butuh parser, pesan error, dan pewarnaan sintaks; kontrol teks Win32 bawaan tidak bisa mewarnai, RichEdit menambah berat; koordinat diketik manual |
| C. Blok + tampilan teks | Dapat keduanya | Pekerjaan paling banyak |

Pemilik proyek memilih **A**, dengan model yang disiapkan supaya C bisa ditambah nanti. Alasannya: Precisio harus mudah dipakai orang yang tidak menulis kode, dan salah sintaks pada macro yang menggerakkan mouse dan keyboard lebih berisiko daripada salah pilih di menu.

Untuk perilaku tahan tombol, pemilik proyek memilih **"Tahan selama durasi" dan blok "Tahan sambil" sekaligus**, ditambah Tahan/Lepas terpisah.

## Model langkah (Precisio.Core)

Macro adalah daftar langkah. Langkah **blok** punya daftar anak; langkah lain adalah **aksi**.

### Aksi

| Langkah | Isi | Tampil di daftar |
|---|---|---|
| Wait | durasi | `Wait 1 dtk` |
| Klik mouse | tombol (kiri, kanan, tengah, X1, X2); aksi (sekali, ganda); posisi | `Klik kiri di (412, 318)` |
| Tombol mouse turun/naik | tombol; turun atau naik; posisi | `Tahan klik kiri di (412, 318)` / `Lepas klik kiri` |
| Scroll | arah (atas, bawah, kiri, kanan); jumlah tik (1 tik = 120); posisi | `Scroll ke bawah 3 tik di (640, 400)` |
| Gerak kursor | posisi tetap | `Gerak ke (412, 318)` |
| Tombol keyboard | satu tombol atau kombinasi; aksi tekan, tahan, lepas | `Tekan Ctrl+S` / `Tahan Shift` / `Lepas Shift` |
| Tahan selama | satu tombol, kombinasi, atau tombol mouse; durasi; posisi untuk tombol mouse | `Tahan W selama 2 dtk` |
| Ketik teks | teks (dikirim sebagai karakter Unicode) | `Ketik "Budi Santoso"` |

**Posisi** adalah koordinat tetap (piksel fisik, virtual screen) atau "posisi kursor saat itu". Scroll dan klik mendukung keduanya; "Gerak kursor" selalu koordinat tetap.

### Blok

| Blok | Isi | Tampil di daftar |
|---|---|---|
| Ulangi | jumlah 1–1.000.000, atau terus | `Ulangi 5 kali` … `akhir ulangi` |
| Tahan sambil | satu tombol, kombinasi, atau tombol mouse; posisi untuk tombol mouse | `Tahan Shift sambil` … `lepas Shift` |

Blok boleh kosong saat disusun, tapi macro dengan blok kosong mendapat peringatan. Kedalaman blok maksimal 8 (*usulan Claude, bisa dikoreksi: indentasi di jendela 760 px tetap terbaca*).

### Waktu

- Semua durasi disimpan sebagai **bilangan bulat mikrodetik**, minimum 0 untuk Wait, minimum 1 ms untuk "Tahan selama".
- Hanya **Wait** dan **Tahan selama** yang memakan waktu. Aksi lain dijalankan pada saat yang sama dengan akhir langkah sebelumnya, berurutan.
- Pengulangan menghitung ulang anak-anaknya. "Ulangi 3 kali" berisi Wait 1 dtk memakan 3 dtk.

### Rekaman memakai model yang sama

Hasil rekaman disimpan sebagai aksi tingkat rendah apa adanya, sesuai CLAUDE.md:
- gerak kursor;
- tombol mouse turun/naik dengan posisinya;
- scroll;
- tombol keyboard tahan/lepas.

Di antara dua event dengan jarak waktu lebih dari 0, disisipkan langkah **Wait** berisi selisihnya. Rekaman **tidak** digabung otomatis menjadi "Klik", "Tekan", atau "Ketik teks".

## Pemutar (Precisio.Core)

### Jadwal absolut

Pemutar berjalan di atas **waktu virtual** `T` (mikrodetik, `long`), mulai 0.
- Setiap Wait dan Tahan selama menambah `T` dengan durasinya.
- Setiap aksi dijalankan pada `mulai + T / kecepatan`, dihitung dengan `double` atau tick, tidak pernah dari selisih langkah sebelumnya.
- Pengulangan meneruskan `T` antar putaran, jadi putaran ke-10.000 tidak bergeser. Ini memperluas aturan "jadwal absolut" di CLAUDE.md ke blok.
- Kecepatan (0.25x–100x, dari tab Macro) berlaku untuk **semua** durasi, termasuk Tahan selama (*usulan Claude, bisa dikoreksi: "putar 2x" berarti seluruh macro dua kali lebih cepat*).

**Bila terlambat** (komputer tersendat): aksi yang lewat jadwalnya dijalankan segera, berurutan, tanpa ada yang dibuang. Kalau keterlambatan melebihi 50 ms, titik `mulai` digeser maju sebesar keterlambatan itu, supaya jarak antar langkah sesudahnya tetap sama dan tidak terjadi ledakan klik untuk mengejar (*usulan Claude, bisa dikoreksi*).

### Urutan tombol

- **Kombinasi:** tombol ditekan sesuai urutan yang tersimpan (pengubah dulu: Ctrl, Shift, Alt, Win, lalu tombol utama), lalu dilepas dalam urutan terbalik. Satu kombinasi dikirim dalam satu panggilan `SendInput`.
- **Klik dan scroll dengan koordinat:** gerak dan klik dikirim bersama, sesuai aturan CLAUDE.md.

### Tombol yang tertahan

Pemutar mencatat semua tombol keyboard dan mouse yang sedang ditahan, baik dari Tahan, Tahan selama, maupun Tahan sambil.
- **Tahan sambil** melepas tombolnya setelah isi blok selesai, **juga** saat isi blok dihentikan.
- Di akhir setiap putaran macro, semua tombol yang masih tertahan dilepas, supaya putaran berikutnya berjalan sama (23 Desember 2026).
- Saat playback berhenti karena apa pun (selesai, tombol Berhenti, `Esc`, error), semua tombol yang masih tertahan dilepas dalam urutan terbalik.

### Peringatan sebelum diputar

Editor dan tab Macro menampilkan peringatan (bukan larangan) bila:
- macro berakhir dengan tombol masih ditahan lewat Tahan tanpa Lepas;
- ada blok kosong;
- ada "Ulangi terus" yang bukan langkah terakhir di tingkatnya, karena langkah sesudahnya tidak akan pernah jalan.

Catatan untuk pemeriksaan "masih ditahan": urutan Tahan/Lepas di dalam satu blok bersifat idempoten. Menjalankan isi "Ulangi" satu kali memberi himpunan tombol tertahan yang sama dengan menjalankannya N kali. Jadi cukup menelusuri pohon sekali, tanpa membuka pengulangan.

### Satu hal berjalan pada satu waktu

Auto clicker dan playback macro tidak berjalan bersamaan. Tombol Mulai/Putar yang lain dinonaktifkan selama salah satu berjalan (*usulan Claude, bisa dikoreksi*).

## Hotkey Precisio di dalam macro

Pengguna boleh menyusun langkah yang menekan `F6`, `F8`, `F9`, atau `Esc`. Tombol itu dipilih dari daftar, karena kolom penangkap tidak bisa menangkapnya.

Masalahnya: `RegisterHotKey` juga terpicu oleh input sintetis, jadi macro yang menekan `Esc` akan menghentikan dirinya sendiri. Karena itu:
- hotkey global harus mengabaikan event yang dikirim Precisio sendiri (bertanda `InputTag` di `dwExtraInfo`);
- caranya: hotkey dibaca lewat hook `WH_KEYBOARD_LL` yang memeriksa tanda itu, menggantikan `RegisterHotKey`.
- perilaku terhadap aplikasi lain tetap sama seperti `RegisterHotKey` sekarang: `F6`, `F8`, `F9` dari keyboard fisik ditelan (tidak sampai ke aplikasi lain) selama hotkey itu aktif, sedangkan `Esc` hanya ditelan saat auto clicker atau macro sedang berjalan. Di luar itu `Esc` diteruskan seperti biasa.

**Wajib:** `Esc` dari keyboard fisik tetap menghentikan semuanya walau macro sedang menekan tombol lain. Tes ini masuk daftar verifikasi.

## Format file `.precisio`

JSON versi 1. Format ini belum pernah dirilis, jadi tidak ada migrasi. Serialisasi memakai source generator `System.Text.Json` (Native AOT) dengan field `type` sebagai pembeda jenis langkah.

```json
{
  "version": 1,
  "steps": [
    { "type": "wait", "durationUs": 1000000 },
    { "type": "repeat", "count": 5, "steps": [
      { "type": "key", "action": "press", "keys": ["F"] },
      { "type": "holdFor", "keys": ["W"], "durationUs": 2000000 }
    ]},
    { "type": "holdWhile", "keys": ["Shift"], "steps": [
      { "type": "click", "button": "left", "count": 1, "at": { "x": 412, "y": 318 } }
    ]}
  ]
}
```

- `"count": null` pada repeat berarti terus.
- `at` tidak ada berarti posisi kursor saat itu.
- Nama tombol keyboard disimpan sebagai nama stabil (`"F"`, `"Shift"`, `"Enter"`, `"NumPad5"`), bukan angka VK mentah, supaya file terbaca dan siap untuk tampilan teks. Pemetaan nama ke VK dan scan code (termasuk flag tombol extended) ada di Core dan dites.
- File dengan `version` lebih tinggi dari yang dikenal ditolak dengan pesan jelas, tidak dibuka sebagian.

## Editor (Precisio.App)

> Catatan: cara membuka editor (jendela terpisah, 760 × 612) dan letak panelnya sudah diganti oleh `2026-12-24-editor-in-main-window-design.md`: editor sekarang halaman di dalam jendela utama, dan kembali ke tab Macro tidak lagi bertanya. Model macro, format file, dan aturan langkah di dokumen ini tetap berlaku.

Jendela terpisah, dibuka dari tab Macro lewat "Edit langkah…" atau "Baru". Ukuran awal 760 × 612 dan bisa diperbesar. Tata letak mengikuti desain `docs/design/Precisio-UI.figcraft`: layar "Editor Macro / Blok", "Menu Tambah langkah (blok)", dan "Inspector / Ulangi". Layar "Editor Macro / Klik" memakai model lama (jeda per langkah) dan tidak berlaku lagi.

```
┌ Editor Macro · isi-formulir.precisio • belum disimpan ──────────────────┐
│ [+ Tambah langkah] [Rekam di sini F8]         [Uji putar F9] [Simpan ^S] │
├──────────────────────────────────┬──────────────────────────────────────┤
│ Langkah          9 langkah · 13 dtk │ LANGKAH 3                         │
│  1  ⏱ Wait 1 dtk                 │ Tahan selama                         │
│  2  ↻ Ulangi 5 kali              │                                      │
│  3  │  ⌨ Tekan F                 │ Tombol atau kombinasi                │
│  4  │  ⏱ Wait 200 ms             │ [ W                 Menunggu tombol…]│
│  5  │  ⌨ Tahan W selama 2 dtk ◀  │ Durasi            [ 2000        ms ] │
│     └ akhir ulangi               │                                      │
│  6  ⇧ Tahan Shift sambil         │                                      │
│  7  │  🖱 Klik kiri di (412, 318) │                                      │
│     └ lepas Shift                │ [Duplikat ^D]      Hapus langkah Del │
└──────────────────────────────────┴──────────────────────────────────────┘
```

### Daftar langkah
- Digambar sendiri dan **virtual**: hanya baris yang terlihat yang digambar, supaya 10.000 langkah tetap ringan.
- Isi blok menjorok dengan garis vertikal. Blok ditutup baris penutup ("akhir ulangi", "lepas Shift") yang bisa dipilih tapi tidak punya pengaturan sendiri.
- Blok bisa dilipat. Gerak kursor berturut-turut dari rekaman ditampilkan sebagai satu baris lipatan ("Gerak kursor ×120 · 1,4 dtk"). Ini **hanya tampilan**; file tetap menyimpan setiap gerakan (*usulan Claude, bisa dikoreksi*).
- Header menampilkan jumlah langkah dan total durasi untuk kecepatan 1x. Ada "terus" bila macro mengandung "Ulangi terus".
- Selama Uji putar, baris yang sedang berjalan disorot. Pembaruan dibatasi beberapa kali per detik, seperti status auto clicker.

### Menyusun
- **Tambah langkah (`Ins`, pintasan ini tidak ditulis di tombolnya):** menu berisi semua jenis langkah, termasuk Wait, Tahan selama, Ulangi, dan Tahan sambil. Langkah baru disisipkan setelah langkah terpilih, di tingkat yang sama. Kalau yang terpilih adalah judul blok, langkah masuk sebagai anak pertamanya.
- **Bungkus (`Ctrl+G`):** pilih satu atau beberapa langkah berurutan, lalu bungkus dengan Ulangi atau Tahan sambil. **Buka bungkus** mengeluarkan isinya lagi.
- **Pilih banyak:** `Shift+klik` / `Shift+↑↓` untuk langkah berurutan di tingkat yang sama.
- **Pindah:** `Alt+↑/↓` atau seret pegangan baris. Memindah melewati batas blok berarti masuk atau keluar dari blok.
- **Duplikat (`Ctrl+D`)** dan **hapus (`Del`)** bekerja pada pilihan. Menghapus judul blok menghapus seluruh isinya.
- **Urungkan dan ulangi:** `Ctrl+Z` / `Ctrl+Y` untuk semua perubahan susunan dan pengaturan (*usulan Claude, bisa dikoreksi: tanpa ini, satu salah hapus blok besar tidak bisa diperbaiki*).
- **Rekam di sini (`F8`)** menyisipkan hasil rekaman setelah langkah terpilih.
- **Uji putar (`F9`)** memutar seluruh macro dengan kecepatan dari tab Macro.
- **Simpan (`Ctrl+S`).** Menutup editor dengan perubahan belum tersimpan menanyakan dulu.

### Panel pengaturan
Berganti mengikuti jenis langkah. Semua kolom memakai validasi gaya auto clicker: bingkai merah dan pesan dari `.resx`.
- **Durasi:** angka plus satuan (ms, dtk, mnt).
- **Penangkap tombol:** menangkap kombinasi saat kolom fokus (`WM_KEYDOWN`, `WM_SYSKEYDOWN`). Ada daftar pilihan untuk tombol yang tidak bisa ditangkap (`F6`, `F8`, `F9`, `Esc`) dan tombol yang jarang ada di keyboard.
- **Posisi:** koordinat tetap atau kursor saat itu, dengan "Pilih di layar" memakai `LocationPicker` yang sudah ada.

## Tab Macro

Mengikuti desain "Macro / Siap", ditambah tombol **Baru**:
- Baris file: nama file, jumlah langkah, dan durasi. Tombol Baru, Buka…, Simpan, Edit langkah….
- Kecepatan 0.25x–100x.
- Pengulangan seluruh macro: N kali, terus, atau selama durasi. Ini tetap ada di samping blok Ulangi: yang ini untuk satu sesi putar, blok Ulangi adalah bagian dari macro.
- Rekam (`F8`), Putar (`F9`), status "Putaran 1 dari 3", dan petunjuk berhenti darurat.
- Peringatan dari "Peringatan sebelum diputar" tampil di atas tombol Putar.

## Persiapan tampilan teks (nanti)

Model dan nama tombol dipilih supaya setiap macro bisa dicetak sebagai teks dan dibaca kembali tanpa kehilangan isi:

```
wait 1s
repeat 5 {
  press F
  hold W 2s
}
```

Fitur ini tidak dibuat sekarang, tapi Core tidak boleh menyimpan apa pun yang tidak bisa diwakili dalam bentuk teks seperti itu.

## Perubahan CLAUDE.md

- "Setiap langkah punya jeda sebelum langkah… Tidak ada langkah 'tunggu' terpisah" diganti dengan langkah Wait, ditambah daftar langkah dan blok baru.
- "Jeda disimpan sebagai bilangan bulat mikrodetik per langkah": menjadi durasi Wait dan Tahan selama. Jadwal absolut dihitung dari waktu virtual yang terus bertambah melewati pengulangan.
- "Pintasan editor": ditambah `Ctrl+G`, `Alt+↑/↓`, `Ctrl+Z` / `Ctrl+Y`.
- "Hotkey global: `RegisterHotKey`": diganti dengan hook keyboard yang mengabaikan input bertanda Precisio.

## Urutan pengerjaan

1. **Core — model dan validasi:** langkah, blok, nama tombol, ringkasan baris, peringatan. Ditulis TDD.
2. **Core — pemutar:** waktu virtual, kecepatan, pengulangan, tombol tertahan, pergeseran saat terlambat. Dites dengan `IClock` palsu dan `IInputSimulator` palsu.
3. **Core — format file:** serialisasi versi 1 dan tes bolak-balik.
4. **Win32:** `IInputSimulator` diperluas untuk tombol keyboard turun/naik, mouse turun/naik, scroll, dan teks Unicode. Hook hotkey yang mengabaikan input sendiri.
5. **App — tab Macro:** Baru, Buka, Simpan, Putar, Berhenti.
6. **App — jendela editor.**
7. **Recorder dan Rekam di sini.**

Recorder sengaja di akhir: pemilik proyek paling butuh menyusun manual, dan semua bagian sebelumnya bisa dites tanpa recorder.

## Verifikasi

- Semua aturan pemutar punya unit test dengan jam palsu, terutama:
  - "Ulangi 10.000 kali { Tekan F; Wait 1 ms }" → tekan ke-i tepat di `i × 1 ms`;
  - kecepatan 2x dan 0,25x;
  - terlambat 200 ms → tidak ada aksi yang hilang, dan jarak sesudahnya kembali normal;
  - dibatalkan di tengah "Tahan sambil" dan di tengah "Tahan selama" → semua tombol dilepas.
- Tes bolak-balik file untuk setiap jenis langkah.
- **Uji manual di aplikasi:**
  - "Tahan W selama 2 dtk" di Notepad menghasilkan deret huruf W berulang;
  - "Tahan Shift sambil: Tekan A" menghasilkan "A" besar;
  - macro yang menekan `Esc` tidak menghentikan dirinya sendiri;
  - `Esc` fisik menghentikan "Ulangi terus" dan tidak ada tombol yang tertinggal.
- Ukur RAM privat dan CPU dengan macro 10.000 langkah: target di bawah 10 MB, dan 0% saat diam.

## Diserahkan ke builder

Tata letak piksel panel kanan untuk tiap jenis langkah, ikon baris, teks `.resx`, struktur kelas, dan cara menggambar daftar virtual. Semuanya mengikuti token dan komponen yang sudah ada.
