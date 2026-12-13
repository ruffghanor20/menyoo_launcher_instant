param(
    [string]$Out = "Menyoo_Instant_Launcher.exe",
    [string]$WebView2Dir = ""
)

$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw ".NET Framework 4.x csc.exe nao encontrado em $csc"
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ico = Join-Path $root "assets\launcher.ico"
$outPath = if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }

# Locate .NET Framework 4.x WebView2 SDK assemblies
$wvCandidates = @(
    $WebView2Dir,
    (Join-Path (Split-Path -Parent $root) "bin\webview2"),
    (Join-Path $root "bin\webview2"),
    (Join-Path (Split-Path -Parent $root) "tools\installer-resources\98dbb5ce43c3bb69")
)
$resolvedWv = $null
foreach ($c in $wvCandidates) {
    if (-not [string]::IsNullOrEmpty($c) -and (Test-Path (Join-Path $c "Microsoft.Web.WebView2.WinForms.dll"))) {
        $resolvedWv = $c
        break
    }
}
if (-not $resolvedWv) {
    throw "DLLs do Microsoft.Web.WebView2 (.NET Framework 4.x) nao encontradas. Passe -WebView2Dir <pasta>."
}

$wvCore = Join-Path $resolvedWv "Microsoft.Web.WebView2.Core.dll"
$wvWinForms = Join-Path $resolvedWv "Microsoft.Web.WebView2.WinForms.dll"

$sources = @(
    (Join-Path $root "src\Menyoo_Instant_Launcher.cs"),
    (Join-Path $root "src\Services\LauncherService.cs"),
    (Join-Path $root "src\Services\StreamModsService.cs"),
    (Join-Path $root "src\UI\Bridge\BridgeRouter.cs"),
    (Join-Path $root "src\UI\Host\WebViewHostForm.cs")
)

& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output `
    /win32icon:"$ico" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    /r:System.Web.Extensions.dll `
    /r:"$wvCore" /r:"$wvWinForms" `
    /out:"$outPath" @sources

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Sync UI assets to sibling bin\ui if building directly into launcher folder
$outDir = Split-Path -Parent $outPath
$uiSrc = Join-Path $root "src\UI"
$uiDst = Join-Path $outDir "bin\ui"
if (Test-Path (Join-Path $outDir "bin")) {
    New-Item -ItemType Directory -Path $uiDst -Force | Out-Null
    Copy-Item (Join-Path $uiSrc "index.html") $uiDst -Force
    foreach ($sub in @("styles", "scripts")) {
        $sd = Join-Path $uiDst $sub
        New-Item -ItemType Directory -Path $sd -Force | Out-Null
        Copy-Item (Join-Path $uiSrc "$sub\*") $sd -Force
    }
}

Write-Host "Build concluido (Vice Neon 2.0 WebView2 + WinForms Fallback): $outPath" -ForegroundColor Green
