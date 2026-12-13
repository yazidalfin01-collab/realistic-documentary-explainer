# Sepuluh Musim Setelah Hujan

Film fiksi panjang — **Sepuluh Musim Setelah Hujan**, cerita Damar dan Kirana di Taman Baca Jendela Kecil. Konsepnya **HYBRID CINEMATIC NARRATIVE FILM**: film drama sinematik realistis dengan narasi sebagai pengarah cerita dan visual film sebagai penguat emosi. Janji kelingking dua remaja, sepuluh tahun berpisah, dan pertemuan kembali sebagai orang dewasa. Tema film ini: **menunggu bukan berarti berhenti hidup.**

![Taman Baca Jendela Kecil di tengah hujan — tempat cerita dimulai dan berakhir](docs/img/lokasi-taman-baca-luar.jpg)

![Jendela di tengah hujan — gambar kunci film](docs/img/lokasi-jendela-hujan.jpg)

*Gambar di repo ini adalah ilustrasi visual untuk film fiksi, bukan foto asli atau materi arsip. Satu cacat yang diketahui: tulisan kecil di latar beberapa gambar referensi kurang sempurna (misalnya papan bisa terbaca "Taman Baca Desa", bukan "Jendela Kecil").*

## Filmnya

Damar, 17 tahun, membantu ibunya Ibu Ratna mengelola Taman Baca "Jendela Kecil", ruang baca kecil gratis untuk anak-anak lingkungan. Suatu sore gerimis, Kirana — gadis yang baru pindah — masuk mencari novel dan salah mengambil buku sejarah kerajaan Nusantara. Dari situ mereka jadi dekat: buku catatan kuning berisi daftar impian Kirana, janji kelingking bahwa kalau bertemu lagi mereka akan menceritakan semua yang sudah dilewati.

Janji itu diuji sepuluh tahun: Kirana pindah mengikuti ayahnya, surat-surat berhenti, Damar gagal beasiswa, Ibu Ratna sakit lalu meninggal, rumah kontrakan hilang. Damar membuka lagi taman baca untuk anak-anak, belajar meminta tolong, belajar berhenti menunggu — sampai di tahun kesepuluh Kirana kembali sebagai guru sekolah dasar, dan mereka belajar mengenal satu sama lain lagi sebagai orang dewasa. Mereka menikah sederhana di taman baca, dan foto bersama diambil di tengah hujan.

Tokoh: **Damar** (narator; pendiam, mengira diam adalah ketegaran), **Kirana** (membaca halaman terakhir buku lebih dulu; buku catatan kuning berisi daftar impiannya), **Ibu Ratna** (pengelola taman baca; hangat, humoris, menyembunyikan sakitnya), **Pak Hadi** (tetangga yang memperbaiki atap bocor), **Rafi** (anak pertama yang meminta taman baca dibuka lagi), **Fajar** (lebih suka menggambar; kucing berkaki enamnya jadi motif film), dan anak-anak pengunjung taman baca **Sari, Budi, Lala, Rizki**.

Naskahnya mengikuti teks cerita kata demi kata. Cerita ini fiksi — tidak ada visual yang dilabeli sebagai arsip atau foto asli.

Status 13 Des 2026: konsep Hybrid Cinematic Narrative Film dan metode produksi Remotion landscape di latar belakang per bagian ditetapkan pemilik — otomatis lanjut meskipun browser ditutup, dipecah per bagian, tidak harus langsung jadi satu film utuh.

## Format

