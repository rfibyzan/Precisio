# Desain: title bar custom

Tanggal: 2026-12-11. Status: disetujui pemilik proyek (2026-12-11).

Bagian 1 dari 5 pekerjaan "tray dan pengaturan" (urutan disepakati 2026-12-11):

1. Title bar custom (dokumen ini).
2. Jendela Pengaturan dasar: `settings.json`, tema, selalu di atas, Kembalikan default/Batal/Simpan.
3. Hotkey yang bisa diatur.
4. Logo `.ico`, ikon tray, minimize ke tray.
5. Bahasa Inggris dan pilihan bahasa.

Bagian 1 dan 2 dirilis bersama, supaya tombol ⚙ tidak pernah tampil tanpa jendela Pengaturan di baliknya.

## Maksud

Jendela Precisio sekarang memakai title bar bawaan Windows. Satu-satunya penyesuaian adalah mode gelap lewat `DWMWA_USE_IMMERSIVE_DARK_MODE`. Desain (`docs/design/Precisio-UI.figcraft`) menaruh logo, nama aplikasi, dan tombol aplikasi (⚙ Pengaturan, Pin selalu di atas) di dalam title bar. Itu tidak bisa dicapai dengan title bar bawaan. Title bar digambar sendiri supaya jendela sama dengan desain, dan tombol ⚙ serta Pin punya tempat yang tetap terlihat.

Syarat utamanya: jendela tetap terasa seperti jendela Windows biasa. Geser, snap, double-click, menu sistem, bayangan, sudut bulat, dan animasi minimize tetap berjalan.

## Sasaran

1. Title bar 40 px (96 DPI) digambar sendiri di jendela utama dan editor macro, sesuai desain dalam mode terang dan gelap.
2. Satu komponen bersama `Ui/TitleBar`, yang nanti juga dipakai jendela Pengaturan (bagian 2).
3. Tombol jendela utama: ⚙ Pengaturan, Pin (selalu di atas), Minimize, Tutup. Tombol editor: Minimize, Tutup.
4. Semua perilaku jendela Windows tetap ada (lihat "Perilaku jendela").
5. Bisa dipakai dengan keyboard dan pembaca layar.

## Bukan sasaran

- Ikon aplikasi `.ico`, ikon taskbar, dan tray (bagian 4). Logo di title bar digambar dengan kode, bukan dari file ikon.
- Minimize ke tray (bagian 4). Untuk sekarang tombol minus melakukan minimize biasa ke taskbar.
- Isi jendela Pengaturan (bagian 2). Dokumen ini hanya menyediakan tombol ⚙ dan titik sambungnya.
- Teks bahasa Inggris (bagian 5).
- Tombol maximize di editor. Desain tidak memilikinya; maximize tetap bisa lewat double-click title bar, snap, dan Win+↑.

## Anti-sasaran (gagal walau secara teknis jalan)

- Jendela yang kehilangan snap, bayangan, sudut bulat Windows 11, animasi minimize, atau menu Alt+Space.
- Title bar yang berkedip saat digeser, di-resize, atau saat tema berubah.
- Tombol ikon tanpa nama yang terbaca pembaca layar, atau tidak bisa dicapai dengan keyboard.
- Editor yang tidak bisa di-resize dari pinggir atas, atau isinya terpotong saat di-maximize.
- RAM idle naik berarti atau `.exe` bertambah karena library baru.

## Batasan

- Win32 murni + Native AOT, CsWin32 tanpa marshaling, tanpa framework atau library baru (CLAUDE.md, "Stack").
- Minimum Windows 10 1809 (`Program.cs` sudah memeriksanya). Harus benar di Windows 10 dan Windows 11.
- Warna dari token `Ui/Palette.cs`, ukuran dari piksel 96 DPI yang diskalakan dengan `Scale.By`, per monitor (`WM_DPICHANGED`).
- Teks UI dari `Strings.resx`. `Strings.en.resx` belum ada; kunci bahasa Inggris dibuat di bagian 5 untuk semua kunci sekaligus.
- Font Segoe UI, bobot 400 dan 600 saja.
- Ukur RAM privat dan CPU idle setelah perubahan ini (CLAUDE.md: "setelah perubahan besar di UI").

