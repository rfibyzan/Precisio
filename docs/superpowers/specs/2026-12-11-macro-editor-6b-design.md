# Desain: editor macro 6b, pengaturan tiap langkah

Status: disetujui pemilik proyek (2026-12-11).

> Catatan: letak dan ukuran panel di sini (panel kanan, jendela minimum 760 × 612) sudah diganti oleh `2026-12-24-editor-in-main-window-design.md`: panel sekarang di bawah daftar, paling banyak dua baris isian. Cara menerapkan perubahan, membaca isian, dan menangkap tombol tetap.

Melanjutkan `docs/superpowers/specs/2026-12-09-macro-block-editor-design.md` (bagian "Panel pengaturan"). Spec induk tetap berlaku. Dokumen ini hanya menetapkan isi panel kanan editor dan perintah Core yang dibutuhkannya.

## Maksud

Di 6a, setiap langkah baru punya nilai bawaan yang tetap. Contohnya Tombol keyboard selalu "Tekan A" dan Wait selalu 1 dtk, dan pengguna tidak bisa mengubahnya. Akibatnya macro yang berguna belum bisa disusun di editor.

6b membuat setiap langkah bisa diubah isinya lewat panel pengaturan di kanan. Ini juga syarat untuk recorder (bagian 3): hasil rekaman berupa langkah dasar (gerak, tombol turun/naik, scroll, Wait) yang sering perlu dirapikan, misalnya memendekkan Wait atau menggeser posisi klik.

## Sasaran

- Setiap jenis langkah dan blok punya panel pengaturan sendiri, sesuai tabel "Panel per jenis langkah".
- Perubahan langsung berlaku. Tidak ada tombol Terapkan.
- Setiap perubahan yang berlaku menjadi satu langkah urungkan (`Ctrl+Z` / `Ctrl+Y`), seperti Tambah atau Hapus.
- Penangkap tombol bisa merekam satu tombol atau kombinasi. Tombol yang tidak bisa ditangkap dipilih dari daftar.
- "Pilih di layar" untuk posisi tetap memakai `LocationPicker` yang sudah ada.
- Kolom isian yang salah diberi bingkai merah dan pesan, dengan gaya validasi auto clicker.
- Logika parsing, validasi, dan penyusunan langkah dari isian ada di Core dan dites.
- Semua kontrol bisa dipakai dengan keyboard (Tab, Enter, panah) dan terbaca pembaca layar (nama kontrol = labelnya).

## Bukan sasaran (6b)

- Mengganti jenis langkah, misalnya Klik menjadi Scroll. Caranya tetap: hapus, lalu tambah.
- Mengubah banyak langkah sekaligus. Pilih banyak baru ada di 6c.
- Bungkus / Buka bungkus, lipat, seret, Uji putar. Semuanya 6c. Tombol "Bungkus…" dan "Buka bungkus" di desain inspector belum dibuat.
- Pengaturan untuk baris penutup blok ("akhir ulangi", "lepas Shift"). Baris itu tetap hanya punya Duplikat dan Hapus.
- Bahasa Inggris. Kunci baru masuk `Strings.resx` saja, karena `Strings.en.resx` baru dibuat di 7.5. Lihat "Kendala".

## Anti-sasaran (gagal walau "berfungsi")

- Berpindah langkah dengan ↑/↓ di daftar panjang membuat panel berkedip atau terasa lambat.
- Fokus keyboard hilang atau melompat ke tempat aneh setelah panel berganti jenis.
- Mengetik di kolom membuat satu langkah urungkan per huruf.
- Nilai yang salah ketik diam-diam diganti atau dibuang tanpa pesan.
- Hasil rekaman kehilangan presisi hanya karena langkahnya dipilih, tanpa diubah. Contohnya Wait 16.700 µs yang menjadi 17 ms.
- Penangkap tombol "menelan" Tab, sehingga pengguna keyboard terjebak di kolom itu.

## Kendala

- Win32 + Native AOT, tanpa framework UI baru (CLAUDE.md "Stack"). Kontrol yang dipakai: `BUTTON` owner-draw dan `EDIT`.
- RAM idle tetap di bawah 10 MB, dan CPU 0% saat diam.
- String hanya dari `Resources/Strings.resx`. Aturan "kunci baru wajib di kedua file" ditangguhkan sampai 7.5, karena `Strings.en.resx` belum ada. Kunci 6b ditambahkan ke file Inggris saat 7.5 dibuat.
- Logika di Core dan dites dengan xUnit. App tidak punya proyek tes.
- `TreatWarningsAsErrors`. Publish AOT tetap bersih dari `IL2xxx` dan `IL3xxx`.
- Batas model yang sudah ada:
  - Wait 0 sampai 1 hari.
  - Tahan selama 1 ms sampai 1 hari.
  - Scroll 1–100 tik.
  - Ulangi 1–1.000.000 atau terus.
  - Ketik teks 1–10.000 karakter.
  - Kombinasi tombol maksimal 5 (`KeyChord.MaxKeys`).
  - Klik sekali atau ganda.
  - Tombol mouse kiri, kanan, tengah, X1, X2.

