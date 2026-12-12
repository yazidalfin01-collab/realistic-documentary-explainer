# Sepuluh Musim Setelah Hujan — sistem produksi film naratif

Repo ini adalah sistem produksi film fiksi panjang **Sepuluh Musim Setelah Hujan** — cerita Damar dan Kirana di Taman Baca Jendela Kecil — yang dibuat sebagai animasi 3D Blender bergaya low-poly. Bukan explainer kertas, bukan video vertikal: satu film naratif landscape untuk YouTube, diproduksi per paket dan dijahit menjadi satu film utuh.

> Repo ini dulu adalah fork dari kit explainer papercut. Kit upstream itu masih ada di dalam repo sebagai fondasi berlisensi MIT (lihat [Lisensi](#lisensi)), tetapi **bukan lagi produk repo ini** dan tidak lagi ditampilkan di halaman ini. Yang dijual repo ini sekarang adalah filmnya.

## Filmnya

Damar, 17 tahun, membantu ibunya Ibu Ratna mengelola Taman Baca "Jendela Kecil", ruang baca kecil gratis untuk anak-anak lingkungan. Suatu sore gerimis, Kirana — gadis yang baru pindah — masuk mencari novel dan salah mengambil buku sejarah kerajaan Nusantara. Dari situ mereka jadi dekat: buku catatan kuning berisi daftar impian Kirana, janji kelingking bahwa kalau bertemu lagi mereka akan menceritakan semua yang sudah dilewati.

Janji itu diuji sepuluh tahun: Kirana pindah mengikuti ayahnya, surat-surat berhenti, Damar gagal beasiswa, Ibu Ratna sakit lalu meninggal, rumah kontrakan hilang. Damar membuka lagi taman baca untuk anak-anak, belajar meminta tolong, belajar berhenti menunggu — sampai di tahun kesepuluh Kirana kembali sebagai guru sekolah dasar, dan mereka belajar mengenal satu sama lain lagi sebagai orang dewasa. Mereka menikah sederhana di taman baca, dan foto bersama diambil di tengah hujan.

Tema film ini: **menunggu bukan berarti berhenti hidup.**

Naskahnya mengikuti teks cerita kata demi kata: 671 adegan bernomor (670 adegan cerita + CTA adegan 671), sekitar 11.000 kata, struktur Prolog + Bagian I–XII + Epilog. Cerita ini fiksi — tidak ada visual yang dilabeli sebagai arsip atau foto asli.

## Konsep visual — Hybrid Cinematic Narrative Film

Bukan satu gaya kaku untuk seluruh film; teknik digabung sesuai kebutuhan cerita. Konsep lengkapnya di [docs/concepts/hybrid-cinematic-narrative-film.md](docs/concepts/hybrid-cinematic-narrative-film.md), diterapkan ke cerita di [docs/concepts/sepuluh-musim-setelah-hujan-plan.md](docs/concepts/sepuluh-musim-setelah-hujan-plan.md).

| Teknik | Porsi (target) | Dipakai untuk |
|---|---|---|
| Adegan sinematik realistis | 55% | Semua adegan cerita utama |
| Close-up sinematik | 20% | Surat, buku kuning, pembatas biru, cincin, foto Ibu, detail emosi |
| Parallax 2.5D | 10% | Kenangan, surat lama, foto |
| Motion graphics dan timeline | 10% | Berlalunya waktu, pergantian musim dan tahun |
| Transisi sinematik | 5% | Pergantian musim, lompatan waktu |

Aturan terpenting: **konsistensi**. Setiap tokoh dan lokasi punya satu referensi visual tetap yang dipakai di semua adegan, supaya wajah dan tempat tidak berubah-ubah. Kalau tokoh menua, perubahannya disengaja dan dilacak — bukan kebetulan.

## Format dan cara produksi

| | |
|---|---|
| Gambar | Blender 3D, low-poly bergaya rapi (bukan fotorealistis), Eevee 8 sampel, 1920×1080, 30 fps |
| Durasi | Sekitar 90 menit (perkiraan, dari tempo suara terukur ~120–135 kata/menit) |
| Naskah | 671 adegan, 26 paket momen alami @ ~3 menit |
| Suara | edge-tts Bahasa Indonesia saja — `id-ID-ArdiNeural` (laki-laki) dan `id-ID-GadisNeural` (perempuan), profil tiap tokoh dikunci |
| Subtitle | **Tanpa subtitle terbakar** di gambar film. File subtitle terpisah disimpan untuk subtitle YouTube yang bisa dinyalakan/dimatikan |
| Render | Di laptop (Blender 5.3.1, GeForce 940MX), per potongan ~1 menit, lalu dirakit otomatis jadi MP4 |

### Alur kerja per paket

1. **Audio dulu.** Semua dialog dan narasi direkam dari naskah, durasi tiap baris diukur, baru jumlah frame adegan dikunci dari durasi audio itu.
2. **Bangun adegan.** Script Blender membangun potongan dari pustaka tokoh/lokasi yang sama, dengan mesin gerakan yang sama untuk seluruh film: ketukan aksi tiap 1–2 detik, kamera yang selalu bergerak, kaki yang melangkah, tidak ada pose yang ditahan.
3. **Contoh bergerak dulu.** Sebelum paket dikirim ke laptop, satu contoh video bergerak ditonton dan disetujui pemilik. Lembar kontak berisi foto diam **tidak cukup**.
4. **Render di laptop.** Paket dikirim sebagai ZIP berisi adegan, audio final, dan mesin antrean (`ANTRI-RENDER.bat`). Laptop me-render potongan demi potongan, memverifikasi jumlah frame tiap potongan, merakit MP4 paket, dan menghapus PNG potongan hanya sesudah terverifikasi. Antrean bisa dijeda (tutup jendela) dan dilanjutkan — frame yang sudah jadi dilewati.
5. **Verifikasi.** Durasi, resolusi, fps, codec, jumlah frame, dan decode penuh diperiksa sebelum paket dinyatakan selesai. Paket final yang ukurannya di atas 95 MB di-encode ulang lebih padat tanpa me-render ulang.
6. **Jahit.** Paket-paket final digabung menjadi satu film utuh.

### Suara yang dikunci

| Tokoh | Suara dasar | Pitch | Tempo |
|---|---|---|---|
| Narator | ArdiNeural | 1.00 | 1.00 |
| Damar remaja | ArdiNeural | 1.24 | 1.06 |
| Damar dewasa | ArdiNeural | 0.94 | 0.98 |
| Kirana remaja | GadisNeural | 1.12 | 1.05 |
| Kirana dewasa | GadisNeural | 1.04 | 1.00 |
| Ibu Ratna | GadisNeural | 0.90 | 0.92 |
| Pak Hadi | ArdiNeural | 0.88 | 0.92 |
| Rafi | ArdiNeural | 1.20 | 0.95 |
| Sinta | GadisNeural | 1.30 | 1.04 |
| Fajar | ArdiNeural | 1.40 | 1.10 |

Dialog harus berbunyi seperti tokohnya berbicara, bukan narasi penuh; suara Kirana perempuan; umur suara mengikuti umur tokoh. Tidak memakai ElevenLabs dan tidak memakai suara Google.

## Tokoh dan lokasi

![Taman Baca Jendela Kecil, the reading garden at the heart of the film](docs/img/lokasi-taman-baca-luar.jpg)

*Taman Baca Jendela Kecil di tengah hujan — tempat cerita dimulai dan berakhir. **ILLUSTRATIVE VISUALIZATION**: ilustrasi untuk film fiksi, bukan tempat atau foto asli.*

### Tokoh

![Damar, 17, in his white school shirt with a backpack, inside the reading garden](docs/img/karakter-damar-17.jpg)

*Damar, 17 — narator. Pendiam, jawaban singkat, mengira diam adalah ketegaran.*

![Damar as an adult, about 27 — the same face, ten years later](docs/img/karakter-damar-dewasa.jpg)

*Damar dewasa, sekitar 27 — gagal beasiswa, kehilangan ibu dan rumah, membuka lagi taman baca, belajar menangis dan meminta tolong.*

![Kirana as a teenager — damp shoulder-length hair, white shirt, dark blue skirt, brown backpack](docs/img/karakter-kirana-remaja.jpg)

*Kirana remaja — rambut hitam sebahu, kemeja putih, rok biru tua, ransel cokelat. Membaca halaman terakhir buku lebih dulu; buku catatan kuning berisi daftar impiannya.*

![Kirana as an adult, about 27 — the same face, longer hair, white dress](docs/img/karakter-kirana-dewasa.jpg)

*Kirana dewasa — kembali sebagai guru sekolah dasar, sepuluh tahun kemudian.*

![Ibu Ratna — hair tied simply, reading glasses slipped down her nose, shelving books](docs/img/karakter-ibu-ratna.jpg)

*Ibu Ratna — pengelola taman baca. Hangat, humoris, menyembunyikan sakitnya agar Damar tidak berhenti mengejar masa depan.*

![Pak Hadi — the neighbour who fixes the leaking roof](docs/img/karakter-pak-hadi.jpg)

*Pak Hadi — tetangga yang membantu memperbaiki atap bocor dan menemani Damar ngobrol.*

![Rafi — about 8, reading a picture book on a mat](docs/img/karakter-rafi.jpg)

*Rafi — anak pertama yang meminta taman baca dibuka lagi.*

![Fajar — about 8, holding his drawing of a six-legged cat](docs/img/karakter-fajar.jpg)

*Fajar — lebih suka menggambar daripada membaca; kucing berkaki enamnya jadi motif film.*

Semua gambar di atas adalah **ILLUSTRATIVE VISUALIZATION** / **DRAMATIZED REENACTMENT** — ilustrasi untuk film fiksi, bukan foto asli dan bukan materi arsip. Satu cacat yang diketahui: tulisan kecil di latar beberapa gambar kurang sempurna (misalnya papan bisa terbaca "Taman Baca Desa", bukan "Jendela Kecil").

### Lokasi dan properti

![The reading room inside — wooden shelves, long tables, the big window onto the mango tree and the rain](docs/img/lokasi-ruang-baca-dalam.jpg)

*Ruang baca dalam — rak kayu, meja panjang, jendela besar menghadap pohon mangga dan hujan.*

![The window in the rain — the film's key shot, with a book, glasses and warm tea](docs/img/lokasi-jendela-hujan.jpg)

*Jendela di tengah hujan — gambar kunci film.*

![Kirana's yellow notebook, with handwritten notes](docs/img/properti-buku-kuning.jpg)

*Buku kuning Kirana.*

![The pale blue bookmark with a small umbrella](docs/img/properti-pembatas-biru.jpg)

*Pembatas buku biru bergambar payung: "Jangan berhenti membaca hanya karena satu cerita sudah selesai."*

![Ibu's red notebook on the wooden table](docs/img/properti-buku-merah-ibu.jpg)

*Buku merah Ibu — berisi nama anak-anak yang sering datang.*

![Ibu Ratna's photograph in its wooden frame, beside the red notebook](docs/img/properti-foto-ibu.jpg)

*Foto Ibu Ratna.*

Lokasi utama lainnya: halaman depan dan jalan di depan taman baca, rumah kontrakan, rumah sakit, kamar kecil di belakang bengkel, toko perlengkapan bangunan, kedai kecil dekat taman kota, taman kecil dekat sungai tempat lamaran, dan gedung sekolah dasar dekat taman baca.

## Roadmap

- [x] Kerangka repo: konsep Hybrid Cinematic, rencana cerita
- [x] Naskah lengkap 671 adegan (format final diterima 11 Des 2026 — 670 adegan cerita + CTA)
- [x] Referensi karakter dan lokasi (gambar referensi di `docs/img/`)
- [x] Uji dengar dan kunci suara tiap tokoh (11 Des 2026 — edge-tts ArdiNeural/GadisNeural)
- [x] Demo 60 detik v3 (61,1 detik, 1.833 frame — disetujui)
- [x] Contoh dialog 1 menit Ibu Ratna–Damar (64,8 detik — disetujui)
- [x] Mesin gerakan v2 (perbaikan gambar macet + tanpa subtitle terbakar; contoh bergerak 37 detik disetujui)
- [x] Anak-anak pengunjung taman baca dibangun (Sari, Budi, Lala, Rizki)
- [ ] Render ulang paket 1–2 (adegan 1–53, 12.006 frame — sedang berjalan, 12 Des 2026)
- [ ] Storyboard/daftar aksi per paket (dibuat saat paketnya tiba)
- [ ] Paket 3–26 (belum dibangun; 2–3 paket sekali, sesudah paket sebelumnya dinilai)
- [ ] Desain suara dan musik final (musik prosedural, mixing akhir)
- [ ] Finalisasi dan verifikasi film utuh (~90 menit, perkiraan)

## Struktur folder

```
realistic-documentary-explainer/
├── README.md
├── LICENSE
├── THIRD_PARTY.md
├── docs/
│   ├── concepts/
│   │   ├── hybrid-cinematic-narrative-film.md   # konsep visual film
│   │   └── sepuluh-musim-setelah-hujan-plan.md  # rencana cerita
│   └── img/
│       ├── lokasi-taman-baca-luar.jpg           # taman baca di tengah hujan
│       ├── lokasi-ruang-baca-dalam.jpg
│       ├── lokasi-jendela-hujan.jpg
│       ├── karakter-damar-17.jpg
│       ├── karakter-damar-dewasa.jpg
│       ├── karakter-kirana-remaja.jpg
│       ├── karakter-kirana-dewasa.jpg
│       ├── karakter-ibu-ratna.jpg
│       ├── karakter-pak-hadi.jpg
│       ├── karakter-rafi.jpg
│       ├── karakter-fajar.jpg
│       ├── properti-buku-kuning.jpg
│       ├── properti-buku-merah-ibu.jpg
│       ├── properti-pembatas-biru.jpg
│       └── properti-foto-ibu.jpg
├── library/        # kit upstream (papercut/Remotion) — fondasi, bukan produk
├── skills/         # skill kit upstream — fondasi, bukan produk
├── agents/         # agen pembangun kit upstream
├── install.sh      # installer kit upstream (tidak dipakai produksi film)
└── harnesses.sh
```

File produksi filmnya — naskah 671 adegan, script Blender, audio, dan paket
laptop — dikerjakan dan disimpan di luar repo ini, jadi tidak tercantum di
atas. Penghapusan total kit upstream dari repo adalah keputusan lanjutan yang
belum diambil.

## Lisensi

MIT — lihat `LICENSE`. © 2026 Deva.

Repo ini adalah fork dari [0xS4N4TG/papercut-explainer](https://github.com/0xS4N4TG/papercut-explainer); lisensi MIT upstream dan pemberitahuan hak ciptanya dipertahankan di `LICENSE`, sebagaimana diwajibkan lisensi MIT. Materi pihak ketiga lainnya dicatat di [`THIRD_PARTY.md`](THIRD_PARTY.md).