## Pendekatan

Tiga cara dipertimbangkan:

| | Cara | Untung | Rugi |
|---|---|---|---|
| **A (dipilih)** | Bingkai Windows tetap (`WS_CAPTION`, plus `WS_THICKFRAME` di editor). `WM_NCCALCSIZE` meluaskan area klien menutupi caption; title bar digambar di area klien; `WM_NCHITTEST` mengembalikan `HTCAPTION` dan kode tepi. | Bayangan, sudut bulat, animasi minimize, snap, Alt+Space, double-click dari Windows. Kode paling sedikit. | Ada kode khusus Windows 10 (garis tepi atas pada jendela resizable). |
| B | `WS_POPUP` tanpa bingkai, bayangan lewat `DwmExtendFrameIntoClientArea`, semua perilaku dibuat sendiri. | Kendali penuh atas piksel. | Animasi minimize hilang; snap, resize, menu sistem dirakit ulang. Lebih banyak kode, terasa kurang "Windows". |
| C | Menggambar di non-klien (`WM_NCPAINT`). | Area klien tidak berubah. | Bentrok dengan DWM: kedip dan caption asli tergambar ulang di Windows 10/11. Dicoret. |

Pemilik proyek memilih **A** (2026-12-11), karena hanya A yang mempertahankan perilaku jendela Windows tanpa merakit ulang.

## Rincian

### Tata letak (dari desain)

Semua ukuran dalam piksel 96 DPI.

- Tinggi title bar 40. Latar `Background`, garis bawah 1 px `Border`.
- Kiri, padding 14: **Brand** = logo 18×18, jarak 8, teks.
  - Jendela utama: "Precisio" (`Strings.AppTitle`), Semibold 14 / tinggi baris 20, warna `Foreground`.
  - Editor: "Editor Macro" (Semibold 14, `Foreground`), lalu nama file dan " • belum disimpan" dalam Regular 12, `MutedForeground`. Teks yang tidak muat dipotong dengan elipsis dari kanan.
- Kanan, padding 6, tegak di tengah: tombol 28×28, sudut 6, jarak 2.
  - Jendela utama: ⚙, Pin, Minimize, Tutup.
  - Editor: Minimize, Tutup.
- **Logo:** kotak 18×18 sudut 5 berisi `Primary`, cincin diameter 9 tebal 1,5 dan titik diameter 2 di tengah, keduanya `PrimaryForeground`. Di mode gelap warnanya otomatis terbalik karena memakai token. Digambar dengan GDI+ anti-alias seperti bentuk lain di `Canvas`.
- **Ikon tombol** (garis 1,5, ujung bulat, warna `MutedForeground`, sesuai desain):
  - ⚙: dua garis slider dengan kenop bulat (komponen `TitleButton/Settings`).
  - Pin: paku pin 8×12.
  - Minimize: garis 10.
  - Tutup: silang 9×9.

### Keadaan tombol

Desain hanya menggambar keadaan diam dan Pin aktif. Sisanya keputusan saya:

| Keadaan | Tampilan |
|---|---|
| Diam | Tanpa latar, ikon `MutedForeground`. |
| Hover | Latar `Secondary`, ikon `Foreground`. |
| Ditekan | Latar `Input`, ikon `Foreground`. `Secondary`, `Muted`, dan (di mode gelap) `Border` bernilai sama, jadi `Input` satu-satunya token yang beda dari hover di kedua mode. Ini pemakaian `Input` sebagai isian, di luar aturan "`Input` hanya untuk tombol outline" yang mengatur garis batas. |
| Pin aktif | Latar `Secondary`, ikon `Foreground` (sesuai desain). |
| Pin aktif + hover | Latar `Input`, supaya klik pada Pin yang di-hover langsung terlihat berubah, tanpa menunggu kursor pergi. |
| Tutup hover/ditekan | Latar `Destructive`, ikon `DestructiveForeground`, mengikuti kebiasaan Windows. |
| Fokus keyboard | Cincin fokus `Ring`, sama dengan tombol lain. |
| Jendela tidak aktif | Teks judul dan ikon memakai `MutedForeground`; logo tetap. |

