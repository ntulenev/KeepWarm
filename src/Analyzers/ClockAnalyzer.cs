using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace KeepWarm.Analyzers;

/// <summary>
/// Requires the service clock for wall time, elapsed time and deadlines.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClockAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_clock];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            _ = options.TryGetValue("build_property.IsTestProject", out var test);
            if (bool.TryParse(test, out var tests) && tests)
            {
                return;
            }

            start.RegisterOperationAction(Check, OperationKind.PropertyReference,
                OperationKind.Invocation, OperationKind.ObjectCreation);
        });
    }

    private static void Check(OperationAnalysisContext context)
    {
        var uncontrolled = context.Operation switch
        {
            IPropertyReferenceOperation property => DirectClock(property.Property,
                context.ContainingSymbol.ContainingType),
            IInvocationOperation call => Uncontrolled(call.TargetMethod),
            IObjectCreationOperation { Constructor: { } constructor } =>
                Uncontrolled(constructor),
            _ => false
        };
        if (uncontrolled)
        {
            context.ReportDiagnostic(Diagnostic.Create(_clock,
                context.Operation.Syntax.GetLocation()));
        }
    }

    private static bool DirectClock(IPropertySymbol property, INamedTypeSymbol? owner)
    {
        if (property.Name == "System" &&
            property.ContainingType.ToDisplayString() == "System.TimeProvider")
        {
            return owner?.ToDisplayString() != "KeepWarm.Hosting.Composition";
        }

        return property.Name is "Now" or "UtcNow" or "Today" &&
            property.ContainingType.ToDisplayString() is "System.DateTime" or
                "System.DateTimeOffset";
    }

    private static bool Uncontrolled(IMethodSymbol method)
    {
        if (method.Parameters.Any(p => p.Type.ToDisplayString() == "System.TimeProvider"))
        {
            return false;
        }

        return method.ContainingType?.ToDisplayString() switch
        {
            "System.Threading.Tasks.Task" => method.Name == "Delay" ||
                (method.Name == "WaitAsync" && method.Parameters.Any(p =>
                    p.Type.ToDisplayString() == "System.TimeSpan")),
            "System.Threading.Thread" => method.Name == "Sleep",
            "System.Threading.CancellationTokenSource" => method.Name == "CancelAfter" ||
                (method.MethodKind == MethodKind.Constructor && method.Parameters.Length != 0),
            "System.Threading.PeriodicTimer" or "System.Threading.Timer" or
                "System.Timers.Timer" => method.MethodKind == MethodKind.Constructor,
            _ => false
        };
    }

    private static readonly DiagnosticDescriptor _clock = new(
        "KW015", "Deterministic time", "Use the injected TimeProvider for time and timers",
        "KeepWarm", DiagnosticSeverity.Error, true);
}
