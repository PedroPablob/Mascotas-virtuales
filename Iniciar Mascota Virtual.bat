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