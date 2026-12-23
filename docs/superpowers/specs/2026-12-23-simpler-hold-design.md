# Menahan tombol yang lebih sederhana

Status: disetujui dan diterapkan (23 Desember 2026), pendekatan A.

## Tujuan

Pengguna bingung membedakan logo keyboard dan logo panah (mirip unduh) di editor macro. Sebabnya ada tiga cara menahan tombol dengan nama yang mirip: aksi "Tahan" di Tombol keyboard, langkah "Tahan selama", dan blok "Tahan sambil".

Aturan barunya: **kiri menunjukkan alatnya, kanan menunjukkan aksinya,** dengan susunan yang sama di semua kartu. Untuk mouse alatnya berupa logo mouse dengan tombol yang dipakai terisi penuh, tanpa tulisan "kiri" atau "kanan"; untuk keyboard berupa tombolnya sendiri, tanpa logo keyboard. Tiap langkah adalah satu kartu (keduanya permintaan pemilik proyek, 23 Desember 2026).

Tidak termasuk: perubahan perekam dan format file. Di pemutar hanya satu yang berubah: tombol yang masih tertahan dilepas di akhir setiap putaran, bukan hanya setelah putaran terakhir, supaya setiap putaran berjalan sama dan sesuai bunyi peringatannya. Rekaman tetap tidak digabung otomatis.

## Pendekatan

| Pilihan | Untung | Rugi |
| --- | --- | --- |
| **A. "Tahan selama" menjadi aksi (dipilih)** | Satu jenis langkah hilang, logo panah hilang, tahan tetap lepas sendiri | "Tahan sambil" tetap ada sebagai blok |
| B. "Tahan sambil" juga dihapus | Menu paling pendek | Shift+klik butuh "Mulai tahan" dan "Lepas" terpisah; lupa "Lepas" membuat tombol tertahan sampai macro berhenti |

## Yang dilihat pengguna

**Menu Tambah langkah:** Klik mouse, Scroll, Gerak kursor, Tombol keyboard, Ketik teks, Wait, lalu blok Ulangi dan Tahan sambil. "Tahan selama" tidak ada lagi.

**Kelompokkan:** "Bungkus" berganti nama menjadi "Kelompokkan" (Inggris: Group), dan "Buka bungkus" menjadi "Buka kelompok" (Ungroup). Pintasannya tetap `Ctrl+G` dan `Ctrl+Shift+G`.

**Aksi di panel:**

| Panel | Aksi |
| --- | --- |
| Tombol keyboard (segmen) | Tekan, Tahan |
| Klik mouse (dropdown) | Klik sekali, Klik ganda, Tahan |

- **Tahan** (Hold) selalu punya durasi, dan tombolnya lepas sendiri. Kolom Durasi hanya tampil untuk aksi ini. Mengganti aksi lain ke Tahan memulai durasinya dari 1 dtk; tombol dan posisinya tetap.
- **Mulai tahan** (Start holding) menahan tombol sampai langkah **Lepas** (Release). Inilah bentuk yang dibuat rekaman, jadi keduanya hanya ditawarkan selama langkah yang dipilih memang salah satunya. Mengubahnya ke aksi lain menghilangkan kedua pilihan itu; `Ctrl+Z` mengembalikannya.
- Dengan begitu susunan tangan selalu lepas sendiri. Yang tidak bisa lagi disusun tangan: dua tombol yang waktu menahannya bersilangan (W turun, Shift turun, W lepas, Shift lepas). Itu tetap bisa direkam.
- Lebar segmen mengikuti panjang tulisannya, supaya "Mulai tahan" dan "Start holding" tidak terpotong.

**Daftar langkah:**

| Langkah | Keycap atau logo | Keterangan (kecil) | Aksi (jelas, rata kanan) |
| --- | --- | --- | --- |
| Tekan | [F] | | Tekan |
| Tahan, keyboard | [W] | 2 dtk | Tahan |
| Mulai tahan, Lepas | [Shift] atau mouse | posisi, untuk mouse | Mulai tahan, Lepas |
| Klik | mouse, tombolnya terisi | di (412, 318) | Klik, Klik ganda |
| Tahan, mouse | mouse, tombolnya terisi | 500 ms · di (412, 318) | Tahan |
| Scroll | mouse berisi panah arahnya | 3 tik · di posisi kursor | Scroll |
| Gerak kursor | panah kursor | ke (412, 318) | Gerak |
| Gerak kursor terlipat | panah kursor | 24 ms · 7 langkah | Gerak ×4 |
| Wait | jam | 1 dtk | Wait |
| Ketik teks | huruf T | “Halo” | Ketik |
| Ulangi | panah melingkar | 11 dtk · 3 langkah | Ulangi 5 kali |
| Tahan sambil | [Shift] atau mouse | 3 dtk · 1 langkah, lalu posisi bila koordinatnya tetap | Tahan sambil |

Alasannya: sebelumnya teks yang jelas ada di kiri untuk sebagian langkah dan di kanan untuk yang lain, dan sebagian kartu dua baris. Dengan satu susunan, mata cukup mengikuti dua kolom.

