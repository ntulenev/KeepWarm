#requires -Version 7.0
# Check the production assemblies in a local Microsoft Code Coverage report.
[CmdletBinding()]
param([string]$Report)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$minimumLines = 90
$minimumBranches = 85

if (!$Report) {
    $directory = Join-Path $PSScriptRoot '../artifacts/coverage/full'
    $latest = Get-ChildItem -LiteralPath $directory -Filter '*.cobertura.xml' -Recurse -File |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if (!$latest) { throw 'Run node tests/e2e/coverage.js first.' }
    $Report = $latest.FullName
}

[xml]$coverage = Get-Content -LiteralPath $Report -Raw
$totals = @{ Lines = 0; Hit = 0; Branches = 0; Covered = 0 }
foreach ($package in $coverage.SelectNodes('/coverage/packages/package')) {
    $name = $package.GetAttribute('name')
    if ($name -notmatch '^KeepWarm(\.|$)' -or $name -match '\.Tests(\.|$)') { continue }
    # Method-level line elements duplicate those recorded on their containing class.
    foreach ($line in $package.SelectNodes('classes/class/lines/line')) {
        $totals.Lines++
        if ([int]$line.GetAttribute('hits') -gt 0) { $totals.Hit++ }
        if ($line.GetAttribute('branch') -eq 'true') {
            if ($line.GetAttribute('condition-coverage') -notmatch '\((\d+)/(\d+)\)') {
                throw "Missing condition counts in $name."
            }
            $totals.Covered += [int]$Matches[1]
            $totals.Branches += [int]$Matches[2]
        }
    }
}

if (!$totals.Lines -or !$totals.Branches) { throw 'No production line or branch data.' }
$lines = 100 * $totals.Hit / $totals.Lines
$branches = 100 * $totals.Covered / $totals.Branches
"Production lines {0}/{1} ({2:F2}%)" -f $totals.Hit, $totals.Lines, $lines
"Production branches {0}/{1} ({2:F2}%)" -f $totals.Covered, $totals.Branches, $branches
if ($lines -lt $minimumLines -or $branches -lt $minimumBranches) {
    throw "Required production coverage is $minimumLines% of lines and $minimumBranches% of branches."
}
