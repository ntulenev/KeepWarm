#requires -Version 7.0
param([string]$MSBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Test-RuleProbe([string]$Project, [string]$Code, [string[]]$Rules) {
    $directory = Join-Path $root "src/$Project"
    $probe = Join-Path $directory "RuleProbe$([guid]::NewGuid().ToString('N')).cs"
    $file = Join-Path $directory "$Project.csproj"
    try {
        Set-Content -LiteralPath $probe -Value $Code
        if ($MSBuild) {
            $lines = & $MSBuild $file -p:Configuration=Release -v:q 2>&1
        } else {
            $lines = dotnet build $file --no-restore -c Release -v:q 2>&1
        }
        if (($LASTEXITCODE -eq 0) -ne ($Rules.Count -eq 0)) { throw "Unexpected result $lines" }
        foreach ($rule in $Rules) {
            if (!($lines -match "error $rule")) { throw "Missing $rule in $lines" }
        }
        Write-Host "$Project passed $Rules"
    } finally { Remove-Item -LiteralPath $probe }
}
$missing = @'
internal sealed class Probe
{
    internal Probe() {}
    public static int Value => 1;
    public static void Act() {}
    /// <summary>Inline property.</summary>
    internal static int Index => 0;
    /// <summary>
    /// Checks the result.
    /// </summary>
    /// <param name="value">Input.</param>
    /// <returns>Result.</returns>
    public static int Read(int value) => value;
}
'@
Test-RuleProbe 'Models' $missing @('KW001')
Test-RuleProbe 'KeepWarm.Tests' $missing @()
Test-RuleProbe 'KeepWarm.Tests' 'interface IFirst {} interface ISecond {}' @('KW006')
Test-RuleProbe 'KeepWarm.Tests' 'class Outer { private class Inner {} }' @('KW006')
Test-RuleProbe 'KeepWarm' @'
using KeepWarm.Security;
/// <summary>Inline type.</summary>
internal sealed class Probe
{
    private const int LIMIT = 9;
    internal Probe(ILogger<Probe>? logger, IConfiguration config, Access service)
    {
        var port = LIMIT + 77;
    }
    internal static void Routes(WebApplication app)
    {
        app.MapGet("/probe", (Access service) => Results.Ok());
    }
    private sealed class Nested {}
}
'@ @('KW001','KW002','KW003','KW004','KW005','KW006','KW007','KW010')
