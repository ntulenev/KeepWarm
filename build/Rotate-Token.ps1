#requires -Version 7.5
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Settings,
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][DateTimeOffset]$Expires,
    [string]$Package = (Join-Path $PSScriptRoot '../artifacts/publish'))
$ErrorActionPreference = 'Stop'
if ($Expires -le [DateTimeOffset]::UtcNow) { throw 'Choose a future expiry.' }
$path = (Resolve-Path -LiteralPath $Settings).Path
$config = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable -DateKind String
$access = $config['Access']
if (!$access['Tokens'].Contains($Name)) { throw 'Choose an existing named token.' }
$generated = dotnet (Join-Path $Package 'KeepWarm.dll') api-key
if ($LASTEXITCODE -or $generated.Count -ne 2) { throw 'Generation failed.' }
$digest = ($generated[1] -split ' = ')[1]
if ($digest -notmatch '^[A-Fa-f0-9]{64}$') { throw 'Unexpected credential format.' }
$access['Tokens'][$Name] = $digest
if (!$access.Contains('Expires')) { $access['Expires'] = @{} }
$access['Expires'][$Name] = $Expires.ToUniversalTime().ToString('o')
$temp = "$path.$([Guid]::NewGuid()).partial"
try {
    [IO.File]::WriteAllText($temp, ($config | ConvertTo-Json -Depth 100))
    if (!$IsWindows) { [IO.File]::SetUnixFileMode($temp,[IO.UnixFileMode]384) }
    [IO.File]::Replace($temp,$path,[System.Management.Automation.Language.NullString]::Value)
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
Write-Output $generated[0]
Write-Output 'Restart the host to activate this token and revoke the old one.'
