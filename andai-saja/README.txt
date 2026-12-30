ANDAI SAJA DULU AKU BICARA — PAKET RENDER LOKAL LAPTOP (ADEGAN 1-3)
===================================================================

CARA MENJALANKAN (SATU LANGKAH POWERSHELL):
1. Ekstrak seluruh isi file ZIP ke folder mana saja (termasuk bila terekstrak berlapis).
2. Buka PowerShell di dalam folder hasil ekstrak, lalu jalankan perintah ini:

   powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1

FITUR UTAMA:
- Mandiri di Windows 10/11: tidak perlu install Python, Blender, atau Node.js.
  Bila FFmpeg belum ada di PATH, skrip otomatis mengunduh FFmpeg portabel ke folder tools\.
- Resume otomatis: bila jendela PowerShell tertutup atau laptop mati, jalankan ulang
  perintah yang sama. Shot yang sudah selesai di work\shots\ otomatis dilewati.
- Auto FPS: otomatis memilih 60 fps (1920x1080) bila laptop sanggup, atau 30 fps (1920x1080).
  Opsional paksa FPS:
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -ForceFps 60
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -ForceFps 30
  Opsional ulang dari awal:
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Render-AndaiSaja.ps1 -ResetCheckpoint
- Hasil akhir tersimpan di: output\Andai_Saja_Demo_Adegan_1-3.mp4
- Tanpa subtitle/teks dialog di layar; watermark DEVA LAZZIALE di kanan atas.
