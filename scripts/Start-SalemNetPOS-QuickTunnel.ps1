$ErrorActionPreference = 'Stop'
$cloudflared = 'C:\Program Files (x86)\cloudflared\cloudflared.exe'
$logDirectory = 'C:\ProgramData\SalemNetPOS'
$logFile = Join-Path $logDirectory 'quick-tunnel.log'

New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
if (-not (Test-Path $cloudflared)) {
    throw "cloudflared.exe غير موجود في: $cloudflared"
}

Add-Content -Path $logFile -Value "`n[$(Get-Date -Format o)] Starting Quick Tunnel to http://localhost:5112"
$ErrorActionPreference = 'Continue'
& $cloudflared tunnel --no-autoupdate --url http://localhost:5112 2>&1 |
    ForEach-Object { Add-Content -Path $logFile -Value ([string]$_) }
