# Self-contained Installer for ProxMan
# Always installs from the adjacent .\bundle\ folder (includes ProxMan.exe, sing-box.exe, and Tor Expert Bundle).
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs
    exit
}

$bundleDir = Join-Path $PSScriptRoot 'bundle'
$installDir = "$env:ProgramFiles\ProxMan"

if (-not (Test-Path (Join-Path $bundleDir 'ProxMan.exe'))) {
    Write-Host "ERROR: 'bundle\ProxMan.exe' was not found next to this installer script." -ForegroundColor Red
    Write-Host "Expected folder: $bundleDir" -ForegroundColor Yellow
    Pause
    exit 1
}

Write-Host "Installing ProxMan (with bundled sing-box & Tor) to $installDir ..." -ForegroundColor Cyan

Get-Process -Name 'ProxMan','AetherV2','sing-box','tor' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

Get-ChildItem -Path $bundleDir | Where-Object { $_.Name -ne 'data' } | ForEach-Object {
    Copy-Item -Path $_.FullName -Destination $installDir -Recurse -Force
}

$exePath = Join-Path $installDir 'ProxMan.exe'
$wsh = New-Object -ComObject WScript.Shell

$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ProxMan.lnk'
$sc = $wsh.CreateShortcut($desktopLnk)
$sc.TargetPath = $exePath
$sc.WorkingDirectory = $installDir
$sc.IconLocation = "$exePath,0"
$sc.Description = 'ProxMan — Modern Lightweight Windows Proxy & Chain Client'
$sc.Save()

$startDir = Join-Path ([Environment]::GetFolderPath('CommonStartMenu')) 'Programs'
$startLnk = Join-Path $startDir 'ProxMan.lnk'
$sc2 = $wsh.CreateShortcut($startLnk)
$sc2.TargetPath = $exePath
$sc2.WorkingDirectory = $installDir
$sc2.IconLocation = "$exePath,0"
$sc2.Description = 'ProxMan — Modern Lightweight Windows Proxy & Chain Client'
$sc2.Save()

Write-Host "Installation complete!" -ForegroundColor Green
Write-Host "  Installed to: $installDir"
Write-Host "  Bundled cores: sing-box.exe + Tor Expert Bundle"
Write-Host "  Desktop & Start Menu shortcuts created."

$autoStart = Read-Host "Start ProxMan automatically with Windows? (Y/n)"
if ($autoStart -eq '' -or $autoStart -match '^[Yy]') {
    schtasks.exe /Create /F /TN "ProxMan_AutoStart" /SC ONLOGON /RL HIGHEST /TR "`"$exePath`"" | Out-Null
    Write-Host "  Windows Auto-Startup enabled (Task Scheduler: ProxMan_AutoStart)." -ForegroundColor Green
} else {
    schtasks.exe /Delete /F /TN "ProxMan_AutoStart" 2>$null | Out-Null
    Write-Host "  Windows Auto-Startup skipped." -ForegroundColor Yellow
}

$launch = Read-Host "Launch ProxMan now? (Y/n)"
if ($launch -eq '' -or $launch -match '^[Yy]') {
    Start-Process -FilePath $exePath -WorkingDirectory $installDir
}
