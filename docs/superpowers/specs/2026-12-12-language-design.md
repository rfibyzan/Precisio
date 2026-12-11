# 7.5 Bahasa Inggris: desain

Tahap terakhir "Tray dan settings". Precisio sampai sekarang hanya berbahasa Indonesia. Tahap ini menambah bahasa
Inggris, pilihan bahasa di Pengaturan, dan format angka yang mengikuti bahasa.

## Keputusan pemilik

- Ganti bahasa **langsung berlaku tanpa restart** (pilihan A), sesuai CLAUDE.md: "Perubahan langsung berlaku tanpa
  restart."
- "Kerjakan dengan pilihan kamu": keputusan di bawah yang tidak ditulis sebagai keputusan pemilik adalah pilihan
  pembuat.

## Tujuan

- Semua teks UI tersedia dalam bahasa Indonesia dan Inggris: jendela utama, editor, Pengaturan, title bar, tray,
  menu, pesan, overlay "Pilih di layar", dan dialog file.
- Pengaturan › Tampilan › Bahasa: Ikuti Windows (default), Bahasa Indonesia, English.
- Angka dan durasi mengikuti bahasa: "1.284 klik", "2,2 dtk" vs "1,284 clicks", "2.2 s".
- Teks Inggris memakai bentuk tunggal dan jamak: "1 click", "2 clicks".

## Bukan tujuan

- Bahasa ketiga. Strukturnya memungkinkan, tapi tidak ada pilihan atau terjemahannya.
- Mengikuti perubahan bahasa Windows saat Precisio berjalan. Bahasa tampilan Windows baru berlaku setelah sign out,
  jadi "Ikuti Windows" dibaca saat Precisio mulai dan saat Simpan di Pengaturan.
- Pesan teknis dari Core (alasan file macro tidak valid, misalnya `Unknown step type "x".`) tetap bahasa Inggris di
  kedua bahasa, seperti sekarang.
- Nama tombol keyboard (`Ctrl`, `NumPad5`) dan teks kecepatan (`0.25x`) sama di kedua bahasa, seperti sekarang.

## Anti-tujuan

- `.exe` bertambah lebih dari beberapa puluh KB, atau tidak lagi satu file.
- Ganti bahasa yang menghapus isian, riwayat urungkan editor, pilihan langkah, atau rekaman yang sedang berjalan.
- Teks yang tertinggal di bahasa lama setelah ganti bahasa (label tombol, nama untuk pembaca layar, tooltip tray).

## Pendekatan

1. **Teks diganti di tempat** (dipilih). Setiap kontrol menyimpan sumber teksnya (`Func<string>`), bukan teks jadi.
   Ganti bahasa = setel budaya `Strings`, lalu setiap jendela yang terbuka menyetel ulang teks kontrolnya, menata
   ulang, dan menggambar ulang. Teks yang digambar saat paint sudah membaca `Strings` setiap kali.
2. Precisio membuka ulang dirinya. Lebih sedikit kode, tapi riwayat urungkan editor hilang dan jendela berkedip.
   Ditolak pemilik (pilihan B).
3. Berlaku saat dibuka berikutnya. Paling kecil, tapi melanggar CLAUDE.md. Ditolak pemilik (pilihan C).

Di dalam pendekatan 1, alternatifnya adalah satu method `ApplyTexts()` per jendela yang menulis semua label. Ini
ditolak karena setiap label akan ditulis dua kali (saat membuat dan saat menyetel ulang), dan label yang lupa
ditambahkan ke `ApplyTexts` baru ketahuan saat ganti bahasa. Dengan sumber teks di tempat kontrol dibuat, label hanya
ditulis sekali.

## Desain

### Memilih bahasa (Core, dites)

- `LanguageChoice { System, Indonesian, English }` di `AppSettings.Language`, default `System`. Di `settings.json`
  sebagai `"language": "system" | "id" | "en"`; nilai yang tidak dikenal memberi `System`.
- `AppLanguage { Indonesian, English }` dan `Languages.Resolve(LanguageChoice, IEnumerable<string> windowsLanguages)`.
  Untuk `System`, daftar bahasa tampilan pilihan pengguna Windows (`GetUserPreferredUILanguages`, urut prioritas)
  dibaca dari depan: tag pertama yang subtag utamanya `id` (atau `in`, kode lama) memberi Indonesia, `en` memberi
  English. Bila tidak ada keduanya, English. Alasan: bahasa Windows yang bukan Indonesia atau Inggris lebih mungkin
  dibaca dalam bahasa Inggris.

### Teks (App)

- `Resources/Strings.en.resx` dengan kunci yang sama persis dengan `Strings.resx`. Kunci baru selalu masuk ke keduanya.
  Tes di `Precisio.Core.Tests` (`ResourceFilesTests`) membaca kedua file dari repo dan memeriksa: kunci sama, nilai
  tidak kosong, dan placeholder `{0}`, `{1}` sama per kunci. Tes ini ada di Core.Tests karena hanya proyek itu yang
  punya tes; ia membaca file, bukan kode App.
- Istilah Inggris mengikuti layar "(EN)" di `docs/design/Precisio-UI.figcraft`.
- Bentuk tunggal: kunci jamak yang berisi hitungan mendapat pasangan berakhiran `One` (`ClickCount`/`ClickCountOne`).
  Di bahasa Indonesia keduanya sama. `Plural.Pick(count, one, other)` (Core, dites) memilih `one` bila count = 1.
