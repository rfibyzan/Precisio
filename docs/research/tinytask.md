# Riset: kenapa playback TinyTask tidak akurat

Tujuan: memahami sumber ketidakakuratan TinyTask agar Precisio tidak mengulanginya.
Dokumen ini hanya mencatat **perilaku teknis**. Tidak ada kode, UI, atau aset TinyTask yang disalin.

## Target

| | |
|---|---|
| File | `tinytask.exe` (TinyTask 1.77, manifest 5.1.0.0) |
| SHA-256 | `75e06ac5b7c1adb01ab994633466685e3dcef31d635eba1734fe16c7893ffe12` |
| Arsitektur | PE32 x86, 36.352 byte |
| Metode | Analisis statis: tabel import, manifest, decompile Ghidra 12.1.4 (lewat REA) |

Tingkat keyakinan: **teramati** = terlihat langsung di import atau hasil decompile; **dugaan** = disimpulkan dari perilaku Windows, belum diuji saat runtime.

## Ringkasan

TinyTask tidak memakai hook. Ia **mengambil sampel** keadaan keyboard dan mouse lewat `WM_TIMER`, lalu memutar ulang **satu event per `WM_TIMER`**. Hampir semua ketidakakuratan berasal dari desain ini.

## Temuan: perekaman

1. **Polling, bukan hook** (teramati). Tidak ada `SetWindowsHookEx` di import, dan tidak ada `GetProcAddress`/`LoadLibrary` untuk memanggilnya secara dinamis. Perekaman memakai `SetTimer(10 ms)` → `GetAsyncKeyState` untuk VK 1–254 dan `GetCursorPos`.
   - `WM_TIMER` punya resolusi sekitar 15,6 ms dan prioritasnya rendah di antrean pesan, jadi interval 10 ms tidak pernah benar-benar tercapai (dugaan, perilaku standar Windows).
2. **Klik atau tekan tombol yang sangat cepat bisa hilang** (teramati). Yang dibaca hanya bit "sedang ditekan" (bit 15). Kalau tombol ditekan lalu dilepas di antara dua tick, event itu tidak pernah tercatat.
3. **Maksimal satu perubahan tombol per tick** (teramati). Pemindaian VK berhenti di perubahan pertama. Kalau dua tombol berubah bersamaan (misalnya Ctrl+C), tombol kedua baru tercatat di tick berikutnya, sehingga urutan dan jedanya bergeser.
4. **Gerakan mouse dideteksi dengan checksum 8-bit** (teramati). Posisi dianggap berubah hanya kalau `(byte)(x + y)` berbeda dari sebelumnya. Gerakan diagonal seperti (x+1, y−1) menghasilkan nilai yang sama, jadi tidak tercatat.
5. **Posisi x = 0 atau y = 0 tidak pernah dicatat** (teramati). Gerakan ke tepi kiri atau atas layar hilang.
6. **Gerakan mouse hanya dicatat di tick yang tidak punya event tombol** (teramati).
7. **Timestamp memakai `GetTickCount`** (teramati). Resolusinya 10–16 ms.
8. **Scroll wheel tidak direkam sama sekali** (teramati). Polling tidak bisa mendeteksi wheel.
9. **Tombol tengah dan X dicatat sebagai keyboard** (teramati). Hanya VK 1 (kiri) dan 2 (kanan) yang dipetakan ke pesan mouse. VK 4 (tengah) dan VK 5/6 (X1/X2) dicatat sebagai `WM_KEYDOWN`/`WM_KEYUP`, lalu diputar ulang dengan `keybd_event`, yang tidak menghasilkan klik mouse.
10. **Format record 20 byte:** `{msg, x atau vk|scan, y atau scan, tick, hwnd foreground}` (teramati). HWND disimpan tapi tidak dipakai saat playback.

## Temuan: playback

11. **Jeda antar event dijadwalkan relatif** (teramati). Setelah event i diputar, timer berikutnya diset ke `tick[i] − tick[i−1]`. Pembulatan `SetTimer` (minimum 10 ms, granularitas sekitar 15,6 ms) **menumpuk** dari event ke event. Tidak ada koreksi terhadap jam absolut, tidak ada `timeBeginPeriod`, dan tidak ada `QueryPerformanceCounter`.
    - Akibatnya, rekaman yang padat (event tiap ~10–16 ms) diputar lebih lambat dari aslinya, dan selisihnya makin besar semakin panjang macro (dugaan, perlu diukur).
