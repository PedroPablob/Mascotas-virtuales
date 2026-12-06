$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ExePath = Join-Path $RepoRoot "src\MascotaVirtual\bin\Release\net10.0-windows10.0.19041.0\MascotaVirtual.exe"
$BatPath = Join-Path $RepoRoot "Iniciar Mascota Virtual.bat"
$IconPath = Join-Path $RepoRoot "assets\app.ico"
$Desktop = [Environment]::GetFolderPath("DesktopDirectory")
$DesktopLnk = Join-Path $Desktop "Mascota Virtual.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($DesktopLnk)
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
$shortcut.Description = "Mascota Virtual para Windows 11"
$shortcut.Save()

Write-Host "Acceso directo creado en el Escritorio: $DesktopLnk" -ForegroundColor Green
