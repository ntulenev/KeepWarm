#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Settings,
    [string]$Package = (Join-Path $PSScriptRoot '../artifacts/publish'),
    [string]$UpgradeBackup)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Destination, $PWD.Path)
$source = (Resolve-Path -LiteralPath $Package).Path
$config = (Resolve-Path -LiteralPath $Settings).Path
$pointer = Join-Path $root 'current.txt'
$version = (Get-Item -LiteralPath (Join-Path $source 'KeepWarm.dll')).VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw 'Invalid build version.' }
$release = Join-Path $root $version
if (Test-Path -LiteralPath $release) { throw 'That release already exists.' }
if (Test-Path -LiteralPath (Join-Path $source 'appsettings.json')) { throw 'Use a clean publish output.' }
if (!(Get-Content -LiteralPath $config -Raw | Test-Json)) { throw 'Invalid settings.' }
if (Test-Path -LiteralPath $pointer) {
    if (!$UpgradeBackup) { throw 'Stop the previous host and provide a new -UpgradeBackup path.' }
    & (Join-Path $PSScriptRoot 'Backup.ps1') -File $UpgradeBackup
}
New-Item -ItemType Directory -Force -Path $root | Out-Null
Copy-Item -LiteralPath $source -Destination $release -Recurse
Copy-Item -LiteralPath $config -Destination (Join-Path $release 'appsettings.json')
$temp = "$pointer.$([Guid]::NewGuid())"
[IO.File]::WriteAllText($temp, $version)
[IO.File]::Move($temp, $pointer, $true)
Write-Output "Selected $release. Start with build/Run.ps1 -Destination '$root'."