12. **Klik tidak membawa koordinat** (teramati). Koordinat klik tercatat, tapi playback memanggil `mouse_event(LEFTDOWN/UP, 0, 0)`. Klik jatuh di mana pun kursor berada saat itu. Ditambah temuan 4–6 (gerakan yang hilang), **klik bisa mendarat di posisi yang salah**. Ini kemungkinan besar sumber utama keluhan "tidak akurat".
13. **Gerakan memakai `mouse_event` absolut lalu `SetCursorPos`** (teramati). Koordinat dinormalisasi `x * 65535 / SM_CXSCREEN` dengan pembagian bulat ke bawah dan tanpa `MOUSEEVENTF_VIRTUALDESK`. Hanya monitor utama yang dihitung dengan benar, dan dari normalisasi ini bisa ada error 1 piksel. `SetCursorPos` sesudahnya menutupi sebagian masalah ini.
14. **Kecepatan ≥ 100x membuang gerakan mouse** (teramati). Rangkaian gerakan berturut-turut hanya diputar tiap 6 event (atau yang terakhir sebelum event non-gerakan), dengan `Sleep(1)`, lalu jeda tetap 75 ms. Lintasan mouse jadi berubah, misalnya saat drag.
15. **Kecepatan diterapkan dengan pembagian integer** (teramati). Hasilnya `delay / speed`. Delay 15 ms pada 2x menjadi 7 ms, lalu `SetTimer` menaikkannya lagi ke minimum 10 ms. Jadi kecepatan efektif tidak sama dengan yang dipilih.
16. **Stop darurat dicek lewat `GetKeyState(Pause/ScrollLock)` sekali per event** (teramati). Kalau jeda event panjang, berhenti juga tertunda. Hotkey lain di-poll tiap 50 ms dengan `GetKeyState`, bukan `RegisterHotKey`.

## Temuan: lingkungan

17. **Tidak DPI-aware** (teramati: manifest tidak punya `dpiAware`/`dpiAwareness`). Di setup multi-monitor dengan skala DPI berbeda, koordinat yang divirtualisasi Windows bisa tidak konsisten antara saat rekam dan saat putar (dugaan, perlu diuji).
18. **Proses 32-bit dan API lama** (teramati): `mouse_event`/`keybd_event` (pembungkus usang dari `SendInput`), `dwExtraInfo = 0`, jadi event hasil playback tidak bisa dibedakan dari input asli.

## Pelajaran untuk Precisio

| Masalah TinyTask | Keputusan Precisio | Sudah di CLAUDE.md? |
|---|---|---|
| Polling `WM_TIMER` (1–9) | `WH_MOUSE_LL` + `WH_KEYBOARD_LL`, setiap event dicatat apa adanya | Ya |
| Timestamp `GetTickCount` (7) | Timestamp dari `Stopwatch`/QPC, dicatat di dalam hook callback | Sebagian (jelaskan bahwa timestamp diambil di callback) |
| Wheel, tombol tengah, dan X hilang (8, 9) | Rekam `WM_MOUSEWHEEL`, `WM_MOUSEHWHEEL`, tombol tengah, X1/X2 sebagai event mouse | Tambahkan |
| Jeda relatif menumpuk (11) | Jadwalkan tiap event terhadap **waktu absolut sejak mulai** (`start + t_i / speed`), dengan sleep kasar lalu spin-wait pendek | Tambahkan |
| Klik tanpa koordinat (12) | Setiap event klik membawa posisi dan diputar dengan `SendInput` absolut (`MOVE \| ABSOLUTE \| VIRTUALDESK` + tombol) dalam satu batch | Tambahkan |
| Normalisasi koordinat monitor utama saja (13) | Normalisasi terhadap virtual screen (`SM_XVIRTUALSCREEN` dan seterusnya) dengan pembulatan yang benar | Tambahkan |
| Gerakan dibuang di kecepatan tinggi (14) | Event klik dan tombol tidak pernah dibuang. Penggabungan gerakan hanya opsional dan tidak boleh mengubah posisi akhir sebelum klik | Tambahkan |
| Kecepatan dibagi integer (15) | Hitung dengan `double` atau tick QPC | Tercakup oleh poin jadwal absolut |
| Stop darurat telat (16) | `RegisterHotKey` di thread UI dan `CancellationToken` yang dicek di setiap tunggu | Ya |
| Tidak DPI-aware (17) | `PerMonitorV2` | Ya |
| Event playback tak bertanda (18) | Tanda di `dwExtraInfo`, diabaikan oleh recorder | Ya |

## Kasus uji yang diturunkan (`Precisio.Core.Tests`, dengan `IClock` palsu)

- Dua tombol berubah di milidetik yang sama → keduanya tercatat dan urutannya terjaga.
- Klik dengan durasi tekan 1 ms → tercatat sebagai down dan up.
- Gerakan (x+1, y−1) dan ke (0, y) → tercatat.
- Playback 10.000 event berjarak 1 ms dengan jam palsu → setiap event dijadwalkan di `start + t_i`, tidak ada drift kumulatif.
- Playback 2x, 0,25x, 100x → waktu jadwal = `t_i / speed` dengan presisi sub-milidetik.
- Pada 100x → semua event klik dan tombol tetap ada, dan posisi kursor di setiap klik sama dengan rekaman.
- Event klik hasil serialisasi selalu membawa koordinat.

## Belum diverifikasi (perlu uji runtime)

- Besar drift nyata per menit playback di mesin ini.
- Perilaku koordinat di multi-monitor dengan DPI campuran.
- Seberapa sering `WM_TIMER` 10 ms benar-benar terlambat saat sistem sibuk.
