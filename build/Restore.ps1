#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$File,
    [Parameter(Mandatory)][ValidatePattern('^[a-z][a-z0-9_]{0,62}$')][string]$NewDatabase,
    [string]$PgBin = $env:PGBIN)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath $File).Path
$create = if ($PgBin) { Join-Path $PgBin 'createdb' } else { 'createdb' }
$restore = if ($PgBin) { Join-Path $PgBin 'pg_restore' } else { 'pg_restore' }
& $restore --list $path | Out-Null
if ($LASTEXITCODE) { throw 'Invalid archive.' }
& $create --no-password --template=template0 $NewDatabase
if ($LASTEXITCODE) { throw 'Could not create a fresh database. Existing databases are never overwritten.' }
& $restore --no-password --single-transaction --no-owner --no-acl --dbname=$NewDatabase $path
if ($LASTEXITCODE) { throw 'Restore failed. Inspect the new database before proceeding.' }
Write-Output "Restored $NewDatabase. Verify it before switching the host."
