param(
    [string]$SourceRoot = "C:\Users\Ismael Reichert\Desktop\Menyoo_Instant_Launcher",
    [string]$LarpCityDir = "C:\Users\Ismael Reichert\Downloads\Larp\bin",
    [string]$LarpAmdDir = "C:\Users\Ismael Reichert\Downloads\larp-amd-fix-4.7.3\bin",
    [string]$VodkaDir = "C:\Users\Ismael Reichert\Downloads\Vodka-0.7.7\extracted",
    [string]$VodkaRdnaDir = "C:\Users\Ismael Reichert\Downloads\Vodka-RDNA-1.4.1\extracted",
    [string]$BogdyDir = "C:\Users\Ismael Reichert\Downloads\VIctory-Bogdy-2.6.0\extracted",
    [string]$KelvaroqDir = "C:\Users\Ismael Reichert\Downloads\Kelvaroq-0.3.1-test.46\Kelvaroq\native",
    [string]$LmbDir = "C:\Users\Ismael Reichert\Downloads\larp-more-better-0.6.3\extracted\larp-more-better-v0.6.3-universal\bin",
    [string]$Out = "C:\Users\Ismael Reichert\Desktop\Menyoo_Instant_Launcher\Menyoo_Instant_Launcher.exe"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$tmpDir = Join-Path $env:TEMP ("mil_standalone_" + [Guid]::NewGuid().ToString("N"))
$leanExe = Join-Path $tmpDir "lean.exe"
$payloadZip = Join-Path $tmpDir "payload.zip"
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null

try {
    Write-Host "[1/4] Compilando stub C# x64..." -ForegroundColor Cyan
    & (Join-Path $repoRoot "build.ps1") -Out $leanExe
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar lean.exe" }

    Write-Host "[2/4] Empacotando runtimes (Darner, Nextena, LarpCity, VIctory-Bogdy, Kelvaroq, larp-amd, VODKA), DLSS/FSR e Mod Menus..." -ForegroundColor Cyan
    $zip = [System.IO.Compression.ZipFile]::Open($payloadZip, [System.IO.Compression.ZipArchiveMode]::Create)
    $added = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    function Add-ZipFile([string]$diskPath, [string]$entryName) {
        if (-not (Test-Path $diskPath -PathType Leaf)) { return }
        $norm = $entryName.Replace('\', '/').TrimStart('/')
        if ($added.Contains($norm)) { return }
        [void]$added.Add($norm)
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $diskPath, $norm, [System.IO.Compression.CompressionLevel]::Optimal)
    }

    function Add-ZipDir([string]$srcDir, [string]$prefix, [string[]]$excludeSegments) {
        if (-not (Test-Path $srcDir -PathType Container)) { return }
        $baseFull = (Resolve-Path $srcDir).Path.TrimEnd('\')
        Get-ChildItem -Path $baseFull -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($baseFull.Length + 1)
            $lowerRel = $rel.ToLowerInvariant()
            $lowerName = $_.Name.ToLowerInvariant()
            if ($lowerName.EndsWith(".log") -or $lowerName.EndsWith(".bak") -or $lowerName.EndsWith(".tmp") -or $lowerName -eq ".bundle_stamp") { return }
            foreach ($ex in $excludeSegments) {
                if ($lowerRel -like "*$ex*") { return }
            }
            $entry = if ([string]::IsNullOrEmpty($prefix)) { $rel } else { "$prefix/$rel" }
            Add-ZipFile $_.FullName $entry
        }
    }

    # Core shared bin/, mods/, tools/, MediaRadio/ (clean — no backups, logs, caches, saves, heavy pandamart dll or user INI)
    Add-ZipDir (Join-Path $SourceRoot "bin") "bin" @("button-icons-mod\backups", "menyooStuff\Screenshots", "runtimes\", "ui\", "pandamart\")
    Add-ZipDir (Join-Path $SourceRoot "mods") "mods" @("stream\", "stream_disabled\", "pandamart\", "catalog\", "g\", "common\", "platform\", "update\")
    Add-ZipDir (Join-Path $SourceRoot "tools") "tools" @("ttpf-studio\", "texconv\")
    Add-ZipDir (Join-Path $SourceRoot "MediaRadio") "MediaRadio" @()

    # Always embed fresh Vice Neon 2.0 UI assets directly from repo src\UI\
    $uiRepoDir = Join-Path $repoRoot "src\UI"
    Add-ZipFile (Join-Path $uiRepoDir "index.html") "bin/ui/index.html"
    Add-ZipDir (Join-Path $uiRepoDir "styles") "bin/ui/styles" @()
    Add-ZipDir (Join-Path $uiRepoDir "scripts") "bin/ui/scripts" @()

    # Always embed fresh MarketEmpire in-game VISE phone app script & PNG icon
    $viseRepoDir = Join-Path $repoRoot "src\VISE"
    Add-ZipFile (Join-Path $viseRepoDir "market_empire_phone.luau") "bin/vise/scripts/market_empire_phone.luau"
    Add-ZipFile (Join-Path $viseRepoDir "assets\market_empire_icon.png") "bin/vise/scripts/assets/market_empire_icon.png"

    # Helper to include minimal native DLL dependencies beside each isolated runtime EXE
    $sharedBin = Join-Path $SourceRoot "bin"
    function Add-RuntimeDeps([string]$rtPrefix, [string]$extraDir, [bool]$needSdl3) {
        foreach ($dll in @("msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll")) {
            $p = Join-Path $sharedBin $dll
            if (-not (Test-Path $p)) { $p = Join-Path $extraDir $dll }
            Add-ZipFile $p "$rtPrefix/$dll"
        }
        $d3dCore = Join-Path $sharedBin "D3D12\D3D12Core.dll"
        if (-not (Test-Path $d3dCore)) { $d3dCore = Join-Path $extraDir "D3D12\D3D12Core.dll" }
        Add-ZipFile $d3dCore "$rtPrefix/D3D12/D3D12Core.dll"
        if ($needSdl3) {
            $sdl = Join-Path $extraDir "SDL3.dll"
            if (-not (Test-Path $sdl)) { $sdl = Join-Path $VodkaDir "SDL3.dll" }
            Add-ZipFile $sdl "$rtPrefix/SDL3.dll"
        }
    }

    # Embedded LarpCity v1.3.1-amd
    if (Test-Path (Join-Path $LarpCityDir "larp.exe")) {
        Add-ZipFile (Join-Path $LarpCityDir "larp.exe") "bin/runtimes/larpcity/larp.exe"
        Add-ZipDir (Join-Path $LarpCityDir "shader-replace") "bin/runtimes/larpcity/shader-replace" @()
        Add-RuntimeDeps "bin/runtimes/larpcity" $LarpCityDir $false
    }

    # Embedded larp-amd v4.7.3 (fallback to 4.7.2 if 4.7.3 absent)
    if (-not (Test-Path (Join-Path $LarpAmdDir "larp.exe"))) {
        $fallbackLa = "C:\Users\Ismael Reichert\Downloads\larp-amd-fix-4.7.2\bin"
        if (Test-Path (Join-Path $fallbackLa "larp.exe")) { $LarpAmdDir = $fallbackLa }
    }
    if (Test-Path (Join-Path $LarpAmdDir "larp.exe")) {
        Add-ZipFile (Join-Path $LarpAmdDir "larp.exe") "bin/runtimes/larp-amd/larp.exe"
        Add-ZipDir (Join-Path $LarpAmdDir "shader-replace") "bin/runtimes/larp-amd/shader-replace" @()
        Add-RuntimeDeps "bin/runtimes/larp-amd" $LarpAmdDir $true
    }

    # Embedded VODKA v0.7.5 (NVIDIA / General)
    if (Test-Path (Join-Path $VodkaDir "vodka.exe")) {
        Add-ZipFile (Join-Path $VodkaDir "vodka.exe") "bin/runtimes/vodka/vodka.exe"
        Add-ZipDir (Join-Path $VodkaDir "shader-replace") "bin/runtimes/vodka/shader-replace" @()
        Add-RuntimeDeps "bin/runtimes/vodka" $VodkaDir $true
    }

    # Embedded VODKA-RDNA v1.4.0 (AMD Radeon RX 6000/7000/9000 — black object/hang fixes + safe Fast-FP)
    if (Test-Path (Join-Path $VodkaRdnaDir "vodka.exe")) {
        Add-ZipFile (Join-Path $VodkaRdnaDir "vodka.exe") "bin/runtimes/vodka-rdna/vodka.exe"
        Add-ZipDir (Join-Path $VodkaRdnaDir "shader-replace") "bin/runtimes/vodka-rdna/shader-replace" @()
        Add-RuntimeDeps "bin/runtimes/vodka-rdna" $VodkaRdnaDir $true
    }

    # Embedded VIctory-Bogdy v2.6.0 (Top #1 AMD Radeon — fewer stutters, night window barrier, GPU hang safety net)
    if (Test-Path (Join-Path $BogdyDir "victory-amd.exe")) {
        Add-ZipFile (Join-Path $BogdyDir "victory-amd.exe") "bin/runtimes/victory-bogdy/victory-amd.exe"
        Add-ZipDir (Join-Path $BogdyDir "shader-replace") "bin/runtimes/victory-bogdy/shader-replace" @()
        Add-ZipDir (Join-Path $BogdyDir "shader-replace-amd") "bin/runtimes/victory-bogdy/shader-replace-amd" @()
        Add-RuntimeDeps "bin/runtimes/victory-bogdy" $BogdyDir $true
    }

    # Embedded Kelvaroq v0.3.1-test.46 (GPL-3.0 Rust engine — AMD/NVIDIA/Arc)
    if (Test-Path (Join-Path $KelvaroqDir "kelvaroq-engine.exe")) {
        Add-ZipFile (Join-Path $KelvaroqDir "kelvaroq-engine.exe") "bin/runtimes/kelvaroq/kelvaroq-engine.exe"
        Add-ZipDir (Join-Path $KelvaroqDir "shader-replace") "bin/runtimes/kelvaroq/shader-replace" @()
        Add-ZipDir (Join-Path $KelvaroqDir "manifest") "bin/runtimes/kelvaroq/manifest" @()
        Add-RuntimeDeps "bin/runtimes/kelvaroq" $KelvaroqDir $true
    }

    # Embedded larp-more-better v0.6.3 (GPL-3.0 zero-shader-replace native RT/GI + hdr-larp v1.4.0 native 3-ABI)
    if (Test-Path (Join-Path $LmbDir "larp.exe")) {
        Add-ZipFile (Join-Path $LmbDir "larp.exe") "bin/runtimes/lmb/larp.exe"
        Add-ZipFile (Join-Path $LmbDir "shader_tune_table.json") "bin/runtimes/lmb/shader_tune_table.json"
        Add-RuntimeDeps "bin/runtimes/lmb" $LmbDir $true
    }

    $entryCount = $added.Count
    $zip.Dispose()

    $zipLen = (Get-Item $payloadZip).Length
    Write-Host ("[3/4] ZIP criado: {0} arquivos ({1:0.00} MB). Montando EXE unico All-in-One..." -f $entryCount, ($zipLen / 1MB)) -ForegroundColor Cyan

    $outFull = if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $repoRoot $Out }
    $outParent = Split-Path -Parent $outFull
    if (-not (Test-Path $outParent)) { New-Item -ItemType Directory -Path $outParent -Force | Out-Null }

    $tmpOut = $outFull + ".building"
    $outFs = [System.IO.File]::Open($tmpOut, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        # 1) Write lean PE executable
        $leanBytes = [System.IO.File]::ReadAllBytes($leanExe)
        $outFs.Write($leanBytes, 0, $leanBytes.Length)
        [long]$payloadOffset = $outFs.Position

        # 2) Stream ZIP payload
        $inZip = [System.IO.File]::OpenRead($payloadZip)
        try {
            $inZip.CopyTo($outFs)
        } finally {
            $inZip.Dispose()
        }
        [long]$payloadLength = $outFs.Position - $payloadOffset

        # 3) Write 24-byte trailer: int64 offset + int64 length + ASCII "MILPK24\0"
        $offBytes = [BitConverter]::GetBytes($payloadOffset)
        $lenBytes = [BitConverter]::GetBytes($payloadLength)
        $magicBytes = [System.Text.Encoding]::ASCII.GetBytes("MILPK24`0")
        $outFs.Write($offBytes, 0, 8)
        $outFs.Write($lenBytes, 0, 8)
        $outFs.Write($magicBytes, 0, 8)
    } finally {
        $outFs.Dispose()
    }

    Move-Item -Path $tmpOut -Destination $outFull -Force
    $finalSizeMb = (Get-Item $outFull).Length / 1MB
    Write-Host ("[4/4] Standalone All-in-One EXE pronto: {0} ({1:0.00} MB, {2} entradas)" -f $outFull, $finalSizeMb, $entryCount) -ForegroundColor Green
}
finally {
    if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
}