Hover butuh pelacakan mouse sendiri, karena `BS_OWNERDRAW` tidak memberi tahu hover: subclass tombol (`SetWindowSubclass`) dengan `TrackMouseEvent` untuk `WM_MOUSELEAVE`, atau cara setara yang dipilih pembangun.

### Perilaku tombol

- **⚙ Pengaturan:** membuka jendela Pengaturan (bagian 2). Di jendela utama tombol ini dipasang sebagai titik sambung `OpenSettings()`. Selama bagian 2 belum digabung, tombolnya disembunyikan; tombol itu muncul bersama jendela Pengaturan dalam rilis yang sama.
- **Pin:** sama dengan "Selalu di atas" sekarang (`ToggleAlwaysOnTop`). Item "Selalu di atas" di menu sistem **dihapus**, karena Pin sudah bisa dicapai dengan keyboard dan dua tempat untuk satu pengaturan bisa tidak sinkron. Nama aksesibelnya "Selalu di atas" dengan status tertekan (lihat Aksesibilitas). Di bagian 2 nilainya juga disimpan di `settings.json`.
- **Minimize:** `SW_MINIMIZE` biasa. Di bagian 4 berubah menjadi ke tray bila pengaturannya aktif.
- **Tutup:** mengirim `WM_CLOSE`, jadi alur yang ada tetap berlaku: konfirmasi perubahan editor yang belum disimpan, menghentikan sesi, dan seterusnya.
- Semua tombol tetap aktif saat auto clicker atau macro berjalan. Tutup menghentikan sesi seperti sekarang.

### Perilaku jendela

- Menggeser dari area kosong title bar, termasuk logo dan teks judul (`HTCAPTION`). Tombol tidak ikut, karena tombol adalah jendela anak dan menerima kliknya sendiri.
- Double-click title bar: editor maximize/restore. Jendela utama tidak bisa di-resize, jadi double-click tidak berbuat apa-apa, sama seperti sekarang.
- Klik kanan title bar dan Alt+Space membuka menu sistem Windows.
- Snap (seret ke tepi layar, Win+panah) tetap berjalan.
- Editor bisa di-resize dari keempat sisi dan sudut, termasuk sisi atas. Di area title bar, beberapa piksel teratas (setebal bingkai resize sistem untuk DPI itu) mengembalikan `HTTOP`/`HTTOPLEFT`/`HTTOPRIGHT`.
- Editor yang di-maximize: isi tidak terpotong. Bingkai yang keluar layar saat maximize dikompensasi di `WM_NCCALCSIZE`, dan title bar tetap 40 px dari tepi atas layar.
- Taskbar dan Alt+Tab tetap menampilkan judul jendela. `SetWindowText` tetap dipanggil dengan teks yang sama seperti sekarang; title bar menggambar teksnya sendiri dari sumber yang sama.

### Windows 10 dan Windows 11

- **Windows 11:** DWM menggambar sudut bulat, garis tepi, dan bayangan. `DWMWA_USE_IMMERSIVE_DARK_MODE` tetap dipasang supaya warna tepi ikut tema.
- **Windows 10:** tanpa sudut bulat, dan DWM tidak menggambar garis tepi untuk area yang sudah jadi area klien. Garis tepi 1 px `Border` di keempat sisi digambar sendiri (sesuai desain: bingkai 1 px), hanya di Windows 10. Bayangan harus tetap ada; bila hilang, `DwmExtendFrameIntoClientArea` dengan margin 1 px mengembalikannya. Untuk editor yang resizable, garis putih/abu di tepi atas yang muncul setelah caption dibuang harus ditutup. Teknik yang umum: `DwmExtendFrameIntoClientArea` dengan margin atas kecil, atau menggambar ulang garis itu dengan warna tema.
- Pemeriksaan versi memakai `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)` hanya bila perilakunya memang harus berbeda.

### Aksesibilitas dan keyboard

