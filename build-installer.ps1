$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# Verzió kiolvasása a .csproj fájlból
[xml]$csproj = Get-Content "QnosCleaner\QnosCleaner.csproj"
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { $version = "1.0.0" }

Write-Host "==> QnosCleaner v$version publikálása..." -ForegroundColor Cyan
dotnet publish "QnosCleaner\QnosCleaner.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -o "publish_build"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Inno Setup (ISCC.exe) keresése
$iscc = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $iscc) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if (-not $iscc) {
    Write-Error "Az Inno Setup 6 (ISCC.exe) nem található. Telepítsd: winget install JRSoftware.InnoSetup"
    exit 1
}

Write-Host "==> Telepítő készítése (Inno Setup)..." -ForegroundColor Cyan
& $iscc "/DAppVersion=$version" "installer.iss"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> Kész: installer\QnosCleanerSetup.exe" -ForegroundColor Green
