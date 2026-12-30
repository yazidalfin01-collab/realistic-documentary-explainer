ANDAI SAJA DULU AKU BICARA — PAKET RENDER LOKAL LAPTOP (ADEGAN 1-3)
===================================================================

CABANG EKSPERIMEN RENDERER:
experiment/cinematic-2-5d-renderer

PERUBAHAN CINEMATIC 2.5D:
- Renderer karakter dipoles: bentuk wajah lebih organik, gradasi kulit, mata dengan
  iris/pupil/catchlight, detail rambut berlapis, lipatan kain, shading anggota tubuh,
  tangan/jari, dan bayangan kontak.
- Titik tangan dihitung dari rig lengan sehingga kamera, baterai, ukulele, pensil,
  telepon, dan es teh mengikuti posisi pergelangan karakter.
- Shot kos malam diberi vignette sinematik lembut.
- Fondasi cerita, 14 shot, 29 dialog, musik/SFX, kamera, watermark, dan resume/checkpoint
  tetap dipertahankan.
- Output produksi dikunci pada 1920x1080, 30 fps.

PENTING:
- Folder audio TIDAK disimpan di GitHub. Salin/pastikan folder audio lokal tetap berada
  di dalam folder andai-saja\audio\ bersama Render-AndaiSaja.ps1, engine\, dan data\.
- Jangan hapus folder audio lokal saat mengganti source dari branch eksperimen.
- Sebelum rendering, skrip memeriksa semua dialog, BGM, dan SFX yang dirujuk oleh shot.
  Jika ada WAV yang belum tersedia, render berhenti sebelum mulai.
- Branch main tidak diubah oleh eksperimen ini.

MENGAMBIL BRANCH EKSPERIMEN:
1. Di folder repository lokal, jalankan:

   git fetch origin experiment/cinematic-2-5d-renderer
   git switch --track origin/experiment/cinematic-2-5d-renderer

2. Jika branch lokal sudah pernah dibuat, gunakan:

   git switch experiment/cinematic-2-5d-renderer
   git pull

3. Pastikan folder audio lokal tetap tersedia di andai-saja\audio\.

RENDER FULL DEMO — SEMUA 14 SHOT:
1. Buka PowerShell di folder andai-saja.
2. Jalankan tanpa parameter -SampleKos:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1

3. Mode default (tanpa -SampleKos) memproses tepat 14 shot, 29 blok dialog,
   dengan target durasi 188.9 detik pada 1920x1080 @ 30 fps.
4. Output full cinematic:

   output\Andai_Saja_Demo_Adegan_1-3_Cinematic_2.5D_30fps.mp4

5. Checkpoint full terpisah:

   work\checkpoint-cinematic-full-30fps.json

6. Cache shot full terpisah:

   work\cinematic-full\shots\

7. Untuk mengulang full render dari awal (mengabaikan cache shot yang telah selesai):

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -ResetCheckpoint

   Catatan: -ResetCheckpoint menghapus checkpoint mode full. File cache yang lama akan
   ditimpa saat tiap shot dirender ulang. Jangan gunakan saat proses render sedang berjalan.

SAMPLE KOS MALAM — SATU SHOT SAJA:
1. Jalankan:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -SampleKos

2. Sampel hanya merender shot AD2_KOS_UKE (shot 06), sekitar 21.954 detik.
3. Output sampel:

   output\Andai_Saja_Sample_Kos_30fps.mp4

4. Checkpoint sampel:

   work\checkpoint-sample-kos.json

5. Cache sampel:

   work\sample-kos\shots\

6. Mengulang sampel dari awal:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -SampleKos -ResetCheckpoint

ISOLASI MODE:
- Full dan sampel memakai folder shot, checkpoint, concat list, temporary MP4, serta
  nama output yang berbeda.
- Mode full tidak membaca checkpoint sampel.
- Mode sampel tidak membaca checkpoint full.
- Mode full dan sampel sama-sama dipaksa 30 fps.

KOMPONEN TEKNIS:
- Windows 10/11, PowerShell, C# .NET GDI+, dan FFmpeg.
- Tidak memerlukan Python, Blender, atau Node.js.
- Bila FFmpeg belum ada di PATH/folder tools, skrip mengunduh build portabel ke tools\.
- Tanpa subtitle/teks dialog di layar; watermark DEVA LAZZIALE di kanan atas.
