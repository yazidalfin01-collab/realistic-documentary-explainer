# Sepuluh Musim Setelah Hujan

Film fiksi panjang — **Sepuluh Musim Setelah Hujan**, cerita Damar dan Kirana di Taman Baca Jendela Kecil. Konsepnya **HYBRID CINEMATIC NARRATIVE FILM**: film drama sinematik realistis dengan narasi sebagai pengarah cerita dan visual film sebagai penguat emosi — bukan animasi paper-cut, bukan slideshow, dan bukan dokumenter sejarah. Janji kelingking dua remaja, sepuluh tahun berpisah, dan pertemuan kembali sebagai orang dewasa. Tema film ini: **menunggu bukan berarti berhenti hidup.**

![Taman Baca Jendela Kecil di tengah hujan — tempat cerita dimulai dan berakhir](docs/img/lokasi-taman-baca-luar.jpg)

![Jendela di tengah hujan — gambar kunci film](docs/img/lokasi-jendela-hujan.jpg)

*Demo v3 (61,1 detik, 1.833 frame), contoh dialog 1 menit Ibu Ratna–Damar (64,8 detik), dan paket 1–2 (adegan 1–53, 12.006 frame, 6 menit 40 detik) sudah jadi; gerakan paket 1–2 disetujui pemilik dari contoh bergerak.*

*Gambar di repo ini adalah **ILLUSTRATIVE VISUALIZATION** untuk film fiksi, bukan foto asli atau materi arsip. Satu cacat yang diketahui: tulisan kecil di latar beberapa gambar referensi kurang sempurna (misalnya papan bisa terbaca "Taman Baca Desa", bukan "Jendela Kecil").*

## Filmnya

Damar, 17 tahun, membantu ibunya Ibu Ratna mengelola Taman Baca "Jendela Kecil", ruang baca kecil gratis untuk anak-anak lingkungan. Suatu sore gerimis, Kirana — gadis yang baru pindah — masuk mencari novel dan salah mengambil buku sejarah kerajaan Nusantara. Dari situ mereka jadi dekat: buku catatan kuning berisi daftar impian Kirana, janji kelingking bahwa kalau bertemu lagi mereka akan menceritakan semua yang sudah dilewati.

Janji itu diuji sepuluh tahun: Kirana pindah mengikuti ayahnya, surat-surat berhenti, Damar gagal beasiswa, Ibu Ratna sakit lalu meninggal, rumah kontrakan hilang. Damar membuka lagi taman baca untuk anak-anak, belajar meminta tolong, belajar berhenti menunggu — sampai di tahun kesepuluh Kirana kembali sebagai guru sekolah dasar, dan mereka belajar mengenal satu sama lain lagi sebagai orang dewasa. Mereka menikah sederhana di taman baca, dan foto bersama diambil di tengah hujan.

Tokoh: **Damar** (narator; pendiam, mengira diam adalah ketegaran), **Kirana** (membaca halaman terakhir buku lebih dulu; buku catatan kuning berisi daftar impiannya), **Ibu Ratna** (pengelola taman baca; hangat, humoris, menyembunyikan sakitnya), **Pak Hadi** (tetangga yang memperbaiki atap bocor), **Rafi** (anak pertama yang meminta taman baca dibuka lagi), **Fajar** (lebih suka menggambar; kucing berkaki enamnya jadi motif film), dan anak-anak pengunjung taman baca **Sari, Budi, Lala, Rizki**.

Naskahnya mengikuti teks cerita kata demi kata. Cerita ini fiksi — tidak ada visual yang dilabeli sebagai arsip atau foto asli.

Status 13 Des 2026: konsep Hybrid Cinematic Narrative Film ditetapkan pemilik. Paket 1–2 selesai di-render di laptop dan disambung (6 menit 40 detik); dua cacat yang ditangkap pemilik saat menonton gabungan — Kirana tembus meja dan masuk tanpa membuka pintu — sedang diperbaiki, contoh bergerak dulu sebelum render ulang potongan yang terkena.

## Format

| Item | Nilai |
| --- | --- |
| Orientasi | Landscape 16:9 |
| Resolusi | 1920 × 1080 px |
| Frame rate | 30 fps |
| Durasi | Target konsep ~70 menit; terukur produksi ~90 menit (tempo suara terkunci ~120–135 kata/menit) |
| Gaya visual | Hybrid Cinematic Narrative Film |
| Teknik | Adegan sinematik 55%, close-up/detail 20%, parallax 2.5D 10%, motion graphics/timeline 10%, transisi sinematik 5%; wujud produksi animasi 3D Blender low-poly konsisten (bukan fotorealistis), Eevee 8 sampel |
| Suara | Narasi + dialog Bahasa Indonesia (edge-tts: ArdiNeural + GadisNeural, profil tiap tokoh dikunci) |
| Naskah | 670 adegan cerita + CTA (671 adegan bernomor), 11.058 kata narasi, enam babak: kehangatan-pertemuan, perpisahan-kehilangan, kebangkitan-pertumbuhan, kepulangan Kirana, cinta-kehidupan baru, epilog |
| Paket | 26 paket momen alami @ ~3 menit; 2–3 paket sekali, sesudah paket sebelumnya dinilai |
| Render | Laptop (Blender 5.3.1, GeForce 940MX), per potongan ~1 menit, MP4 dirakit otomatis; paket di atas 95 MB di-encode ulang lebih padat tanpa render ulang |

## What is in the box

