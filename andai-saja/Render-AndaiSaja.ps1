<#
.SYNOPSIS
    Peluncur Render Lokal Windows - "Andai Saja Dulu Aku Bicara" (Demo Adegan 1-3)
.DESCRIPTION
    Menjalankan full demo 14 shot pada 1920x1080 @ 30 fps, atau satu shot kos malam
    dengan -SampleKos, langsung di laptop Windows menggunakan mesin C# .NET GDI+ multi-thread
    + FFmpeg. Full dan sample memiliki cache, checkpoint, concat list, dan output terpisah.
    Folder audio tetap lokal; semua audio yang dirujuk diverifikasi sebelum render dimulai.
    Mempertahankan 29 blok dialog, lip-sync RMS aktif-pembicara, kamera, watermark,
    dan resume/checkpoint (tanpa subtitle dialog).
#>
param(
    [int]$ForceFps = 0,
    [switch]$ResetCheckpoint,
    [switch]$SampleKos
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

# ------------------------------------------------------------------
# HELPER: JALANKAN FFMPEG AMAN UNTUK JALUR BERSPASI & POWERSHELL 5.1
# ------------------------------------------------------------------
function Invoke-FfmpegSafe {
    param(
        [string]$ExePath,
        [string[]]$ArgList
    )
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $output = & $ExePath @ArgList 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    return [PSCustomObject]@{
        ExitCode = $code
        Output   = ($output | Out-String)
    }
}

# ------------------------------------------------------------------
# 1. DETEKSI FOLDER PAKET (AMAN UNTUK EKSTRAK FOLDER BERLAPIS)
# ------------------------------------------------------------------
function Resolve-PackageRoot {
    $scriptDir = $PSScriptRoot
    if ([string]::IsNullOrWhiteSpace($scriptDir)) {
        $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    }
    if ([string]::IsNullOrWhiteSpace($scriptDir)) {
        $scriptDir = (Get-Location).Path
    }

    $candidates = New-Object System.Collections.Generic.List[string]
    $candidates.Add($scriptDir)

    # Antisipasi ekstrak berlapis: paket\paket\...
    $subDirs = Get-ChildItem -Path $scriptDir -Directory -ErrorAction SilentlyContinue
    foreach ($d in $subDirs) {
        $candidates.Add($d.FullName)
        $sub2 = Get-ChildItem -Path $d.FullName -Directory -ErrorAction SilentlyContinue
        foreach ($d2 in $sub2) {
            $candidates.Add($d2.FullName)
        }
    }

    # Antisipasi bila skrip berada di subfolder
    $parent = Split-Path -Parent $scriptDir
    if (-not [string]::IsNullOrWhiteSpace($parent)) {
        $candidates.Add($parent)
    }

    foreach ($cand in $candidates) {
        $tl = Join-Path $cand "data\timeline.json"
        $en = Join-Path $cand "engine\RendererEngine.cs"
        if ((Test-Path -LiteralPath $tl) -and (Test-Path -LiteralPath $en)) {
            return (Resolve-Path -LiteralPath $cand).Path
        }
    }

    throw "Folder aset paket tidak ditemukan (data\timeline.json & engine\RendererEngine.cs). Pastikan seluruh isi ZIP sudah diekstrak."
}

$PackageRoot = Resolve-PackageRoot
$DataDir     = Join-Path $PackageRoot "data"
$AudioDir    = Join-Path $PackageRoot "audio"
$EngineDir   = Join-Path $PackageRoot "engine"
$WorkDir     = Join-Path $PackageRoot "work"
$ShotsDir    = Join-Path $WorkDir "shots"
$ToolsDir    = Join-Path $PackageRoot "tools"
$OutputDir   = Join-Path $PackageRoot "output"
# Both render modes have dedicated caches/checkpoints/outputs. Never reuse legacy or cross-mode artifacts.
if ($SampleKos) {
    $ShotsDir = Join-Path $WorkDir "sample-kos\shots"
    $CheckpointPath = Join-Path $WorkDir "checkpoint-sample-kos.json"
    $FinalVideoPath = Join-Path $OutputDir "Andai_Saja_Sample_Kos_30fps.mp4"
} else {
    $ShotsDir = Join-Path $WorkDir "cinematic-full\shots"
    $CheckpointPath = Join-Path $WorkDir "checkpoint-cinematic-full-30fps.json"
    $FinalVideoPath = Join-Path $OutputDir "Andai_Saja_Demo_Adegan_1-3_Cinematic_2.5D_30fps.mp4"
}
$ForceFps = 30

New-Item -ItemType Directory -Force -Path $WorkDir, $ShotsDir, $ToolsDir, $OutputDir | Out-Null

Write-Host "==================================================================" -ForegroundColor Cyan
if ($SampleKos) {
    Write-Host "  ANDAI SAJA - SAMPLE RENDER KOS MALAM (SHOT 06 / 30 FPS)" -ForegroundColor Cyan
} else {
    Write-Host "  ANDAI SAJA - FULL CINEMATIC 2.5D RENDER (14 SHOT / 30 FPS)" -ForegroundColor Cyan
}
Write-Host "==================================================================" -ForegroundColor Cyan
Write-Host "Folder Paket  : $PackageRoot"
Write-Host "Folder Output : $OutputDir"

# ------------------------------------------------------------------
# 2. DETEKSI / UNDUH OTOMATIS FFMPEG (MANDIRI TANPA INSTALL MANUAL)
# ------------------------------------------------------------------
function Resolve-Ffmpeg {
    param([string]$ToolsRoot)

    $localCandidates = @(
        (Join-Path $ToolsRoot "ffmpeg.exe"),
        (Join-Path $ToolsRoot "ffmpeg\ffmpeg.exe"),
        (Join-Path $ToolsRoot "ffmpeg\bin\ffmpeg.exe")
    )
    foreach ($p in $localCandidates) {
        if (Test-Path -LiteralPath $p) { return $p }
    }

    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd -and (Test-Path -LiteralPath $cmd.Source)) {
        return $cmd.Source
    }

    Write-Host "[Tahap: Prasyarat] FFmpeg belum ditemukan. Mengunduh FFmpeg portabel ke folder paket..." -ForegroundColor Yellow
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $zipUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip"
    $zipDst = Join-Path $ToolsRoot "ffmpeg-essentials.zip"
    $extDst = Join-Path $ToolsRoot "ffmpeg_extract"

    Write-Progress -Activity "Menyiapkan FFmpeg" -Status "Mengunduh FFmpeg portabel untuk Windows..." -PercentComplete 20
    Invoke-WebRequest -Uri $zipUrl -OutFile $zipDst -UseBasicParsing

    Write-Progress -Activity "Menyiapkan FFmpeg" -Status "Mengekstrak ffmpeg.exe..." -PercentComplete 70
    if (Test-Path -LiteralPath $extDst) { Remove-Item -Recurse -Force -LiteralPath $extDst }
    Expand-Archive -Path $zipDst -DestinationPath $extDst -Force

    $found = Get-ChildItem -Path $extDst -Filter "ffmpeg.exe" -Recurse | Select-Object -First 1
    if (-not $found) {
        throw "Gagal menemukan ffmpeg.exe di dalam arsip yang diunduh."
    }
    $targetBin = Join-Path $ToolsRoot "ffmpeg\bin"
    New-Item -ItemType Directory -Force -Path $targetBin | Out-Null
    $finalExe = Join-Path $targetBin "ffmpeg.exe"
    Copy-Item -LiteralPath $found.FullName -Destination $finalExe -Force

    Remove-Item -Force -LiteralPath $zipDst -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force -LiteralPath $extDst -ErrorAction SilentlyContinue
    Write-Progress -Activity "Menyiapkan FFmpeg" -Completed
    Write-Host "[OK] FFmpeg portabel siap di: $finalExe" -ForegroundColor Green
    return $finalExe
}