| Item | Nilai |
| --- | --- |
| Orientasi | Landscape 16:9 |
| Resolusi | 1920 × 1080 px |
| Frame rate | 30 fps |
| Durasi | Target konsep ~70 menit; terukur produksi ~90 menit (tempo suara terkunci ~120–135 kata/menit) |
| Gaya visual | Hybrid Cinematic Narrative Film |
| Teknik | Adegan sinematik 55%, close-up/detail 20%, parallax 2.5D 10%, motion graphics/timeline 10%, transisi sinematik 5%; aset visual konsisten dibuat sekali dan dipakai ulang, bukan fotorealistis |
| Suara | Narasi + dialog Bahasa Indonesia (edge-tts: ArdiNeural + GadisNeural, profil tiap tokoh dikunci) |
| Naskah | 670 adegan cerita + CTA (671 adegan bernomor), 11.058 kata narasi, enam babak: kehangatan-pertemuan, perpisahan-kehilangan, kebangkitan-pertumbuhan, kepulangan Kirana, cinta-kehidupan baru, epilog |
| Bagian | Dipecah per bagian mengikuti urutan naskah; bagian berikutnya sesudah bagian sebelumnya ditonton dan dinilai |
| Produksi | Remotion landscape di latar belakang/cloud, otomatis lanjut meskipun browser ditutup |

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
4. **Contoh bergerak dulu.** Sebelum bagian berikutnya dikerjakan, contoh/bagian yang sudah jadi ditonton dan disetujui pemilik. Lembar kontak berisi foto diam **tidak cukup**.
5. **Produksi Remotion di latar belakang.** Setiap bagian dikerjakan Remotion secara landscape di latar belakang/cloud dan otomatis lanjut meskipun browser ditutup. Bagian-bagian final digabung menjadi satu film utuh.

## Prinsip yang tidak boleh dilanggar

- **Konsistensi tokoh dan lokasi.** Setiap tokoh dan lokasi punya satu referensi visual tetap; kalau tokoh menua, perubahannya disengaja dan dilacak.
- **Suara terkunci, Bahasa Indonesia saja.** Hanya edge-tts ArdiNeural/GadisNeural dengan profil yang sudah dikunci; tidak memakai ElevenLabs dan tidak memakai suara Google.
- **Tanpa subtitle terbakar.** Gambar film bersih; file subtitle disimpan terpisah untuk subtitle YouTube yang bisa dinyalakan/dimatikan.
- **Contoh bergerak disetujui dulu sebelum lanjut bagian berikutnya.** Tidak ada bagian yang dilanjutkan sebelum contoh/bagian sebelumnya dinilai.
- **Jangan auto-resume job yang dibatalkan.** Resume hanya manual dan eksplisit.
- **Jangan sentuh Akun 1.** Akun 1 hanya untuk perbandingan, tidak pernah jadi target.

## Struktur folder

```
./
├── README.md
├── LICENSE
├── THIRD_PARTY.md
└── docs/
    ├── concepts/
    │   ├── hybrid-cinematic-narrative-film.md
    │   └── sepuluh-musim-setelah-hujan-plan.md
    └── img/              # 15 gambar referensi karakter, lokasi, properti
```

File produksi filmnya — naskah 670 adegan + CTA, aset visual konsisten, proyek Remotion, dan audio — dikerjakan dan disimpan di luar repo ini. Repo ini hanya berisi konsep, rencana cerita, dan gambar referensi film Sepuluh Musim Setelah Hujan.

## Roadmap

- [x] Kerangka repo: konsep Hybrid Cinematic, rencana cerita
- [x] Naskah lengkap 671 adegan (format final diterima 11 Des 2026 — 670 adegan cerita + CTA)
- [x] Referensi karakter dan lokasi (gambar referensi di `docs/img/`)
- [x] Uji dengar dan kunci suara tiap tokoh (11 Des 2026 — edge-tts ArdiNeural/GadisNeural)
- [x] Konsep Hybrid Cinematic Narrative Film ditetapkan pemilik (13 Des 2026)
- [x] Metode produksi Remotion landscape latar belakang per bagian ditetapkan pemilik (13 Des 2026)
- [ ] Uji bagian pertama versi Remotion (60–90 detik) dinilai pemilik
- [ ] Storyboard/daftar aksi per bagian (dibuat saat bagiannya tiba)
- [ ] Bagian-bagian berikutnya versi Remotion (sesudah bagian sebelumnya ditonton dan dinilai)
- [ ] Desain suara dan musik final (musik prosedural, mixing akhir)
- [ ] Finalisasi dan verifikasi film utuh (~90 menit, perkiraan)

## Lisensi

MIT — lihat `LICENSE`. © 2026 Deva.

Repo ini adalah fork dari [0xS4N4TG/papercut-explainer](https://github.com/0xS4N4TG/papercut-explainer); lisensi MIT upstream dan pemberitahuan hak ciptanya dipertahankan di `LICENSE`, sebagaimana diwajibkan lisensi MIT. Materi pihak ketiga lainnya dicatat di [`THIRD_PARTY.md`](THIRD_PARTY.md).
