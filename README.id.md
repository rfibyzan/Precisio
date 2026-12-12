# Precisio

[English](README.md)

Precisio adalah aplikasi desktop Windows yang menggabungkan auto clicker dengan perekam dan pemutar macro. Bentuknya satu `.exe` native portabel (sekitar 3,3 MB, tanpa instalasi, tanpa perlu runtime .NET), dan sebagian besar dipakai lewat hotkey global.

## Fitur

### Auto clicker

- Interval klik dalam jam, menit, detik, dan milidetik. Minimum 1 ms, dengan peringatan di bawah 10 ms.
- Tombol kiri, kanan, atau tengah; klik sekali atau klik ganda.
- Ulangi sejumlah kali, atau terus sampai dihentikan.
- Klik di posisi kursor, atau di koordinat tetap yang dipilih lewat tombol Pilih.
- Acak (jitter) untuk interval dan posisi, bila diinginkan.

### Perekam dan pemutar macro

- Merekam gerak mouse, klik (kiri, kanan, tengah, X1, X2), scroll vertikal dan horizontal, dan tombol keyboard, beserta jeda waktu di antaranya.
- Memutar dengan kecepatan 0,25x sampai 100x, sejumlah kali, terus sampai dihentikan, atau selama durasi tertentu.
- Setiap event dijadwalkan dari awal rekaman, bukan dari event sebelumnya, jadi selisih waktu tidak menumpuk di macro yang panjang. Klik selalu diputar di posisi rekamannya. Alasannya ada di [docs/research/tinytask.md](docs/research/tinytask.md).
- Macro disimpan sebagai file `.precisio` (JSON berversi).

### Editor macro

Macro adalah daftar langkah yang disusun seperti blok kode. Langkah bisa disusun tangan, diisi dari rekaman, atau campuran keduanya. Rekam di sini menyisipkan rekaman baru setelah langkah yang dipilih.

- Langkah: Wait, Klik, Scroll, Gerak kursor, Tombol keyboard (satu tombol atau kombinasi seperti `Ctrl+S`), Tahan selama, dan Ketik teks (dikirim sebagai Unicode, tidak bergantung layout keyboard).
- Blok: Ulangi (N kali atau terus) dan Tahan sambil, bisa bersarang sampai 8 tingkat.
- Urungkan dan ulangi, pilih banyak langkah, seret untuk memindah, bungkus ke blok, dan lipat blok.
- Sebelum diputar, Precisio memperingatkan kesalahan seperti tombol yang masih ditahan di akhir macro, atau Ulangi terus tanpa Wait di dalamnya.

### Umum

- Hotkey global bawaan, semuanya bisa diganti di Pengaturan:

  | Tombol | Aksi |
  | --- | --- |
  | `F6` | Mulai atau hentikan auto clicker |
  | `F8` | Mulai atau hentikan rekaman |
  | `F9` | Putar macro |
  | `Esc` | Berhenti darurat untuk semuanya |

  Berhenti darurat boleh diganti tapi tidak bisa dikosongkan, dan tetap bekerja selama macro berjalan.
- Tema terang, gelap, atau ikuti Windows. Bahasa Indonesia atau English, atau ikuti Windows. Perubahan langsung berlaku tanpa restart.
- Selalu di atas, dan minimize ke system tray.
- Pengaturan disimpan di `%APPDATA%\Precisio\settings.json`.

## Batasan

- Windows tidak mengizinkan aplikasi biasa mengirim input ke, atau merekam input dari, jendela yang berjalan sebagai administrator (UIPI). Untuk mengotomasi jendela seperti itu, jalankan Precisio sebagai administrator juga.
- Posisi mouse direkam sebagai koordinat layar absolut, jadi game yang mengunci kursor dan membaca gerak relatif (misalnya kamera orang pertama) belum didukung.
- Precisio selalu tampak di taskbar atau tray selama berjalan. Precisio tidak menyembunyikan diri dan tidak mencoba menghindari anti-cheat.

## Kebutuhan

- Windows 10 atau 11, x64.

## Build dari source

Butuh [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.405 atau lebih baru, dikunci di `global.json`).

```bash
dotnet build
dotnet test
dotnet run --project src/Precisio.App
```

Build rilis berupa executable Native AOT:

```bash
dotnet publish src/Precisio.App -c Release -r win-x64
```

Publish juga butuh linker MSVC dari Visual Studio Build Tools (workload "Desktop development with C++"). Jalankan dari "x64 Native Tools Command Prompt", atau setelah memanggil `vcvars64.bat`. Hasilnya ada di `src/Precisio.App/bin/x64/Release/net10.0-windows/win-x64/publish/Precisio.exe`.

## Struktur proyek

```
src/
  Precisio.Core/    Logika tanpa UI: model macro, format file, penjadwal klik, pemutar, perekam, pengaturan
  Precisio.Win32/   Pembungkus tipis Win32: hook, SendInput, timer resolusi tinggi
  Precisio.App/     Antarmuka Win32, digambar dengan GDI, tanpa framework UI
tests/
  Precisio.Core.Tests/
docs/
  research/         Catatan perilaku alat lain
  superpowers/      Spec desain dan rencana implementasi
```

`Precisio.Core` tidak bergantung ke proyek lain dan berhubungan dengan dunia luar lewat interface (`IInputSimulator`, `IInputRecorder`, `IClock`). Tes memakai jam palsu, jadi perilaku timing dites tanpa menggerakkan mouse sungguhan atau menunggu.