## Pendekatan yang dipertimbangkan

| Pendekatan | Kelebihan | Kekurangan |
|---|---|---|
| **A. Kontrol dibuat sekali, ditampilkan atau disembunyikan per jenis** (dipilih pemilik proyek) | Tidak berkedip saat ↑/↓, urutan Tab tetap, pola sama dengan tab Auto Clicker/Macro di jendela utama | Sekitar 40 kontrol tersembunyi, dengan biaya RAM kecil |
| B. Kontrol dibuat ulang tiap kali pilihan berubah | Kode per jenis lebih sederhana | Bisa berkedip, dan fokus harus diatur ulang setiap pergantian |
| C. Seluruh panel digambar sendiri dengan satu EDIT yang berpindah | Paling sedikit jendela | Pembaca layar dan navigasi Tab harus dibuat dari nol |

Pemilik proyek memilih **A**. Penangkap tombol dibuat sebagai komponen sendiri (`KeyCaptureField`) supaya bisa dipakai lagi untuk kolom hotkey di jendela Pengaturan (7.3).

## Panel per jenis langkah

Semua panel memakai kepala yang sama dengan 6a: "LANGKAH n" dan nama jenis. Di bawahnya ada kolom-kolom sesuai jenis langkah, lalu garis pemisah dan tombol Duplikat / Hapus. Tata letak mengikuti desain `docs/design/Precisio-UI.figcraft`:
- "Inspector / Ulangi" dan inspector "Tahan selama" di layar "Editor Macro / Blok";
- untuk jenis yang belum digambar, komponen yang sama: Label 12px, Segmented, Select, Input dengan akhiran, dan Help 12px.

| Langkah | Kolom |
|---|---|
| **Wait** | Durasi (angka + satuan) |
| **Klik** (`ClickStep` dan `MouseButtonStep`) | Tombol mouse (Select: kiri, kanan, tengah, X1, X2) · Aksi (Select: klik sekali, klik ganda, tahan, lepas) · Posisi |
| **Scroll** | Arah (Segmented: atas, bawah, kiri, kanan) · Jumlah tik (1–100) · Posisi |
| **Gerak kursor** | X, Y · Pilih di layar |
| **Tombol keyboard** | Penangkap tombol · Aksi (Segmented: tekan, tahan, lepas) |
| **Tahan selama** | Yang ditahan (Segmented: tombol keyboard, tombol mouse) · penangkap tombol *atau* tombol mouse + posisi · Durasi (min 1 ms) |
| **Ketik teks** | Teks (beberapa baris, 1–10.000 karakter) · Help: "Baris baru dikirim sebagai Enter." |
| **Ulangi** | Berapa kali (Segmented: sejumlah, terus sampai dihentikan) · Jumlah putaran (1–1.000.000) · ringkasan "Isi blok n langkah · satu putaran x · total y" |
| **Tahan sambil** | Yang ditahan · penangkap tombol *atau* tombol mouse + posisi |

**Klik dan dua bentuknya di model.** Aksi "klik sekali" dan "klik ganda" menghasilkan `ClickStep`. Aksi "tahan" dan "lepas" menghasilkan `MouseButtonStep` (turun/naik), yaitu bentuk yang dibuat rekaman. Mengganti aksi mengganti jenis record di model, dengan tombol dan posisi yang sama. Pengguna hanya melihat satu panel "Klik".

**Posisi** dipakai Klik, Scroll, dan tombol mouse di Tahan selama / Tahan sambil. Isinya Segmented "Posisi kursor saat itu" / "Koordinat tetap". Saat "Koordinat tetap" dipilih, muncul kolom X, Y dan tombol "Pilih di layar". Mengganti ke "Koordinat tetap" tanpa koordinat sebelumnya langsung memakai posisi kursor sekarang, supaya langkahnya tetap sah. Koordinat adalah piksel fisik virtual screen dan boleh negatif (monitor di kiri atau atas monitor utama). Validasinya sama dengan X/Y auto clicker.

