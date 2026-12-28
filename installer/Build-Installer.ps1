# Compiles ProxMan-Setup-v<version>.exe using Inno Setup 6 (ISCC.exe)
# Reads ONLY from installer\bundle\ and installer\assets\ (100% self-contained).
param(
    [switch]$SyncFromRelease
)

$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
$issPath   = Join-Path $scriptDir 'ProxMan.iss'
$bundleDir = Join-Path $scriptDir 'bundle'

if ($SyncFromRelease) {
    $releaseDir = Join-Path (Split-Path $scriptDir -Parent) 'src\AetherV2\bin\Release\net8.0-windows'
    if (-not (Test-Path (Join-Path $releaseDir 'ProxMan.exe'))) {
        throw "Release build not found at: $releaseDir"
    }
    Write-Host "Syncing app binaries from Release build into installer\bundle\ ..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $bundleDir | Out-Null
    Get-ChildItem -Path $releaseDir -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination $bundleDir -Force
    }
}

# Verify required bundled files exist
$required = @(
    'ProxMan.exe',
    'ProxMan.dll',
    'bin\sing-box.exe',
    'bin\tor\tor\tor.exe',
    'bin\tor\data\geoip',
    'bin\tor\data\geoip6'
)
foreach ($rel in $required) {
    $p = Join-Path $bundleDir $rel
    if (-not (Test-Path $p)) {
        throw "Missing required bundle file: $p"
    }
}

# Locate ISCC.exe
$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Install it with: winget install JRSoftware.InnoSetup"
}

Write-Host "Using Inno Setup Compiler: $iscc" -ForegroundColor Cyan
Write-Host "Compiling $issPath ..." -ForegroundColor Cyan

& $iscc $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed with exit code $LASTEXITCODE"
}

$outputDir = Join-Path $scriptDir 'output'
$setupExe = Get-ChildItem -Path $outputDir -Filter 'ProxMan-Setup-*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($setupExe) {
    $sizeMb = [Math]::Round($setupExe.Length / 1MB, 2)
    Write-Host "`nSUCCESS: $($setupExe.FullName) ($sizeMb MB)" -ForegroundColor Green
}