Aturan kartu:

- Kartu setinggi 48 px, sudut 8 px, tepi `Border`, jarak antar kartu 6 px. Kartu terpilih memakai latar `Muted` dan tepi `ControlBorder`; cincin fokus dan garis "sedang diputar" ada di dalam kartu.
- Nomor langkah dan tanda lipat di luar kartu, di kiri. Isi blok menjorok 32 px dan diikat garis dari kartu bloknya. Baris akhir blok ("akhir ulangi", "[Shift] lepas") bukan langkah, jadi bukan kartu.
- Kartu tidak menyempit di bawah 248 px, cukup untuk hampir semua keterangan beserta aksinya. Kartu yang bersarang lebih dalam melewati tepi kanan daftar, dan daftarnya digeser ke samping. Di jendela terkecil itu mulai di tingkat ketiga; tanpa blok sedalam itu bilah gesernya tidak ada.
- Yang menggeser: bilah geser, `Shift`+roda, dan roda samping atau touchpad. Memilih langkah juga menggeser daftar, secukupnya sampai kartunya terlihat utuh (`ListScroll.Reveal`). Saat macro diputar daftar hanya mengikuti ke atas dan ke bawah, supaya tidak berayun ke samping di setiap langkah.
- Nomor langkah tetap di tempat; selama daftar tergeser, garis tipis menandai batas tempat kartu masuk ke bawahnya.
- Kotak logo berbentuk sama dengan kotak tombol: tepi tipis `KeycapEdge` dengan bibir tebal di bawah, logonya di tengah permukaannya.
- Kotak tombol setinggi logo (32 px). Kombinasi yang tidak muat bersama teksnya memakai kotak kecil (22 px) di baris pertama, lalu keterangan dan aksinya di baris kedua dengan susunan yang sama. Keterangan yang terlalu panjang dipotong di ujungnya, jadi waktu atau jumlahnya ditulis paling depan.
- Logo mouse: tombol kiri atau kanan terisi penuh, atau rodanya untuk tombol tengah. X1 dan X2 tidak punya tempat yang jelas di gambar mouse, jadi kotaknya berisi namanya. Baris akhir blok memakai logo yang sama versi kecil: [logo] lepas.
- Pembaca layar tetap mendapat kalimat utuh ("Tahan W, 2 dtk", "Klik kiri, sekali di posisi kursor").

Baris mouse sekarang memakai kata yang sama dengan keyboard; "turun" dan "naik" tidak dipakai lagi. Posisi tombol mouse yang ditahan ikut tampil, yang sebelumnya tidak terlihat di daftar.

## Yang berubah di kode

- **`MacroPlayer`** melepas tombol yang tertahan di akhir setiap putaran.
- **Model, file `.precisio`, dan perekam: tetap.** `KeyStep`, `MouseButtonStep`, dan `HoldForStep` masih jenis terpisah, jadi file lama terbuka tanpa migrasi. Ini pola yang sudah dipakai panel Klik, yang menyatukan `ClickStep` dan `MouseButtonStep`.
- **`StepKind.HoldFor` dihapus.** `StepDefaults.KindOf` memetakan `HoldForStep` ke `Key` atau `Click` menurut yang ditahan.
- **`StepForm`:** `OfferedKeyActions` dan `OfferedClickActions` menentukan aksi yang ditawarkan panel. `ClickAction` mendapat `Hold`; tombol keyboard memakai enum aksi baru dengan `Press`, `Hold`, `Down`, `Up`. Pilihan "Yang ditahan" tinggal dipakai Tahan sambil.
- **`InspectorLayout`:** baris Durasi muncul di panel Key dan Click saat aksinya Tahan.
- **`StepIcon`:** logo panah dan logo keyboard dihapus; `PaintMouse` menggambar mouse menurut tombolnya. `StepListView` menggambar keycap di tempat logo untuk baris keyboard.
- **Teks:** "Cursor position at the time" di panel Inggris menjadi "Cursor position", seperti di desain, supaya muat di segmennya. Kunci yang tidak dipakai lagi dihapus dari kedua file `.resx`; CLAUDE.md disesuaikan.

## Pengujian

- `StepDefaults`, `StepForm`, dan `InspectorLayout`: setiap aksi bolak-balik tanpa mengubah langkah; ganti aksi mempertahankan tombol dan posisi; durasi di bawah 1 ms ditolak hanya untuk Tahan.
- File macro berisi semua jenis langkah lama tetap terbaca sama.
- Di aplikasi: daftar, kedua panel, dan menu dalam bahasa Indonesia dan Inggris, terang dan gelap, tanpa tulisan terpotong.

## Desain

`docs/design/Precisio-UI.figcraft`: "Editor Macro / Blok", "Menu Tambah langkah", "Inspector / Klik mouse, Tahan", dan "Inspector / Tombol keyboard, hasil rekaman", masing-masing Indonesia dan Inggris.