- Pemisah desimal dan ribuan sudah datang dari `Strings` (`DecimalSeparator`, `GroupSeparator`) dan dipakai
  `DurationUnits`, `StepText.Group`, dan kolom durasi di editor. Satu tempat yang masih menulis titik
  (`MainWindow.GroupThousands`) dialihkan ke `StepText.Group`. Kolom durasi di editor menerima titik desimal di bahasa
  Inggris; file `.precisio` menyimpan mikrodetik, jadi tidak terpengaruh.

### Mekanisme budaya

- `InvariantGlobalization` tetap. `PredefinedCulturesOnly=false` di csproj supaya `CultureInfo("en")` bisa dibuat
  (datanya invariant, yang dibutuhkan hanya namanya untuk mencari resource). Format angka tidak memakai `CultureInfo`.
- `Ui/Localization`: `Language` (yang berlaku), `Apply(LanguageChoice)`. Indonesia memakai `CultureInfo.InvariantCulture`
  (langsung ke resource utama), English memakai `CultureInfo("en")`. Cache yang memegang teks (`StepText.Units`)
  dikosongkan di sini.
- Native AOT memasukkan satelit `en/Precisio.App.resources.dll` ke dalam `.exe` (`IlcSatelliteAssembly`). Ukuran
  diukur dan dicatat.
- Bahasa disetel di `Program.Main` sebelum teks apa pun dipakai, dari `settings.json`.

### Menyetel ulang teks

- `OwnerButton.Label` (`Func<string>?`) dan `OwnerButton.AccessibleName` (`Func<string>?`, untuk tombol yang nama
  pembaca layarnya berbeda dari labelnya, misalnya segmen editor "Arah: Atas"). `Relabel()` menulis `Text` dan
  window text dari keduanya. Select yang isinya pilihan saat ini memakai sumber teks yang membaca pilihan itu.
- `TextField.Name`, `Suffix`, `Prefix` dibaca dari sumber teks. Label STATIC tersembunyi milik kolom editor (nama
  untuk pembaca layar) disimpan dan ditulis ulang.
- Pesan banner jendela utama (`Message`) menyimpan sumber teks, jadi pesan yang tampil ikut berganti.
- `TitleBar.Relabel()` menulis ulang nama tombolnya. `KeyCaptureField` dan `StepListView` membaca labelnya dari
  `Strings` saat dibutuhkan.
- `MainWindow.ApplyLanguage()`: relabel tombol, judul, peringatan macro, tray, tata ulang, gambar ulang, lalu
  `EditorWindow.Current?.ApplyLanguage()` (relabel, judul, isi panel dari form yang dibaca ulang dengan pemisah
  desimal baru, tata ulang, gambar ulang). Pengaturan sudah tertutup saat Simpan, jadi tidak perlu.
- Ganti bahasa hanya terjadi lewat Simpan di Pengaturan, dan selama Pengaturan terbuka tidak ada yang berjalan.

### Pengaturan

- Di Tampilan, di bawah Tema: label "Bahasa" dan satu select (seperti desain "Settings (EN)") dengan pilihan
  "Ikuti Windows (English)" (bahasa hasil Windows dalam kurung), "Bahasa Indonesia", "English". Nama bahasa ditulis
  dalam bahasanya sendiri, sama di kedua file resource. Pilihan pembuat: "Bahasa Indonesia", bukan "Indonesia" seperti
  di CLAUDE.md, karena "Indonesia" adalah nama negaranya; CLAUDE.md disesuaikan.
- Kembalikan default mengembalikan Ikuti Windows. `SettingsChoice` mendapat `Language`.

### Judul baris langkah dalam bahasa Inggris

Bahasa Inggris menaruh nama tombol mouse di depan ("Left click"), sedangkan nama itu juga dipakai di tengah kalimat
("Hold left click", "release left click"). Nama tombol ditulis huruf kecil, dan `StepText.Capitalize` membesarkan huruf
pertama judul baris dan teks bantuan yang diawali nama itu. Judul Indonesia sudah diawali huruf besar, jadi tidak
berubah.

## Hasil ukur

- `.exe` AOT: 4.030.976 → 4.084.224 byte (+53 KB): 17 KB teks Inggris, sekitar 12 KB sumber teks (lambda) per
  kontrol, sisanya kode budaya dan resource serta tabel. Versi pertama +92 KB: `Select` LINQ atas `LanguageChoice` di
  Pengaturan menambah sekitar 30 KB kode generik dan diganti array biasa; `string.Split` (2 KB) diganti loop.
- RAM privat idle dalam bahasa Inggris: 8,5 MB (sama dengan 7.4), CPU 0.

## Yang diserahkan ke pembuat

- Terjemahan tiap kunci, dengan istilah dari desain "(EN)".
- Kunci mana yang mendapat pasangan `One`: setiap teks yang menampilkan hitungan yang bisa bernilai 1.

## Verifikasi

- Tes Core: `Languages.Resolve`, `Plural.Pick`, `settings.json` (`language`), `ResourceFilesTests`.
- Uji di desktop tersembunyi: mulai dengan bahasa Inggris, lalu ganti ke Indonesia dan kembali lewat Pengaturan
  dengan editor terbuka. Baca window text semua anak jendela (nama untuk pembaca layar) di setiap langkah: tidak ada
  teks bahasa lama yang tersisa. Riwayat urungkan dan pilihan langkah editor tetap.
- Publish AOT bersih, ukuran `.exe` dicatat, RAM idle tetap di bawah 10 MB.
