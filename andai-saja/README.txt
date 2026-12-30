ANDAI SAJA DULU AKU BICARA — PAKET RENDER LOKAL LAPTOP (ADEGAN 1-3)
===================================================================

CABANG EKSPERIMEN RENDERER:
experiment/cinematic-2-5d-renderer

PERUBAHAN EKSPERIMEN:
- Renderer karakter dipoles ke arah cinematic 2.5D gouache: kontur wajah lebih organik,
  gradasi kulit, mata dengan iris/pupil/catchlight, detail rambut berlapis, lipatan kain,
  shading anggota tubuh, dan bayangan kontak.
- Titik tangan dihitung dari rig lengan sehingga kamera, baterai, ukulele, pensil,
  telepon, dan es teh mengikuti posisi pergelangan karakter.
- Shot kos malam diberi vignette sinematik lembut.
- Fondasi cerita, 14 shot, 29 dialog, musik/SFX, kamera, watermark, dan render final
  tetap dipertahankan.

PENTING:
- Folder audio TIDAK disimpan di GitHub. Salin/pastikan folder audio lokal tetap berada
  di dalam folder paket yang sama dengan Render-AndaiSaja.ps1, engine\, dan data\.
- Jangan hapus folder audio lokal saat mengganti source dari branch eksperimen.
- Cabang main tidak diubah oleh eksperimen ini.

CARA MENJALANKAN SAMPEL KOS MALAM (DISARANKAN):
1. Di folder repository lokal, ambil branch eksperimen:

   git fetch origin experiment/cinematic-2-5d-renderer
   git switch --track origin/experiment/cinematic-2-5d-renderer

   Jika branch lokal sudah pernah dibuat, gunakan:
   git switch experiment/cinematic-2-5d-renderer
   git pull

2. Pastikan folder audio lokal tetap tersedia di andai-saja\audio\ dan berisi file WAV
   yang dirujuk timeline.json. Branch eksperimen tidak mengunggah atau mengganti audio.
3. Buka PowerShell di folder andai-saja.
4. Jalankan:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -SampleKos

SAMPEL:
- Hanya merender shot AD2_KOS_UKE (shot 06), durasi sekitar 21.954 detik.
- Resolusi 1920x1080, 30 fps.
- Hanya satu shot diproses; 13 shot lainnya tidak disentuh.
- Audio dialog dan BGM dibaca dari folder audio lokal.
- Output: output\Andai_Saja_Sample_Kos_30fps.mp4
- Checkpoint terpisah: work\checkpoint-sample-kos.json
- Shot cache terpisah: work\sample-kos\shots\
- Jika proses terhenti, jalankan perintah sampel yang sama untuk melanjutkan.
- Untuk mengulang sampel dari awal:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -SampleKos -ResetCheckpoint

RENDER PENUH (JANGAN DIJALANKAN UNTUK PENGUJIAN AWAL):
1. Jalankan tanpa -SampleKos:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1

2. Untuk mengunci 30 fps secara eksplisit:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -ForceFps 30

3. Render penuh menggunakan checkpoint utama: work\checkpoint.json
   dan output utama: output\Andai_Saja_Demo_Adegan_1-3.mp4

FITUR YANG DIPERTAHANKAN:
- Mandiri di Windows 10/11: tidak perlu install Python, Blender, atau Node.js.
  Bila FFmpeg belum ada di PATH, skrip otomatis mengunduh FFmpeg portabel ke folder tools\.
- Resume otomatis melalui checkpoint; shot selesai dilewati bila file cache valid.
- Output 1920x1080; pengujian sampel dikunci ke 30 fps.
- Tanpa subtitle/teks dialog di layar; watermark DEVA LAZZIALE di kanan atas.