**Mengganti "Yang ditahan"** dari keyboard ke mouse memakai tombol mouse kiri di posisi kursor. Dari mouse ke keyboard memakai `Shift`, sama seperti nilai bawaan saat Tambah. Kalau pengguna langsung kembali ke pilihan semula, isi lama tidak dipulihkan; `Ctrl+Z` yang memulihkannya (*usulan Claude, bisa dikoreksi*).

## Durasi

- Kolom angka plus Select satuan: ms, dtk, mnt. Desimal boleh, dengan pemisah desimal bahasa yang dipakai (koma untuk Indonesia).
- **Pemisah lain ditolak, tidak ditebak** (*keputusan Claude*). Di bahasa Indonesia titik adalah pemisah ribuan ("Ulangi 1.000 kali"), jadi "1.500" bisa berarti 1500 atau 1,5. Isian berisi titik ditolak dengan pesan "Pakai koma untuk desimal, tanpa pemisah ribuan". Kolom durasi tidak pernah menampilkan pemisah ribuan. Kolom bilangan bulat (jumlah putaran, tik, X/Y) hanya menerima angka dan tanda minus untuk X/Y. Di bahasa Inggris (7.5) perannya dibalik: titik untuk desimal, koma ditolak.
- **Satuan yang ditampilkan** (*keputusan Claude*): satuan terbesar yang membuat angkanya bilangan bulat. Kalau tidak ada, dipakai ms dengan hingga 3 angka di belakang koma. Contoh:
  - 2.000.000 µs → "2 dtk"; 120 dtk → "2 mnt"; 90 dtk → "90 dtk";
  - 1,5 dtk → "1500 ms"; 200 ms → "200 ms";
  - 16.700 µs → "16,7 ms"; 16.732 µs → "16,732 ms". Model menyimpan bilangan bulat µs, jadi 3 angka di belakang koma pada ms selalu cukup.

  Dengan aturan ini, presisi rekaman selalu terjaga.
- Kalau isi kolom tidak diubah, langkah tidak diubah, walaupun teksnya dibaca ulang. Hasil parsing yang sama dengan nilai lama juga tidak mencatat langkah urungkan.
- Parsing dibulatkan ke mikrodetik terdekat. Nilai di luar batas atau bukan angka ditolak dengan pesan yang menyebut batasnya, misalnya "Durasi 0 sampai 24 jam" atau "Minimal 1 ms".
- Mengganti satuan mengubah arti angka. "2" ms menjadi "2" dtk, bukan dikonversi. Begitulah biasanya kolom angka + satuan dipakai. Perubahan langsung berlaku bila hasilnya sah (*usulan Claude*).

## Penangkap tombol (`KeyCaptureField`)

Sesuai desain "Field Tombol": kolom setinggi 44 dengan tombol-tombol sebagai "kbd", teks "Menunggu tombol…" selama menangkap, Help, lalu Select "Atau pilih dari daftar…".

- **Menangkap.** Tangkapan dimulai saat kolom diklik, atau saat `Space`/`Enter` ditekan di kolom yang fokus, dan berhenti setelah satu kombinasi diterapkan; tombol berikutnya tidak mengubah isi sampai kolom diklik lagi (perbaikan 12 Desember 2026: sebelumnya kolom terus menangkap selama fokus, sehingga tombol berikutnya mengganti isinya). Pengulangan tombol yang ditahan diabaikan, jadi `Enter` yang memulai tangkapan tidak ikut terekam. Selama menangkap, `WM_KEYDOWN` dan `WM_SYSKEYDOWN` dikumpulkan selama ada tombol yang masih ditekan. Kombinasi diterapkan saat semua tombol dilepas. Urutannya: pengubah dulu (Ctrl, Shift, Alt, Win), lalu tombol lain sesuai urutan tekan, maksimal 5. Jadi `Ctrl` ditahan lalu `S` menghasilkan "Ctrl+S". `Shift` sendirian menghasilkan "Shift".
- **Tidak ditangkap, tetap bekerja seperti biasa:** `Tab` / `Shift+Tab` (pindah fokus) dan `Esc`. `F6`, `F8`, `F9` memang tidak pernah sampai ke kolom, karena ditelan hook hotkey. Keempatnya, ditambah tombol lain yang jarang ada di keyboard (`F13`–`F24`, `Pause`, `PrintScreen`, `Menu`, tombol kiri/kanan khusus seperti `RightCtrl`), dipilih dari daftar.
- **Aturan daftar** (*keputusan Claude*):
  - **Tombol biasa** dari daftar mengganti tombol utama, dan pengubahnya dipertahankan. Isi "Ctrl+A" lalu memilih `F6` menghasilkan "Ctrl+F6".
  - **Tombol pengubah** dari daftar (`Ctrl`, `Shift`, `Alt`, `Win`, termasuk versi kiri/kanan seperti `RightCtrl`) ditambahkan ke kombinasi bila belum ada, dan dilepas dari kombinasi bila sudah ada. Pengubah yang menjadi satu-satunya tombol tidak bisa dilepas.
  - Daftar menandai pengubah yang sedang ada di kombinasi.
  - Contoh:
    - "Win+D": tangkap `D`, lalu pilih `Win`.
    - "Win+Shift+S": tangkap `Shift+S`, lalu pilih `Win`.
    - "Shift+Tab": tangkap `Shift`, lalu pilih `Tab`.
  - Batas 5 tombol tetap berlaku. Pengubah yang membuat kombinasi melebihi batas tidak ditambahkan.