- Setiap tombol title bar adalah `BUTTON` `BS_OWNERDRAW` dengan teks jendela berisi namanya ("Pengaturan", "Selalu di atas", "Minimize", "Tutup"), supaya pembaca layar membacanya, sama seperti `OwnerButton` sekarang.
- Pin melaporkan status tertekan. `BS_OWNERDRAW` tidak membawa status centang ke UIA, jadi pembangun memilih cara yang benar-benar terbaca: misalnya `SetWindowText` dengan "Selalu di atas: aktif"/"nonaktif", atau properti UIA lewat `IAccessible` bila murah. Pilihan yang diambil diuji dengan Narrator.
- Tooltip berisi nama yang sama untuk semua tombol ikon. Pakai kontrol tooltip Common Controls 6 (sudah ada di manifest), karena ikon slider dan pin tidak jelas tanpa label.
- Tombol title bar masuk urutan Tab dengan `WS_TABSTOP`, berurutan sesuai letaknya: tombol title bar dulu, lalu isi jendela. `IsDialogMessage` sudah menangani Tab.
- Alt+F4 dan menu sistem tetap berjalan.

### Tema dan DPI

- Title bar digambar ulang saat palet berubah (`WM_SETTINGCHANGE` "ImmersiveColorSet", dan nanti pilihan tema di bagian 2) dan saat `WM_DPICHANGED`.
- Ukuran jendela utama dihitung ulang: area klien sekarang menyertakan title bar 40 px, jadi `AdjustWindowRectExForDpi` di `Layout` tidak lagi menambah tinggi caption. Ukuran jendela akhir harus sama dengan desain (lebar 400).
- Digambar dengan double-buffering yang sama dengan sisa jendela (`Canvas`), jadi tidak ada kedip.

### Struktur kode (usulan)

- `Ui/TitleBar.cs`: membuat tombol, menggambar title bar (logo, teks, latar, garis), meng-hit-test, mengatur hover, dan menangani `WM_NCCALCSIZE` serta `WM_NCHITTEST` untuk jendela induknya. Jendela memanggilnya dari `OnMessage`.
- Ikon title bar di `ButtonPainter` (jenis tombol baru, misalnya `ButtonKind.Title`) atau di `TitleBar` sendiri; pembangun yang memutuskan.
- Hit-test (titik, ukuran jendela, tebal bingkai, resizable, maximized → area) adalah logika murni. Logika ini ditaruh di Core dengan enum sendiri, bukan kode `HT*` Win32, dan diberi unit test: tepi dan sudut, area tombol, area caption, keadaan maximize (tanpa tepi resize).

### Teks baru di `Strings.resx`

`TitleSettings` ("Pengaturan"), `TitleMinimize` ("Minimize"), `TitleClose` ("Tutup"), dan teks status Pin bila dipakai. `AlwaysOnTop` yang sudah ada dipakai untuk Pin. Teks Inggrisnya dibuat di bagian 5.

## Verifikasi

- Unit test hit-test di `Precisio.Core.Tests`.
- `dotnet build`, `dotnet test`, dan `dotnet publish` (AOT) bersih dari warning.
- Uji manual di Windows 11, dan Windows 10 bila tersedia:
  - geser, snap ke tepi dan sudut, Win+panah, double-click;
  - resize editor dari keempat sisi;
  - maximize/restore editor;
  - Alt+Space, klik kanan title bar, Alt+F4;
  - tema terang/gelap berganti saat jendela terbuka;
  - pindah ke monitor dengan DPI lain;
  - Tab melewati tombol title bar;
  - Narrator membaca nama tombol dan status Pin;
  - jendela aktif/tidak aktif;
  - bayangan dan (Windows 11) sudut bulat ada di kedua jendela;
  - tidak ada kedip saat resize.
- Ukur RAM privat dan CPU idle sebelum dan sesudah. Catat hasilnya; target di bawah 10 MB dan 0% CPU.

## Diserahkan ke pembangun

- Cara pelacakan hover dan letak gambar ikon.
- Teknik menutup garis tepi atas di Windows 10.
- Cara Pin melaporkan statusnya ke pembaca layar (harus lolos uji Narrator).
- Penamaan dan pembagian file selain `Ui/TitleBar.cs`.
