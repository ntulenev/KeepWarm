#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$File, [string]$PgBin = $env:PGBIN)
$ErrorActionPreference = 'Stop'
if (!$env:PGDATABASE) { throw 'Set PGDATABASE for the source database.' }
$path = [IO.Path]::GetFullPath($File, $PWD.Path)
$dump = if ($PgBin) { Join-Path $PgBin 'pg_dump' } else { 'pg_dump' }
$check = if ($PgBin) { Join-Path $PgBin 'pg_restore' } else { 'pg_restore' }
$partial = "$path.$([Guid]::NewGuid()).partial"
if (Test-Path -LiteralPath $path) { throw 'Choose a new backup file.' }
& $dump --no-password --format=custom --file=$partial
if ($LASTEXITCODE) { throw 'Backup failed. Review any partial file.' }
& $check --list $partial | Out-Null
if ($LASTEXITCODE) { throw 'Archive validation failed.' }
[IO.File]::Move($partial, $path)
Write-Output "Validated backup at $path"