$FfmpegPath = Resolve-Ffmpeg -ToolsRoot $ToolsDir
Write-Host "FFmpeg        : $FfmpegPath"

# ------------------------------------------------------------------
# 3. MUAT DATA TIMELINE, 29 DIALOG & ENVELOPE LIP-SYNC
# ------------------------------------------------------------------
Write-Host "[Tahap: Muat Data] Membaca timeline, 29 blok dialog, dan data lip-sync..." -ForegroundColor Yellow
$timeline    = Get-Content -LiteralPath (Join-Path $DataDir "timeline.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$lipsyncData = Get-Content -LiteralPath (Join-Path $DataDir "lipsync_envelopes.json") -Raw -Encoding UTF8 | ConvertFrom-Json

$shotsToRender = @($timeline.shots)
if ($SampleKos) {
    # Isolated first-night sample: the ukulele interaction shot, with its original dialogue and BGM.
    $shotsToRender = @($timeline.shots | Where-Object { $_.scene -eq "AD2_KOS_UKE" })
    if ($shotsToRender.Count -ne 1) {
        throw "Sample kos harus menemukan tepat satu shot AD2_KOS_UKE; ditemukan $($shotsToRender.Count)."
    }
}

$totalShots = $shotsToRender.Count
$dialogCountForRender = 0
foreach ($sampleShot in $shotsToRender) { $dialogCountForRender += @($sampleShot.dialogues).Count }
$sampleDuration = ($shotsToRender | Measure-Object -Property duration -Sum).Sum
Write-Host "Total Shot    : $totalShots shot | Dialog dalam render ini: $dialogCountForRender | Durasi: $sampleDuration detik"
if ($SampleKos) {
    Write-Host "Mode          : Sampel satu shot; 13 shot lain tidak disentuh." -ForegroundColor DarkCyan
} else {
    if ($shotsToRender.Count -ne 14) {
        throw "Mode full mengharapkan 14 shot dari timeline; ditemukan $($shotsToRender.Count)."
    }
    if ([Math]::Abs([double]$timeline.total_duration - 188.9) -gt 0.2) {
        throw "Durasi timeline tidak sesuai target full demo 188.9 detik: $($timeline.total_duration)."
    }
    if ([int]$timeline.dialog_count -ne 29) {
        throw "Mode full mengharapkan 29 blok dialog; ditemukan $($timeline.dialog_count)."
    }
    Write-Host "Mode          : FULL | 14 shot | 29 dialog | sekitar 188.9 detik." -ForegroundColor DarkCyan
}

# Preflight every audio asset required by the selected render mode before starting a long render.
Write-Host "[Pemeriksaan Audio] Memeriksa WAV lokal untuk mode yang dipilih..." -ForegroundColor Yellow
foreach ($assetShot in $shotsToRender) {
    foreach ($dlg in $assetShot.dialogues) {
        $audioPath = Join-Path $PackageRoot ($dlg.audio_file -replace '/', '\')
        if (-not (Test-Path -LiteralPath $audioPath)) {
            throw "Audio dialog lokal tidak ditemukan: $audioPath. Pulihkan folder audio lokal sebelum render."
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($assetShot.bgm_file) -and ([double]$assetShot.bgm_vol) -gt 0.0) {
        $bgmPath = Join-Path $PackageRoot ($assetShot.bgm_file -replace '/', '\')
        if (-not (Test-Path -LiteralPath $bgmPath)) {
            throw "Audio BGM lokal tidak ditemukan: $bgmPath. Pulihkan folder audio lokal sebelum render."
        }
    }
    foreach ($sfx in $assetShot.sfx) {
        $sfxPath = Join-Path $PackageRoot ($sfx.file -replace '/', '\')
        if (-not (Test-Path -LiteralPath $sfxPath)) {
            throw "Audio SFX lokal tidak ditemukan: $sfxPath. Pulihkan folder audio lokal sebelum render."
        }
    }
}
Write-Host "[OK] Semua audio yang dibutuhkan ditemukan di folder lokal." -ForegroundColor Green

# ------------------------------------------------------------------
# 4. KOMPILASI MESIN RENDER C# (.NET GDI+ MULTI-THREAD) DI MEMORI
# ------------------------------------------------------------------
Write-Host "[Tahap: Inisialisasi Mesin] Mengompilasi mesin animasi C# (1920x1080)..." -ForegroundColor Yellow
$csCode = Get-Content -LiteralPath (Join-Path $EngineDir "RendererEngine.cs") -Raw -Encoding UTF8
if (-not ("AndaiSajaEngine.Renderer" -as [type])) {
    Add-Type -TypeDefinition $csCode -ReferencedAssemblies @("System.Drawing", "System.Core") -Language CSharp
}
$renderer = New-Object AndaiSajaEngine.Renderer

# ------------------------------------------------------------------
# 5. CHECKPOINT & RESUME (BOTH MODES LOCKED TO 30 FPS)
# ------------------------------------------------------------------
if ($ResetCheckpoint -and (Test-Path -LiteralPath $CheckpointPath)) {
    Remove-Item -Force -LiteralPath $CheckpointPath
    Write-Host "[Reset] Checkpoint lama dihapus. Render dimulai dari awal." -ForegroundColor Yellow
}

$checkpoint = $null
if (Test-Path -LiteralPath $CheckpointPath) {
    try {
        $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
        Write-Host "[Resume] Checkpoint ditemukan! Melanjutkan dari titik terakhir (FPS terkunci: $($checkpoint.chosen_fps) fps)." -ForegroundColor Green
    } catch {
        $checkpoint = $null
    }
}

if ($null -eq $checkpoint) {
    $cores = [Environment]::ProcessorCount
    $ramGb = 8.0
    try {
        $cs = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction SilentlyContinue
        if ($cs) { $ramGb = [Math]::Round($cs.TotalPhysicalMemory / 1GB, 1) }
    } catch {}

    $chosenFps = 30
    Write-Host "[Target] FPS dikunci pada 30 fps (1920x1080)." -ForegroundColor Cyan

    $checkpoint = [PSCustomObject]@{
        project         = $timeline.project
        chosen_fps      = $chosenFps
        completed_shots = @()
        last_updated    = (Get-Date).ToString("o")
    }
    $checkpoint | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $CheckpointPath -Encoding UTF8
}

if ([int]$checkpoint.chosen_fps -ne 30) {
    throw "Checkpoint terpisah ini berisi FPS selain 30. Jalankan ulang dengan -ResetCheckpoint agar cache tidak tercampur."
}
$TargetFps = 30
$completedSet = New-Object System.Collections.Generic.HashSet[string]
foreach ($cid in $checkpoint.completed_shots) {
    $shotMp4 = Join-Path $ShotsDir "$cid.mp4"
    if ((Test-Path -LiteralPath $shotMp4) -and ((Get-Item -LiteralPath $shotMp4).Length -gt 10240)) {
        [void]$completedSet.Add($cid)
    }
}

Write-Host "Target Render : 1920x1080 @ $TargetFps fps | Shot sudah selesai: $($completedSet.Count) / $totalShots" -ForegroundColor Cyan
Write-Host ""

# ------------------------------------------------------------------
# 6. FUNGSI MIX AUDIO PER SHOT (29 WAV TERTANAM + BGM + SFX)
# ------------------------------------------------------------------
function Invoke-ShotAudioMux {
    param(
        [string]$FfmpegExe,
        [string]$VideoOnlyPath,
        [object]$ShotObj,
        [string]$PkgRoot,
        [string]$OutMp4Path
    )

    $durStr = ([double]$ShotObj.duration).ToString("0.000", [System.Globalization.CultureInfo]::InvariantCulture)
    $inputs = New-Object System.Collections.Generic.List[string]
    $inputs.Add("-i")
    $inputs.Add($VideoOnlyPath)

    # Input 1: silence base track sepanjang durasi shot
    $inputs.Add("-f")
    $inputs.Add("lavfi")
    $inputs.Add("-t")
    $inputs.Add($durStr)
    $inputs.Add("-i")
    $inputs.Add("anullsrc=r=48000:cl=stereo")

    $filterParts = New-Object System.Collections.Generic.List[string]
    $mixLabels   = New-Object System.Collections.Generic.List[string]
    $mixLabels.Add("[1:a]")
    $inIdx = 2

    # BGM bila ada
    if (-not [string]::IsNullOrWhiteSpace($ShotObj.bgm_file) -and ([double]$ShotObj.bgm_vol) -gt 0.0) {
        $bgmFull = Join-Path $PkgRoot ($ShotObj.bgm_file -replace '/', '\')
        if (Test-Path -LiteralPath $bgmFull) {
            $inputs.Add("-i")
            $inputs.Add($bgmFull)
            $volStr = ([double]$ShotObj.bgm_vol).ToString("0.000", [System.Globalization.CultureInfo]::InvariantCulture)
            $lbl = "[a$inIdx]"
            $filterParts.Add("[$inIdx`:a]atrim=0:$durStr,asetpts=PTS-STARTPTS,aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,volume=$volStr$lbl")
            $mixLabels.Add($lbl)
            $inIdx++
        }
    }

    # Dialog WAVs (sudah ada di dalam paket ZIP!)
    foreach ($dlg in $ShotObj.dialogues) {
        $dlgFull = Join-Path $PkgRoot ($dlg.audio_file -replace '/', '\')
        if (-not (Test-Path -LiteralPath $dlgFull)) {
            throw "File audio dialog tidak ditemukan: $dlgFull"
        }
        $inputs.Add("-i")
        $inputs.Add($dlgFull)
        $delayMs = [int][Math]::Round(([double]$dlg.start) * 1000.0)
        $lbl = "[a$inIdx]"
        $filterParts.Add("[$inIdx`:a]aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,adelay=$delayMs|$delayMs,volume=1.05$lbl")
        $mixLabels.Add($lbl)
        $inIdx++
    }

    # SFX WAVs
    foreach ($sfx in $ShotObj.sfx) {
        $sfxFull = Join-Path $PkgRoot ($sfx.file -replace '/', '\')
        if (Test-Path -LiteralPath $sfxFull) {
            $inputs.Add("-i")
            $inputs.Add($sfxFull)
            $delayMs = [int][Math]::Round(([double]$sfx.time) * 1000.0)
            $volStr = ([double]$sfx.vol).ToString("0.000", [System.Globalization.CultureInfo]::InvariantCulture)
            $lbl = "[a$inIdx]"
            $filterParts.Add("[$inIdx`:a]aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,adelay=$delayMs|$delayMs,volume=$volStr$lbl")
            $mixLabels.Add($lbl)
            $inIdx++
        }
    }

    $mixIn = ($mixLabels -join "")
    $mixCount = $mixLabels.Count
    $filterParts.Add("${mixIn}amix=inputs=${mixCount}:duration=first:dropout_transition=0:normalize=0,alimiter=limit=0.95[aout]")
    $filterGraph = ($filterParts -join ";")

    $ffArgs = New-Object System.Collections.Generic.List[string]
    $ffArgs.Add("-y")
    foreach ($a in $inputs) { $ffArgs.Add($a) }
    $ffArgs.Add("-filter_complex")
    $ffArgs.Add($filterGraph)
    $ffArgs.Add("-map")
    $ffArgs.Add("0:v:0")
    $ffArgs.Add("-map")
    $ffArgs.Add("[aout]")
    $ffArgs.Add("-c:v")
    $ffArgs.Add("copy")
    $ffArgs.Add("-c:a")
    $ffArgs.Add("aac")
    $ffArgs.Add("-b:a")
    $ffArgs.Add("192k")
    $ffArgs.Add("-ar")
    $ffArgs.Add("48000")
    $ffArgs.Add("-ac")
    $ffArgs.Add("2")
    $ffArgs.Add("-shortest")
    $ffArgs.Add("-movflags")
    $ffArgs.Add("+faststart")
    $ffArgs.Add($OutMp4Path)

    $res = Invoke-FfmpegSafe -ExePath $FfmpegExe -ArgList $ffArgs.ToArray()
    if ($res.ExitCode -ne 0) {
        throw "FFmpeg gagal mencampur audio untuk shot $($ShotObj.id) (ExitCode=$($res.ExitCode)):`n$($res.Output)"
    }
}

# ------------------------------------------------------------------
# 7. LOOP RENDER PER SHOT DENGAN CHECKPOINT & KEMAJUAN LANGSUNG
# ------------------------------------------------------------------
$startTimeAll = Get-Date
$shotIndex = 0

foreach ($shot in $shotsToRender) {
    $shotIndex++
    $shotId = $shot.id
    $finalShotPath = Join-Path $ShotsDir "$shotId.mp4"

    if ($completedSet.Contains($shotId)) {
        $overallPct = [Math]::Round(($shotIndex / [double]$totalShots) * 95.0, 1)
        Write-Host ("[Shot {0:D2}/{1:D2}] {2} - SUDAH SELESAI (dilewati/resume) | Total: {3}%" -f $shotIndex, $totalShots, $shot.title, $overallPct) -ForegroundColor DarkGreen
        Write-Progress -Activity "Render Andai Saja (Adegan 1-3)" -Status "Shot $shotIndex/$totalShots ($($shot.title)) - Dilewati (Resume)" -PercentComplete $overallPct
        continue
    }

    # Siapkan objek ShotSpec untuk C#
    $spec = New-Object AndaiSajaEngine.ShotSpec
    $spec.Id = $shotId
    $spec.Scene = $shot.scene
    $spec.Duration = [double]$shot.duration
    $spec.Watermark = $timeline.watermark
    $spec.Cues = New-Object "System.Collections.Generic.List[AndaiSajaEngine.DialogCue]"

    foreach ($d in $shot.dialogues) {
        $cue = New-Object AndaiSajaEngine.DialogCue
        $cue.Speaker = $d.speaker
        $cue.IsVo = [bool]$d.is_vo
        $cue.Start = [double]$d.start
        $cue.End = [double]$d.end
        $envProp = $lipsyncData.envelopes.PSObject.Properties[$d.key]
        if ($envProp) {
            $arr = @($envProp.Value | ForEach-Object { [int]$_ })
            $cue.Envelope = [int[]]$arr
        } else {
            $cue.Envelope = [int[]]@(0)
        }
        $spec.Cues.Add($cue)
    }

    $tmpVideoOnly = Join-Path $ShotsDir "$shotId.vid.tmp.mp4"
    $tmpMuxed     = Join-Path $ShotsDir "$shotId.mux.tmp.mp4"
    if (Test-Path -LiteralPath $tmpVideoOnly) { Remove-Item -Force -LiteralPath $tmpVideoOnly }
    if (Test-Path -LiteralPath $tmpMuxed)     { Remove-Item -Force -LiteralPath $tmpMuxed }

    $basePct = (($shotIndex - 1) / [double]$totalShots) * 95.0
    $spanPct = (1.0 / [double]$totalShots) * 95.0
    $shotSw  = [System.Diagnostics.Stopwatch]::StartNew()

    $progressCb = [Action[int, int]]{
        param($doneFrames, $allFrames)
        $frac = $doneFrames / [double][Math]::Max(1, $allFrames)
        $ovPct = [Math]::Round($basePct + ($frac * $spanPct * 0.85), 1)
        $fpsNow = [Math]::Round($doneFrames / [double][Math]::Max(0.1, $shotSw.Elapsed.TotalSeconds), 1)
        $statusTxt = "Shot $shotIndex/$totalShots ($($shot.title)) | Tahap: Render Video | Frame $doneFrames/$allFrames ($fpsNow fps) | Total: $ovPct%"
        Write-Progress -Activity "Render Andai Saja (1920x1080 @ $TargetFps fps)" -Status $statusTxt -PercentComplete ([Math]::Min(99, $ovPct))
        Write-Host ("`r  [Shot {0:D2}/{1:D2}] Render Video: {2,4}/{3,-4} frame ({4,5} fps) | Total: {5,5}%   " -f $shotIndex, $totalShots, $doneFrames, $allFrames, $fpsNow, $ovPct) -NoNewline
    }

    Write-Host ("[Shot {0:D2}/{1:D2}] {2} ({3} dtk) - Memulai render..." -f $shotIndex, $totalShots, $shot.title, $shot.duration) -ForegroundColor White
    $rc = $renderer.RenderShotToFfmpeg($spec, $TargetFps, $FfmpegPath, $tmpVideoOnly, $progressCb)
    Write-Host ""
    if ($rc -ne 0 -or -not (Test-Path -LiteralPath $tmpVideoOnly)) {
        throw "Render video gagal pada shot $shotId (ExitCode=$rc)."
    }

    $mixPct = [Math]::Round($basePct + ($spanPct * 0.92), 1)
    Write-Progress -Activity "Render Andai Saja (1920x1080 @ $TargetFps fps)" -Status "Shot $shotIndex/$totalShots | Tahap: Mix Audio Dialog/BGM/SFX | Total: $mixPct%" -PercentComplete $mixPct
    Write-Host ("  [Shot {0:D2}/{1:D2}] Tahap: Mix Audio (dialog + BGM + SFX)..." -f $shotIndex, $totalShots) -ForegroundColor Gray

    Invoke-ShotAudioMux -FfmpegExe $FfmpegPath -VideoOnlyPath $tmpVideoOnly -ShotObj $shot -PkgRoot $PackageRoot -OutMp4Path $tmpMuxed

    # Simpan atomik + perbarui checkpoint
    Move-Item -Force -LiteralPath $tmpMuxed -Destination $finalShotPath
    Remove-Item -Force -LiteralPath $tmpVideoOnly -ErrorAction SilentlyContinue

    [void]$completedSet.Add($shotId)
    $checkpoint.completed_shots = @($completedSet)
    $checkpoint.last_updated = (Get-Date).ToString("o")
    $checkpoint | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $CheckpointPath -Encoding UTF8

    $donePct = [Math]::Round(($shotIndex / [double]$totalShots) * 95.0, 1)
    Write-Host ("  [OK] Shot {0:D2}/{1:D2} tersimpan & checkpoint diperbarui | Total: {2}%`n" -f $shotIndex, $totalShots, $donePct) -ForegroundColor Green
}

# ------------------------------------------------------------------
# 8. PENGGABUNGAN FINAL SEMUA SHOT KE OUTPUT VIDEO
# ------------------------------------------------------------------
Write-Progress -Activity "Render Andai Saja (1920x1080 @ $TargetFps fps)" -Status "Tahap: Menggabungkan $totalShots shot menjadi video final (98%)..." -PercentComplete 98
Write-Host "[Tahap: Gabung Final] Menggabungkan $totalShots shot menjadi video akhir..." -ForegroundColor Yellow

$concatListPath = if ($SampleKos) {
    Join-Path $WorkDir "concat_sample_kos.txt"
} else {
    Join-Path $WorkDir "concat_cinematic_full_30fps.txt"
}
$concatLines = New-Object System.Collections.Generic.List[string]
foreach ($shot in $shotsToRender) {
    $p = ((Join-Path $ShotsDir "$($shot.id).mp4") -replace '\\', '/') -replace "'", "'\''"
    $concatLines.Add("file '$p'")
}
# UTF-8 tanpa BOM agar FFmpeg concat demuxer tidak error di Windows
[System.IO.File]::WriteAllLines($concatListPath, $concatLines.ToArray(), (New-Object System.Text.UTF8Encoding($false)))

$tmpFinal = if ($SampleKos) {
    Join-Path $OutputDir "Andai_Saja_Sample_Kos_30fps.tmp.mp4"
} else {
    Join-Path $OutputDir "Andai_Saja_Demo_Adegan_1-3_Cinematic_2.5D_30fps.tmp.mp4"
}
if (Test-Path -LiteralPath $tmpFinal) { Remove-Item -Force -LiteralPath $tmpFinal }

$concatArgs = @(
    "-y", "-f", "concat", "-safe", "0",
    "-i", $concatListPath,
    "-c", "copy",
    "-movflags", "+faststart",
    $tmpFinal
)
$resCat = Invoke-FfmpegSafe -ExePath $FfmpegPath -ArgList $concatArgs
if ($resCat.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $tmpFinal)) {
    throw "Gagal menggabungkan shot akhir (ExitCode=$($resCat.ExitCode)):`n$($resCat.Output)"
}

Move-Item -Force -LiteralPath $tmpFinal -Destination $FinalVideoPath
Write-Progress -Activity "Render Andai Saja (1920x1080 @ $TargetFps fps)" -Status "Selesai (100%)" -PercentComplete 100
Write-Progress -Activity "Render Andai Saja (1920x1080 @ $TargetFps fps)" -Completed

$elapsed = (Get-Date) - $startTimeAll
$sizeMb  = [Math]::Round((Get-Item -LiteralPath $FinalVideoPath).Length / 1MB, 2)

Write-Host "==================================================================" -ForegroundColor Green
Write-Host "  RENDER SELESAI! (100%)" -ForegroundColor Green
Write-Host "==================================================================" -ForegroundColor Green
Write-Host "File Video   : $FinalVideoPath"
Write-Host "Ukuran File  : $sizeMb MB"
Write-Host "Resolusi/FPS : 1920x1080 @ $TargetFps fps"
Write-Host "Waktu Render : $($elapsed.ToString('mm\:ss'))"
Write-Host "==================================================================" -ForegroundColor Green
