param(
    [string]$Version = '1.0',
    [string]$OutDir = '',
    [switch]$SkipBuild
)

# ============================================================
#  AndroidRemote packaging script
#  Calls build.ps1, then collects exe + README + icon into
#  dist\AndroidRemote-v<version>\ and compresses it to a zip.
#
#  Usage:
#    powershell -ExecutionPolicy Bypass -File .\package.ps1
#    powershell -ExecutionPolicy Bypass -File .\package.ps1 -Version 1.1
#    powershell -ExecutionPolicy Bypass -File .\package.ps1 -OutDir 'D:\release'
#    powershell -ExecutionPolicy Bypass -File .\package.ps1 -SkipBuild
#
#  NOTE: keep this file ASCII-only. Windows PowerShell 5.1 reads
#  scripts using the system ANSI codepage unless a BOM is present,
#  so non-ASCII text here would break parsing.
# ============================================================

$ErrorActionPreference = 'Stop'

$srcDir = $PSScriptRoot
$projectRoot = Split-Path -Parent $srcDir

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $projectRoot 'dist'
}

$pkgName = ('AndroidRemote-v{0}-win-x64' -f $Version)
$stageDir = Join-Path $OutDir $pkgName
$zipPath = Join-Path $OutDir ($pkgName + '.zip')

Write-Host '========================================' -ForegroundColor Cyan
Write-Host (" AndroidRemote packaging  version: {0}" -f $Version) -ForegroundColor Cyan
Write-Host (" output dir: {0}" -f $OutDir) -ForegroundColor Cyan
Write-Host '========================================' -ForegroundColor Cyan

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# Clean previous staging folder and zip
if (Test-Path $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
if (Test-Path $zipPath)  { Remove-Item -LiteralPath $zipPath -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

# ------------------------------------------------------------
# 1) Build (output to the staging folder to avoid file locks)
# ------------------------------------------------------------
$stagedExe = Join-Path $stageDir 'AndroidRemote.exe'
if ($SkipBuild) {
    $builtExe = Join-Path $projectRoot 'AndroidRemote.exe'
    if (-not (Test-Path $builtExe)) {
        throw "SkipBuild set but existing exe not found: $builtExe"
    }
    Copy-Item -LiteralPath $builtExe -Destination $stagedExe -Force
    Write-Host 'Skipped build; copied existing exe to staging.' -ForegroundColor Yellow
}
else {
    $running = Get-Process -Name 'AndroidRemote' -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host 'AndroidRemote is running. This script builds to a separate folder,' -ForegroundColor Yellow
        Write-Host 'so it is usually unaffected. To overwrite the root exe, exit from the tray first.' -ForegroundColor Yellow
    }

    $buildScript = Join-Path $srcDir 'build.ps1'
    if (-not (Test-Path $buildScript)) {
        throw "Build script not found: $buildScript"
    }
    Write-Host 'Building...' -ForegroundColor Cyan
    & $buildScript -OutputPath $stagedExe
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $stagedExe)) {
        throw "Build failed, exe not produced: $stagedExe"
    }
}

# ------------------------------------------------------------
# 2) Attach docs and resources
# ------------------------------------------------------------
$copied = @()
foreach ($name in @('README.md', 'LICENSE', 'LICENSE.txt')) {
    $src = Join-Path $srcDir $name
    if (Test-Path $src) {
        Copy-Item -LiteralPath $src -Destination $stageDir -Force
        $copied += $name
    }
}
$icon = Join-Path $srcDir 'app-logo.png'
if (Test-Path $icon) {
    Copy-Item -LiteralPath $icon -Destination (Join-Path $stageDir 'app-logo.png') -Force
    $copied += 'app-logo.png'
}

# Generate a simple version note
$versionFile = Join-Path $stageDir 'VERSION.txt'
$sizeMb = [math]::Round((Get-Item $stagedExe).Length / 1MB, 2)
@"
AndroidRemote
Version: $Version
Built: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
Executable: AndroidRemote.exe ($sizeMb MB)
Embedded runtime: scrcpy 3.3.4 / ADB
Included files: $($copied -join ', ')
"@ | Set-Content -LiteralPath $versionFile -Encoding UTF8

# ------------------------------------------------------------
# 3) Compress to zip
# ------------------------------------------------------------
Write-Host 'Compressing release package...' -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -Force

# ------------------------------------------------------------
# 4) Summary
# ------------------------------------------------------------
Write-Host ''
Write-Host '========================================' -ForegroundColor Green
Write-Host ' Packaging complete' -ForegroundColor Green
Write-Host '========================================' -ForegroundColor Green
Write-Host (" Folder: {0}" -f $stageDir)
Write-Host (" Zip: {0}  ({1:N2} MB)" -f $zipPath, ((Get-Item $zipPath).Length / 1MB))
Write-Host ''
Write-Host 'Package contents:' -ForegroundColor Cyan
Get-ChildItem -LiteralPath $stageDir | ForEach-Object {
    Write-Host ("   - {0}" -f $_.Name)
}
