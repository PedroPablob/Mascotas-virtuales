param(
    [switch]$Force
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$CharactersRoot = Join-Path $RepoRoot "assets\characters"
New-Item -ItemType Directory -Force -Path $CharactersRoot | Out-Null

$Agents = @(
    "Clippy",
    "Bonzi",
    "Merlin",
    "Peedy",
    "Rover",
    "Genie",
    "Links",
    "Rocky",
    "F1",
    "Genius"
)

$BaseUrl = "https://raw.githubusercontent.com/smore-inc/clippy.js/master/agents"

function Invoke-DownloadWithRetry {
    param(
        [string]$Uri,
        [string]$OutFile,
        [switch]$AsText
    )

    $maxAttempts = 3
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        try {
            if ($AsText) {
                $resp = Invoke-WebRequest -Uri $Uri -UseBasicParsing -TimeoutSec 30
                return $resp.Content
            }
            else {
                Invoke-WebRequest -Uri $Uri -OutFile $OutFile -UseBasicParsing -TimeoutSec 60
                return $true
            }
        }
        catch {
            if ($attempt -eq $maxAttempts) {
                throw
            }
            Start-Sleep -Seconds (2 * $attempt)
        }
    }
}

foreach ($agent in $Agents) {
    Write-Host "=== Procesando $agent ===" -ForegroundColor Cyan
    $agentDir = Join-Path $CharactersRoot $agent
    $soundsDir = Join-Path $agentDir "sounds"
    New-Item -ItemType Directory -Force -Path $agentDir | Out-Null
    New-Item -ItemType Directory -Force -Path $soundsDir | Out-Null

    # 1. map.png
    $mapPath = Join-Path $agentDir "map.png"
    if ($Force -or -not (Test-Path $mapPath) -or ((Get-Item $mapPath).Length -eq 0)) {
        Write-Host "  Descargando map.png..."
        Invoke-DownloadWithRetry -Uri "$BaseUrl/$agent/map.png" -OutFile $mapPath | Out-Null
    }
    else {
        Write-Host "  map.png ya existe (omitido)."
    }

    # 2. agent.js -> agent.json
    $jsonPath = Join-Path $agentDir "agent.json"
    if ($Force -or -not (Test-Path $jsonPath) -or ((Get-Item $jsonPath).Length -eq 0)) {
        Write-Host "  Descargando agent.js -> agent.json..."
        $agentJs = Invoke-DownloadWithRetry -Uri "$BaseUrl/$agent/agent.js" -AsText
        $trimmed = $agentJs.Trim()
        $jsonText = $trimmed -replace '^clippy\.ready\(\s*[''"][^''"]+[''"]\s*,\s*', '' -replace '\)\s*;?\s*$', ''
        # Validate JSON before writing
        $null = $jsonText | ConvertFrom-Json
        [System.IO.File]::WriteAllText($jsonPath, $jsonText, [System.Text.UTF8Encoding]::new($false))
    }
    else {
        Write-Host "  agent.json ya existe (omitido)."
    }

    # 3. sounds-mp3.js -> sounds/*.mp3
    $existingSounds = Get-ChildItem -Path $soundsDir -Filter "*.mp3" -ErrorAction SilentlyContinue
    if ($Force -or -not $existingSounds -or $existingSounds.Count -eq 0) {
        Write-Host "  Descargando sounds-mp3.js..."
        try {
            $soundsJs = Invoke-DownloadWithRetry -Uri "$BaseUrl/$agent/sounds-mp3.js" -AsText
            $matches = [regex]::Matches($soundsJs, "['""]([^'""]+)['""]\s*:\s*['""]data:audio/mpeg;base64,([^'""]+)['""]")
            $count = 0
            foreach ($m in $matches) {
                $soundId = $m.Groups[1].Value
                $b64 = $m.Groups[2].Value
                $safeId = ($soundId -replace '[^a-zA-Z0-9_\-]', '_')
                $bytes = [System.Convert]::FromBase64String($b64)
                $mp3Path = Join-Path $soundsDir "$safeId.mp3"
                [System.IO.File]::WriteAllBytes($mp3Path, $bytes)
                $count++
            }
            Write-Host "  $count sonidos extraidos."
        }
        catch {
            Write-Warning "  No se pudieron descargar sonidos para $agent : $($_.Exception.Message)"
        }
    }
    else {
        Write-Host "  Sonidos ya existen ($($existingSounds.Count) archivos, omitido)."
    }
}

Write-Host "`nDescarga completa en: $CharactersRoot" -ForegroundColor Green
