# Gerak dan aksesibilitas UI

Tujuan: memperbaiki temuan tinjauan antarmuka (23 Desember 2026) dan menambah transisi seperlunya, tanpa mengorbankan prinsip ringan (0% CPU saat diam, tanpa framework).

## Gerak

Nilainya dari token transitions.dev, ditulis ulang untuk GDI. Kurvanya `cubic-bezier(0.22, 1, 0.36, 1)` (`Tween.SmoothOut` di Core, dites).

| Bagian | Gerak | Durasi |
| --- | --- | --- |
| Tab, kecepatan, tema, segmen panel editor | Pil bergeser ke pilihan baru (`Ui/SegmentGroup`) | 250 ms |
| Semua `OwnerButton` | Warna hover memudar (`Ui/ButtonMotion`) | 150 ms |
| Checkbox | Kotak terisi sambil centangnya digambar; dilepas lebih cepat | 350 / 150 ms |
| Radio | Titik membesar | 150 ms |

- Isi tab, menu, dan pesan salah tampil seketika: dibuka atau dilihat berkali-kali sehari.
- Pilihan hanya bergerak bila pengguna memilihnya di kontrol itu (kontrolnya memegang fokus). Nilai dari file, langkah lain, atau Kembalikan default langsung ada.
- "Efek animasi" Windows dimatikan (`SPI_GETCLIENTAREAANIMATION`): semua perubahan seketika.
- Timer (`SetTimer`, tanpa `timeBeginPeriod`) hanya hidup selama ada yang bergerak.
- Tombol merah menggelap saat disorot; memudar membuat teks putihnya di bawah 4,5:1.

## Aksesibilitas

- Tombol `BS_OWNERDRAW` selalu dilaporkan Windows sebagai tombol biasa. `Ui/ButtonAccessibility` memberi radio, segmen, dan checkbox peran (`IAccPropServices`) serta keadaan terpilih (`BM_GETSTATE`).
- Setiap EDIT punya STATIC bernama tepat sebelumnya (`TextField.NameLabel`): nama, satuan, lalu pesan salahnya.
- Cincin fokus tombol Primary punya celah, karena warnanya sama dengan isian tombol.
- Kolom hotkey yang bentrok menampilkan cincin fokus di luar bingkai merah atau kuning.

## Lainnya

- Bantuan tab Macro tanpa macro membungkus baris, tidak terpotong.
- Dialog perubahan belum disimpan memakai Simpan, Jangan simpan, Batal (`Ui/UnsavedDialog`), bukan Ya dan Tidak.
- Kembalikan default memakai gaya outline. X dan Y menjadi awalan kolom di tab Auto Clicker, seperti di editor.

## Belum

Tema kontras Windows (High Contrast) belum diikuti: warna tetap dari `Ui/Palette`.