- **Win dan kombinasi sistem.** `Win` dan `Win+…` yang ditekan sungguhan memicu aksinya di Windows, karena kolom tidak bisa mencegahnya. Kalau kolom kehilangan fokus sebelum semua tombol dilepas, misalnya Win+R membuka Run, tangkapan itu dibatalkan dan isi kolom tidak berubah. `Ctrl+Alt+Del` tidak pernah sampai ke aplikasi. Kombinasi `Win` disusun lewat aturan daftar di atas.
- **Pembaca layar.** Nama kontrol mengikuti isinya, misalnya "Tombol atau kombinasi: Ctrl+S".
- Komponen ini tidak tahu soal langkah. Ia memberi `KeyChord` lewat callback, jadi bisa dipakai lagi untuk hotkey di 7.3.

## Kapan perubahan berlaku

- **Select, Segmented, dan tombol daftar:** langsung saat dipilih.
- **Kolom ketik (angka, X/Y, teks):** saat fokus keluar dari kolom, atau saat `Enter` ditekan. Untuk Ketik teks, `Enter` menyisipkan baris baru dan perubahan berlaku saat fokus keluar.
- **"Pilih di layar":** saat titik diklik. `Esc` membatalkan tanpa perubahan.
- **Satu perubahan, satu langkah urungkan.** Urungkan dan ulangi memilih langkah yang berubah, dan panel menampilkan nilainya.
- **Isian salah:** bingkai merah dan pesan di bawah kolom. Langkah tidak berubah. Kalau pengguna pindah ke langkah lain sementara kolom masih salah, isian yang salah dibuang dan panel menampilkan nilai langkah yang baru dipilih. Yang hilang hanya teks yang tidak sah; nilai yang sudah berlaku tidak hilang (*usulan Claude, bisa dikoreksi*).
- Daftar langkah, ringkasan header (jumlah langkah, total durasi), judul jendela ("• belum disimpan"), dan tab Macro diperbarui setelah setiap perubahan, seperti setelah Tambah atau Hapus.

## Pintasan editor saat fokus di panel

Sekarang `TranslateShortcut` menangkap pintasan editor sebelum kontrol yang fokus menerimanya. Di panel, aturannya menjadi seperti ini (*keputusan Claude*).

**Di kolom ketik** (angka, X/Y, teks): `Del`, `Ins`, `Ctrl+Z`, `Ctrl+Y`, `Alt+↑/↓`, panah, dan `Home`/`End` milik kolom. Urungkan di kolom mengurungkan ketikan, lewat EDIT bawaan Windows. Yang tetap jadi pintasan editor:
- `Ctrl+S` menerapkan isian kolom dulu bila sah, lalu menyimpan. Bila isiannya salah, macro disimpan tanpa isian itu dan kolom tetap merah.
- `Ctrl+D` menerapkan isian dulu, lalu menduplikat.

**Di penangkap tombol, selama menangkap:** semua tombol ditangkap, termasuk `Ctrl+S`, `Del`, dan `Ctrl+Z`. Pengecualiannya `Tab`/`Shift+Tab` dan `Esc`, ditambah `F6`/`F8`/`F9`, yang ditelan hook. Saat kolom fokus tapi tidak menangkap, pintasan editor bekerja seperti di tombol biasa.

**Di Select, Segmented, dan tombol:** pintasan editor bekerja seperti sekarang. Pengecualiannya panah, yang milik kontrol pilihan.

Pemisahan ini dibuat di Core (`EditorShortcuts` menerima jenis kontrol yang fokus) dan dites.

## Core

- **`MacroEditor.Replace(MacroStep step)`.** Mengganti langkah di baris terpilih dan mencatatnya sebagai satu entri urungkan.
  - Untuk blok, daftar anaknya dipertahankan: pemanggil mengirim `step with { … }`.
  - Mengembalikan `false` tanpa entri urungkan bila langkahnya sama dengan yang lama, bila yang dipilih baris penutup blok, atau bila tidak ada pilihan.
  - Menolak (`ArgumentException`) bila langkah baru adalah blok dengan anak yang berbeda dari yang lama, karena isi blok diubah lewat daftar, bukan lewat panel.
