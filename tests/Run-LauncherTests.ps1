param(
    [string]$ExePath = "C:\Users\Ismael Reichert\Desktop\Menyoo_Instant_Launcher\Menyoo_Instant_Launcher.exe",
    [string]$ScreenshotOut = "C:\Users\Ismael Reichert\Desktop\Menyoo_Instant_Launcher\menyoo_launcher_instant_repo\docs\screenshots"
)

$ErrorActionPreference = "Stop"
$results = New-Object System.Collections.Generic.List[object]

function Add-Result([string]$Name, [string]$Status, [string]$Detail) {
    $results.Add([PSCustomObject]@{ Test = $Name; Status = $Status; Detail = $Detail })
    $color = if ($Status -eq "PASS") { "Green" } elseif ($Status -eq "FAIL") { "Red" } else { "Yellow" }
    Write-Host ("[{0}] {1} :: {2}" -f $Status, $Name, $Detail) -ForegroundColor $color
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcCs = Get-Content (Join-Path $repoRoot "src\Menyoo_Instant_Launcher.cs") -Raw
$expectedVer = if ($srcCs -match 'AppVersion\s*=\s*"([^"]+)"') { $Matches[1] } else { "2.5.1" }
$verRegex = [regex]::Escape($expectedVer)

Write-Host "=== 1. CLI HEADLESS CONTRACTS (Expected v$expectedVer) ===" -ForegroundColor Cyan
$probeOut = (& $ExePath --probe | Out-String).Trim()
Add-Result "CLI.--probe" $(if ($probeOut -match "Version=$verRegex" -and $probeOut -match "GPU=" -and $probeOut -match "HAGS=") { "PASS" } else { "FAIL" }) ($probeOut -replace "`r`n", " | ")

$updOut = (& $ExePath --check-update | Out-String).Trim()
Add-Result "CLI.--check-update" $(if ($updOut -match "Current=$verRegex" -and $updOut -match "Status=OK") { "PASS" } else { "FAIL" }) ($updOut -replace "`r`n", " | ")

$bunOut = (& $ExePath --bundle-info | Out-String).Trim()
Add-Result "CLI.--bundle-info" $(if ($bunOut -match "Version=$verRegex" -and $bunOut -match "StandaloneBundle=True") { "PASS" } else { "FAIL" }) ($bunOut -replace "`r`n", " | ")

Write-Host "`n=== 2. ISOLATED C# BRIDGE, SECURITY, SETTINGS.INI, SAVES & CACHE SELF-TESTS ===" -ForegroundColor Cyan
$tmpSelf = Join-Path $env:TEMP ("mil_selftest_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
try {
    $selfOut = (& $ExePath --self-test $tmpSelf | Out-String).Trim()
    $selfExit = $LASTEXITCODE
    Write-Host $selfOut
    Add-Result "SelfTest.All10Checks" $(if ($selfExit -eq 0 -and $selfOut -match "Failed=0") { "PASS" } else { "FAIL" }) ("ExitCode=$selfExit")
} finally {
    # Remove junction safely before recursive cleanup
    $junc = Join-Path $tmpSelf "cache_vodka"
    if (Test-Path $junc) { cmd /c "rmdir `"$junc`"" | Out-Null }
    if (Test-Path $tmpSelf) { Remove-Item $tmpSelf -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host "`n=== 3. WINFORMS LEGACY FALLBACK (--legacy-ui) ===" -ForegroundColor Cyan
$pLeg = Start-Process -FilePath $ExePath -ArgumentList "--legacy-ui" -PassThru
$legOk = $false
for ($i = 0; $i -lt 100; $i++) {
    Start-Sleep -Milliseconds 200
    $pLeg.Refresh()
    if (-not $pLeg.HasExited -and $pLeg.MainWindowTitle -like "*Suite Leonida*") { $legOk = $true; break }
}
if (-not $pLeg.HasExited) { $pLeg.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 600; if (-not $pLeg.HasExited) { $pLeg.Kill() } }
Add-Result "Fallback.WinFormsLegacyUI" $(if ($legOk) { "PASS" } else { "FAIL" }) ("Title=" + $pLeg.MainWindowTitle)

Write-Host "`n=== 4. LIVE WEBVIEW2 SCREENSHOTS (6 PAGES + APPEARANCE + 900x620) ===" -ForegroundColor Cyan
New-Item -ItemType Directory -Path $ScreenshotOut -Force | Out-Null
$pCap = Start-Process -FilePath $ExePath -ArgumentList @("--capture-screenshots", "`"$ScreenshotOut`"") -PassThru
$capDone = $pCap.WaitForExit(35000)
if (-not $capDone) { try { $pCap.Kill() } catch {} }
$expectedShots = @("01-inicio.png", "02-emulador.png", "03-graficos.png", "04-mods.png", "05-saves.png", "06-updates.png", "07-aparencia.png", "08-compacto-900x620.png")
$missingShots = @()
foreach ($s in $expectedShots) {
    $sp = Join-Path $ScreenshotOut $s
    if (-not (Test-Path $sp) -or (Get-Item $sp).Length -lt 5000) { $missingShots += $s }
}
Add-Result "WebView2.RealScreenshots8Views" $(if ($missingShots.Count -eq 0) { "PASS" } else { "FAIL" }) ("Captured=" + ($expectedShots.Count - $missingShots.Count) + "/8 Missing=" + ($missingShots -join ","))

Write-Host "`n=== 5. WEBVIEW2 WARM STARTUP & RESOURCE BENCHMARK ===" -ForegroundColor Cyan
$swWarm = [Diagnostics.Stopwatch]::StartNew()
$pWv = Start-Process -FilePath $ExePath -PassThru
$wvOk = $false
for ($i = 0; $i -lt 50; $i++) {
    Start-Sleep -Milliseconds 100
    $pWv.Refresh()
    if (-not $pWv.HasExited -and $pWv.MainWindowHandle -ne 0 -and $pWv.MainWindowTitle -like "*Vice Neon*") { $wvOk = $true; break }
}
$swWarm.Stop()
Start-Sleep -Seconds 5
$pWv.Refresh()
$hostWsMb = [math]::Round($pWv.WorkingSet64 / 1MB, 2)
$hostPrivMb = [math]::Round($pWv.PrivateMemorySize64 / 1MB, 2)
$wvProcs = Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -like "*MenyooInstantLauncher*" }
$wvWsMb = 0
$wvCount = 0
foreach ($wp in $wvProcs) {
    $wvCount++
    $wvWsMb += [math]::Round($wp.WorkingSetSize / 1MB, 2)
}
$cpu1 = $pWv.TotalProcessorTime.TotalMilliseconds
Start-Sleep -Seconds 3
$pWv.Refresh()
$cpu2 = $pWv.TotalProcessorTime.TotalMilliseconds
$idleCpu = [math]::Round((($cpu2 - $cpu1) / 3000.0) * 100.0 / [Environment]::ProcessorCount, 3)
if (-not $pWv.HasExited) { $pWv.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 800; if (-not $pWv.HasExited) { $pWv.Kill() } }
Add-Result "Benchmark.WebView2WarmAndIdle" $(if ($wvOk) { "PASS" } else { "FAIL" }) ("WarmStartMs=$($swWarm.ElapsedMilliseconds) | HostWS=${hostWsMb}MB | HostPriv=${hostPrivMb}MB | WebView2Procs=$wvCount (${wvWsMb}MB) | IdleCPU=${idleCpu}%")

Write-Host "`n=== 6. CLEAN-PC STANDALONE ALL-IN-ONE EXTRACTION TEST ===" -ForegroundColor Cyan
$cleanDir = Join-Path $env:TEMP ("mil_v25_clean_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $cleanDir -Force | Out-Null
try {
    $cleanExe = Join-Path $cleanDir "Menyoo_Instant_Launcher.exe"
    Copy-Item $ExePath $cleanExe -Force
    $swCold = [Diagnostics.Stopwatch]::StartNew()
    $pCold = Start-Process -FilePath $cleanExe -WorkingDirectory $cleanDir -PassThru
    $coldOk = $false
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        $pCold.Refresh()
        if ($pCold.HasExited) { break }
        if ($pCold.MainWindowTitle -like "*Vice Neon*") { $coldOk = $true; break }
    }
    $swCold.Stop()
    if (-not $pCold.HasExited) { $pCold.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 800; if (-not $pCold.HasExited) { $pCold.Kill() } }

    $must = @(
        "bin\ui\index.html", "bin\ui\styles\tokens.css", "bin\ui\scripts\app.js",
        "bin\webview2\Microsoft.Web.WebView2.WinForms.dll", "bin\webview2\WebView2Loader.dll",
        "bin\darner.exe", "bin\nextena_victory.exe", "bin\dlss\nvngx_dlss.dll",
        "bin\runtimes\larpcity\larp.exe", "bin\runtimes\larp-amd\larp.exe", "bin\runtimes\vodka\vodka.exe",
        "bin\runtimes\victory-bogdy\victory-amd.exe", "bin\runtimes\kelvaroq\kelvaroq-engine.exe",
        "bin\runtimes\lmb\larp.exe",
        "bin\.bundle_stamp"
    )
    $miss = @($must | Where-Object { -not (Test-Path (Join-Path $cleanDir $_)) })
    $noLeak = (-not (Test-Path (Join-Path $cleanDir "data"))) -and (-not (Test-Path (Join-Path $cleanDir "cache")))
    Add-Result "Standalone.CleanPCExtractAndBoot" $(if ($coldOk -and $miss.Count -eq 0 -and $noLeak) { "PASS" } else { "FAIL" }) ("ColdSec=$([math]::Round($swCold.Elapsed.TotalSeconds,2)) | Missing=$($miss.Count) | NoPersonalLeak=$noLeak")
} finally {
    Start-Sleep -Milliseconds 600
    Remove-Item $cleanDir -Recurse -Force -ErrorAction SilentlyContinue
}

$fails = @($results | Where-Object { $_.Status -eq "FAIL" }).Count
Write-Host ("`nTOTAL: {0} tests | FAIL={1}" -f $results.Count, $fails) -ForegroundColor $(if ($fails -eq 0) { "Green" } else { "Red" })
if ($fails -gt 0) { exit 1 }
