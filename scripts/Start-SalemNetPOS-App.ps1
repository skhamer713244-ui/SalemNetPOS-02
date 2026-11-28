$ErrorActionPreference = 'Stop'
$appDirectory = 'C:\Users\Saleh\source\repos\SalemNetPOS-02\SalemNetPOS-02\bin\Release\net10.0'
$appDll = Join-Path $appDirectory 'SalemNetPOS-02.dll'
$logDirectory = 'C:\ProgramData\SalemNetPOS'
$stdoutFile = Join-Path $logDirectory 'app.stdout.log'
$stderrFile = Join-Path $logDirectory 'app.stderr.log'

New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
if (-not (Test-Path $appDll)) { throw "Application DLL not found: $appDll" }

Set-Location $appDirectory
& 'dotnet.exe' $appDll --urls 'http://0.0.0.0:5112' 1>> $stdoutFile 2>> $stderrFile
