#requires -Version 7.0
param([string]$MSBuild, [switch]$NoDependencies)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Test-RuleProbe([string]$Project, [string]$Code, [string[]]$Rules) {
    # Negative probes expect a compiler failure. Check the exit code below.
    $PSNativeCommandUseErrorActionPreference = $false
    $directory = Join-Path $root "src/$Project"
    $probe = Join-Path $directory "RuleProbe$([guid]::NewGuid().ToString('N')).cs"
    $file = Join-Path $directory "$Project.csproj"
    try {
        Set-Content -LiteralPath $probe -Value $Code
        # Reuse the freshly built references when running the full release checks.
        $arguments = @()
        if ($NoDependencies) { $arguments += '-p:BuildProjectReferences=false' }
        if ($MSBuild) {
            $lines = & $MSBuild $file -p:Configuration=Release @arguments -v:q 2>&1
        } else {
            $lines = dotnet build $file --no-restore -c Release @arguments -v:q 2>&1
        }
        if (($LASTEXITCODE -eq 0) -ne ($Rules.Count -eq 0)) { throw "Unexpected result $lines" }
        foreach ($rule in $Rules) {
            if (!($lines -match "error $rule")) { throw "Missing $rule in $lines" }
        }
        $number = 0
        $leaf = [regex]::Escape([IO.Path]::GetFileName($probe))
        foreach ($line in ($Code -split "\n")) {
            $number++
            if ($line -match '// expect (KW[0-9]+)') {
                $expected = $Matches[1]
                if ($Rules -contains $expected -and !($lines -match "$leaf\($number,\d+\): error $expected")) {
                    throw "Missing $expected at line $number in $Project. $lines"
                }
            }
        }
        Write-Host "$Project passed $Rules"
    } finally { Remove-Item -LiteralPath $probe }
}
$missing = @'
internal sealed class Probe // expect KW001
{
    internal Probe() {} // expect KW001
    public static int Value => 1; // expect KW001
    public static void Act() {} // expect KW001
    /// <summary>Inline property.</summary>
    internal static int Index => 0;
    /// <summary>
    /// Checks the result.
    /// </summary>
    /// <param name="value">Input.</param>
    /// <returns>Result.</returns>
    public static int Read(int value) => value; // expect KW001
    /// <summary>
    /// Checks the wrong argument name.
    /// </summary>
    /// <param name="other">
    /// Input.
    /// </param>
    public static void WrongName(int value) {} // expect KW001
    /// <summary>
    /// Checks an empty parameter description.
    /// </summary>
    /// <param name="value">
    /// </param>
    public static void EmptyDescription(int value) {} // expect KW001
    /// <summary>
    /// Checks an omitted parameter.
    /// </summary>
    public static void MissingParameter(int value) {} // expect KW001
    /// <summary>
    /// A description that deliberately exceeds the configured maximum width of ninety columns.
    /// </summary>
    public static void TooWide() {} // expect KW001
  /// <summary>
  /// Checks indentation.
  /// </summary>
    public static void Misaligned() {} // expect KW001
}
'@
Test-RuleProbe 'Models' $missing @('KW001')
Test-RuleProbe 'KeepWarm.Tests' $missing @()
Test-RuleProbe 'Models' @'
/// <summary>
/// Accepts valid documentation and an inherited contract.
/// </summary>
internal sealed class Probe : System.IDisposable
{
    /// <summary>
    /// Returns the input.
    /// </summary>
    /// <param name="value">
    /// Supplied input.
    /// </param>
    public static int Read(int value) => value;

    private static DateTimeOffset Stamp(TimeProvider clock) => clock.GetUtcNow();
    private static Task PauseAsync(TimeProvider clock, CancellationToken token) =>
        Task.Delay(TimeSpan.FromSeconds(1), clock, token);

    private static (int Value, bool Valid) Inspect(int value) => (value, true);

    /// <inheritdoc/>
    public void Dispose() {}
}
'@ @()
Test-RuleProbe 'KeepWarm.Tests' @'
using Microsoft.Extensions.DependencyInjection;

namespace KeepWarm.Abstractions.Ports;

internal interface IResultProbe
{
    Task<string> LookupAsync(Guid id); // expect KW012
    void Authenticate(string login); // expect KW012
    Task<IReadOnlyList<Dictionary<string, int>>> GroupAsync(); // expect KW012
    Task<IReadOnlyDictionary<long, KeepWarm.Models.JobName>> RawKeysAsync(); // expect KW012
    int Timeout { get; } // expect KW012
    Task<List<KeepWarm.Models.JobId>> MutableAsync(); // expect KW013
    static object Factory(IServiceProvider provider) =>
        provider.GetRequiredService<KeepWarm.Logic.History>(); // expect KW010
    (long Count, DateTimeOffset Cutoff) Preview(); // expect KW011
    Task<(int Code, bool Passed)> CheckAsync(); // expect KW011
    ValueTask<IReadOnlyList<Tuple<int, string>[]>> ReadAsync(); // expect KW011
    Dictionary<string, ValueTuple<int, int>?> Samples { get; } // expect KW011
}
'@ @('KW010','KW011','KW012','KW013')
Test-RuleProbe 'KeepWarm.Tests' @'
using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KeepWarm.Routing;