| Bagian | Isi |
| --- | --- |
| `docs/concepts/hybrid-cinematic-narrative-film.md` | Konsep resmi Hybrid Cinematic Narrative Film: bahasa visual campuran, enam babak, konsistensi karakter/properti, format dan suara |
| `docs/concepts/sepuluh-musim-setelah-hujan-plan.md` | Rencana cerita enam babak mengikuti naskah 670 adegan + CTA |
| `docs/img/` | 15 gambar referensi: taman baca, ruang baca, jendela hujan, Damar (remaja + dewasa), Kirana (remaja + dewasa), Ibu Ratna, Pak Hadi, Rafi, Fajar, buku kuning, buku merah Ibu, pembatas biru, foto Ibu |
| `THIRD_PARTY.md` | Catatan materi pihak ketiga |
| `LICENSE` | MIT (2026, Deva) |

## Cara memakai

Repo ini adalah **kerangka konsep dan produksi film**, bukan kode filmnya. Alur kerjanya:

1. **Baca konsep** di `docs/concepts/` — pahami gaya Hybrid Cinematic dan rencana cerita.
2. **Baca gambar referensi** di `docs/img/` — inilah wajah dan tempat yang harus konsisten di semua adegan.
3. **Audio dulu.** Semua dialog dan narasi direkam dari naskah, durasi tiap baris diukur, baru jumlah frame adegan dikunci dari durasi audio itu.
4. **Contoh bergerak dulu.** Sebelum paket dikirim ke laptop, satu contoh video bergerak ditonton dan disetujui pemilik. Lembar kontak berisi foto diam **tidak cukup**.
5. **Render di laptop.** Paket dikirim sebagai ZIP (adegan + audio final + `ANTRI-RENDER.bat`); laptop me-render per potongan ~1 menit, memverifikasi jumlah frame, merakit MP4 paket, lalu paket-paket final digabung menjadi satu film utuh.

## Prinsip yang tidak boleh dilanggar

- **Konsistensi tokoh dan lokasi.** Setiap tokoh dan lokasi punya satu referensi visual tetap; kalau tokoh menua, perubahannya disengaja dan dilacak.
- **Suara terkunci, Bahasa Indonesia saja.** Hanya edge-tts ArdiNeural/GadisNeural dengan profil yang sudah dikunci; tidak memakai ElevenLabs dan tidak memakai suara Google.
- **Tanpa subtitle terbakar.** Gambar film bersih; file subtitle disimpan terpisah untuk subtitle YouTube yang bisa dinyalakan/dimatikan.
- **Contoh bergerak disetujui dulu sebelum paket render.** Tidak ada paket yang berangkat ke laptop sebelum contoh bergeraknya dinilai.
- **Jangan auto-resume job yang dibatalkan.** Resume hanya manual dan eksplisit.
- **Jangan sentuh Akun 1.** Akun 1 hanya untuk perbandingan, tidak pernah jadi target.

## Struktur folder

```
realistic-documentary-explainer/
├── README.md
├── LICENSE
├── THIRD_PARTY.md
└── docs/
    ├── concepts/
    │   ├── hybrid-cinematic-narrative-film.md
    │   └── sepuluh-musim-setelah-hujan-plan.md
    └── img/              # 15 gambar referensi karakter, lokasi, properti
```

File produksi filmnya — naskah 671 adegan, script Blender, audio, dan paket laptop — dikerjakan dan disimpan di luar repo ini. Kit upstream (library/, skills/, agents/, install.sh dan file kit lainnya) sudah dihapus total dari repo pada 12 Des 2026 atas perintah pemilik, supaya repo ini hanya berisi film Sepuluh Musim Setelah Hujan.

## Roadmap

- [x] Kerangka repo: konsep Hybrid Cinematic, rencana cerita
- [x] Naskah lengkap 671 adegan (format final diterima 11 Des 2026 — 670 adegan cerita + CTA)
- [x] Referensi karakter dan lokasi (gambar referensi di `docs/img/`)
- [x] Uji dengar dan kunci suara tiap tokoh (11 Des 2026 — edge-tts ArdiNeural/GadisNeural)
- [x] Demo 60 detik v3 (61,1 detik, 1.833 frame — disetujui)
- [x] Contoh dialog 1 menit Ibu Ratna–Damar (64,8 detik — disetujui)
- [x] Mesin gerakan v2 (perbaikan gambar macet + tanpa subtitle terbakar; contoh bergerak 37 detik disetujui)
- [x] Anak-anak pengunjung taman baca dibangun (Sari, Budi, Lala, Rizki)
- [x] Hapus total kit upstream dari repo (12 Des 2026 — repo kini hanya berisi film)
- [x] Konsep Hybrid Cinematic Narrative Film ditetapkan pemilik (13 Des 2026)
- [x] Paket 1–2 selesai di-render dan disambung (adegan 1–53, 12.006 frame, 6 menit 40 detik — 13 Des 2026)
- [ ] Perbaikan dua cacat paket 2 (Kirana tembus meja, masuk tanpa membuka pintu — contoh bergerak dulu sebelum render ulang potongan terkena)
- [ ] Storyboard/daftar aksi per paket (dibuat saat paketnya tiba)
- [ ] Paket 3–26 (belum dibangun; 2–3 paket sekali, sesudah paket sebelumnya dinilai)
- [ ] Desain suara dan musik final (musik prosedural, mixing akhir)
- [ ] Finalisasi dan verifikasi film utuh (~90 menit, perkiraan)

## Lisensi

MIT — lihat `LICENSE`. © 2026 Deva.

Repo ini adalah fork dari [0xS4N4TG/papercut-explainer](https://github.com/0xS4N4TG/papercut-explainer); lisensi MIT upstream dan pemberitahuan hak ciptanya dipertahankan di `LICENSE`, sebagaimana diwajibkan lisensi MIT. Materi pihak ketiga lainnya dicatat di [`THIRD_PARTY.md`](THIRD_PARTY.md).
