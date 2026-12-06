$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$AssetsDir = Join-Path $RepoRoot "assets"
$IconPath = Join-Path $AssetsDir "app.ico"
$ClippyMap = Join-Path $AssetsDir "characters\Clippy\map.png"
$ExePath = Join-Path $RepoRoot "src\MascotaVirtual\bin\Release\net10.0-windows10.0.19041.0\MascotaVirtual.exe"

Add-Type -AssemblyName System.Drawing

# 1. Generate 64x64 transparent ICO from Clippy frame 0 (PNG-wrapped ICO)
if (Test-Path $ClippyMap) {
    $srcImg = [System.Drawing.Image]::FromFile($ClippyMap)
    $bmp = New-Object System.Drawing.Bitmap 64, 64
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    # Clippy frame size is 124x93; center inside 64x64 canvas
    $srcRect = New-Object System.Drawing.Rectangle 0, 0, 124, 93
    $destRect = New-Object System.Drawing.Rectangle 0, 8, 64, 48
    $g.DrawImage($srcImg, $destRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    $srcImg.Dispose()

    $pngStream = New-Object System.IO.MemoryStream
    $bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngBytes = $pngStream.ToArray()
    $pngStream.Dispose()

    $icoStream = New-Object System.IO.FileStream $IconPath, ([System.IO.FileMode]::Create)
    $bw = New-Object System.IO.BinaryWriter $icoStream
    # ICONDIR header (6 bytes)
    $bw.Write([uint16]0)        # Reserved
    $bw.Write([uint16]1)        # Type: 1 = Icon
    $bw.Write([uint16]1)        # Image count
    # ICONDIRENTRY (16 bytes)
    $bw.Write([byte]64)         # Width
    $bw.Write([byte]64)         # Height
    $bw.Write([byte]0)          # Color count
    $bw.Write([byte]0)          # Reserved
    $bw.Write([uint16]1)        # Planes
    $bw.Write([uint16]32)       # BitCount
    $bw.Write([uint32]$pngBytes.Length)
    $bw.Write([uint32]22)       # Offset (6 + 16)
    $bw.Write($pngBytes)
    $bw.Close()
    $icoStream.Close()
    Write-Host "Icono generado: $IconPath" -ForegroundColor Green
}

# 2. Create Iniciar Mascota Virtual.bat in repo root
$BatPath = Join-Path $RepoRoot "Iniciar Mascota Virtual.bat"
$BatContent = @"
@echo off
setlocal
cd /d "%~dp0"
set "EXE=src\MascotaVirtual\bin\Release\net10.0-windows10.0.19041.0\MascotaVirtual.exe"
if not exist "%EXE%" (
    echo Compilando Mascota Virtual por primera vez...
    dotnet build src\MascotaVirtual\MascotaVirtual.csproj -c Release
    if errorlevel 1 (
        echo Error al compilar Mascota Virtual.
        pause
        exit /b 1
    )
)
start "" "%EXE%"
"@
[System.IO.File]::WriteAllText($BatPath, $BatContent, [System.Text.Encoding]::ASCII)
Write-Host "Lanzador .bat creado: $BatPath" -ForegroundColor Green

# 3. Create Mascota Virtual.lnk in repo root
$RootLnkPath = Join-Path $RepoRoot "Mascota Virtual.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($RootLnkPath)
if (Test-Path $ExePath) {
    $shortcut.TargetPath = $ExePath
    $shortcut.WorkingDirectory = Split-Path -Parent $ExePath
}
else {
    $shortcut.TargetPath = $BatPath
    $shortcut.WorkingDirectory = $RepoRoot
}
if (Test-Path $IconPath) {
    $shortcut.IconLocation = $IconPath
}
$shortcut.Description = "Iniciar Mascota Virtual para Windows 11"
$shortcut.Save()
Write-Host "Acceso directo creado: $RootLnkPath" -ForegroundColor Green