internal static class ValidRoutes
{
    internal static object Response(JobId id) => new { Nested = new { id.Value } };

    internal static void Register(WebApplication app)
    {
        app.MapGet("/allowed", (HttpContext http) =>
        {
            _ = http.RequestServices.GetRequiredService<IHistory>();
            return Results.Ok(Response(new JobId(Guid.NewGuid())));
        });
    }
}
'@ @()
Test-RuleProbe 'KeepWarm.Tests' @'
namespace KeepWarm.Models;

internal sealed record NestedSnapshot(string JobName, string[] Login); // expect KW012
internal sealed class Mutation // expect KW006
{
    public int Count { get; set; } // expect KW013
    public System.Text.Json.JsonDocument Json { get; } = null!; // expect KW014
    public System.Net.Http.HttpClient Client { get; } = null!; // expect KW014
    public IServiceProvider Services { get; } = null!; // expect KW014
    public Microsoft.Extensions.Configuration.IConfiguration Options { get; } = null!; // expect KW014
    public Npgsql.NpgsqlConnection Connection { get; } = null!; // expect KW014
    public JobId[] Ids { get; init; } = []; // expect KW013
    public System.Collections.Immutable.ImmutableArray<List<JobId>> Groups { get; init; } // expect KW013
}
internal sealed class Outer
{
    private sealed class Inner {} // expect KW006
}
'@ @('KW006','KW012','KW013','KW014')
Test-RuleProbe 'KeepWarm.Tests' @'
using System.Collections.Immutable;
using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

internal interface IMetricProbe
{
    Task<ImmutableDictionary<JobId, JobName>> ReadAsync(CancellationToken token);
    Task<long> CountAsync(DateTimeOffset from, bool enabled);
    int Pending { get; }
    Task<IReadOnlyDictionary<JobId, long>> CountsAsync(CancellationToken token);
}
'@ @()
Test-RuleProbe 'KeepWarm' @'
using KeepWarm.Security;
using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>Inline type.</summary>
internal sealed class Probe
{
    public JobId DomainValue { get; }
    public Task<(int, int)> ReadAsync() => throw new NotImplementedException(); // expect KW011
    private const int LIMIT = 9;
    internal Probe(ILogger<Probe>? logger, IConfiguration config, Access service)
    {
        var port = LIMIT + 77;
    }
    private static object Wrapped() => new { Nested = new { Job = new JobId(Guid.Empty) } }; // expect KW009
    private static Task<object> Deferred() => Task.FromResult<object>(new JobId(Guid.Empty)); // expect KW009
    internal static void Routes(WebApplication app)
    {
        app.MapGet("/probe", (Access service) => Results.Ok());
        app.MapGet("/model", () => Results.Ok(new { Id = new JobId(Guid.Empty) })); // expect KW009
        app.MapGet("/indirect", (HttpContext http) =>
        {
            _ = http.RequestServices.GetRequiredService<KeepWarm.Abstractions.Ports.IArchive>(); // expect KW007
            _ = http.RequestServices.GetService(typeof(KeepWarm.Abstractions.Ports.IArchive)); // expect KW007
            return Results.Ok(Wrapped());
        });
        _ = app.Services.GetRequiredService<Access>(); // expect KW010
    }
    private sealed class Nested {}
    private static void UndeclaredTime(CancellationTokenSource cancellation)
    {
        _ = DateTimeOffset.UtcNow; // expect KW015
        _ = DateTime.Now; // expect KW015
        _ = TimeProvider.System.GetUtcNow(); // expect KW015
        _ = Task.Delay(TimeSpan.Zero); // expect KW015
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1)); // expect KW015
        using var timeout = new CancellationTokenSource(TimeSpan.Zero); // expect KW015
        cancellation.CancelAfter(TimeSpan.Zero); // expect KW015
    }
}
'@ @('KW001','KW002','KW003','KW004','KW005','KW006','KW007','KW008','KW009','KW010','KW011','KW015')

Test-RuleProbe 'KeepWarm.Tests' @'
using KeepWarm.Abstractions.Application;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal static class ContractProbe
{
    internal static bool Swapped(IAccess access, AdminLogin login, AgentName agent,
        ApiToken token, JobId job, RunId run) =>
        access.Verify(login, token) || access.Allows(login, AgentGrant.Read)
        || login == agent || job == run;
}
'@ @('CS1503','CS0019')
Test-RuleProbe 'KeepWarm.Tests' @'
namespace KeepWarm.Models;

internal sealed record UncheckedBounds(int First, int Last)
{
    public int Last { get; } = Last >= First ? Last : throw new ArgumentOutOfRangeException(); // expect KW016
}
'@ @('KW016')
Test-RuleProbe 'KeepWarm.Tests' @'
namespace KeepWarm.Models;

internal sealed record FixedBounds(int First, int Last)
{
    public int First { get; } = First;
    public int Last { get; } = Last >= First ? Last : throw new ArgumentOutOfRangeException();
}
'@ @()