- **Form langkah**, sejalan dengan `AutoClickerForm` / `MacroPlaybackForm`. Setiap jenis langkah punya record isian (string apa adanya + pilihan enum). Isian bisa dibuat dari langkah (`From(step)`, termasuk format durasi tanpa kehilangan presisi). Isian bisa dibaca kembali menjadi langkah atau daftar galat per kolom (`Read()`).
- **Format dan parsing durasi** dengan satuan dan pemisah desimal yang diberikan pemanggil, sesuai aturan "Durasi" di atas.
- **Penyusun kombinasi** untuk penangkap tombol. Menerima urutan tombol turun dan naik, lalu menghasilkan `KeyChord` saat semua tombol dilepas. Juga berisi aturan "daftar mengganti tombol utama".
- Semua yang di atas dites, termasuk:
  - bolak-balik `From` → `Read` untuk setiap jenis langkah memberi langkah yang sama;
  - urungkan/ulangi `Replace` pada langkah biasa, judul blok berisi anak, dan langkah bertingkat.

## App

- `Editor/Inspector*.cs`: membuat semua kontrol panel sekali, menata dan menampilkan kontrol sesuai jenis langkah terpilih, menulis nilai dari langkah ke kontrol, dan membaca kontrol lewat form Core.
- `Ui/KeyCaptureField.cs`: komponen penangkap tombol.
- `TextField` dan kontrol pilihan dari jendela utama dipakai lagi. Bila perlu, bagian yang sama dipindah ke `Ui/` supaya dipakai kedua jendela, tanpa mengubah tampilan jendela utama.
- `IsDialogMessage` tetap menangani Tab. `Enter` di kolom satu baris sampai sebagai `IDOK`, dan editor menerapkan kolom yang fokus.
- **Panel tidak di-scroll, dan ukuran jendela tidak berubah** (*keputusan Claude*). Setiap panel harus muat di area inspector pada ukuran minimum 760 × 612, yaitu sekitar 480 px di bawah kepala jendela.
  - Supaya muat, kolom yang berpasangan diletakkan berdampingan: tombol mouse | aksi, X | Y | Pilih di layar, dan angka durasi | satuan.
  - Jarak antar kolom boleh turun dari 20 ke 16.
  - Panel terpanjang, "Tahan selama" dengan tombol mouse dan koordinat tetap, kira-kira setinggi 465.
  - Rencana kerja wajib mengukur tinggi setiap panel. Bila ada yang tetap tidak muat, tinggi minimum jendela dinaikkan secukupnya, dan itu dicatat.
  - Panel yang di-scroll ditolak karena butuh jendela anak tersendiri dan logika gulir ke kolom yang fokus, untuk kasus yang bisa dihindari dengan tata letak.

## Verifikasi

- Tes Core untuk semua yang ada di bagian "Core".
- `dotnet build` dengan 0 warning, `dotnet test` lulus, dan publish AOT tanpa `IL2xxx`/`IL3xxx`.
- RAM privat idle dan CPU diukur sebelum dan sesudah. Targetnya tetap di bawah 10 MB dan 0%.
- **Uji manual oleh pemilik proyek.** Selama pemilik memakai layar, Claude tidak menjalankan jendela di depan dan tidak menangkap layar. Yang diuji:
  - ubah setiap jenis langkah dan cek teks barisnya berubah;
  - Wait rekaman berisi 16,7 ms tidak berubah saat dipilih;
  - `Ctrl+S` dan `Shift` tertangkap;
  - `F6` dari daftar, dan "Ctrl+F6" lewat aturan daftar;
  - Tab keluar dari penangkap tombol;
  - Pilih di layar, lalu `Esc`;
  - setiap perubahan bisa di-urungkan satu per satu;
  - isian salah memberi bingkai merah;
  - ↑/↓ di daftar 1.000 langkah tidak berkedip;
  - Narrator membaca label dan isi kolom;
  - tema terang dan gelap.

## Diserahkan ke builder

- Pembagian file App dan nama kelas selain `KeyCaptureField` dan `MacroEditor.Replace`.
- Tata letak piksel untuk jenis yang belum digambar, memakai ukuran komponen desain yang ada.
- Nama dan isi kunci `.resx` baru.
- Cara membagi kode bersama antara `MainWindow` dan editor, selama tampilan jendela utama tidak berubah.
