#requires -Version 7.0
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$version = Get-Content -LiteralPath (Join-Path $Destination 'current.txt') -Raw
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw 'Invalid release pointer.' }
Push-Location -LiteralPath (Join-Path $Destination $version)
try { dotnet KeepWarm.dll; if ($LASTEXITCODE) { throw 'Service exited with an error.' } }
finally { Pop-Location }
