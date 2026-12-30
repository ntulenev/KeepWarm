using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace KeepWarm.Analyzers;

/// <summary>
/// Requires service interfaces in constructors and service provider lookups.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_services];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(Services, SymbolKind.Method);
        context.RegisterOperationAction(Resolution, OperationKind.Invocation);
    }

    private static void Services(SymbolAnalysisContext context)
    {
        if (context.Symbol is not IMethodSymbol
            { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: false } ctor)
        {
            return;
        }

        foreach (var parameter in ctor.Parameters)
        {
            var type = parameter.Type;
            if (IsConcrete(type))
            {
                context.ReportDiagnostic(Diagnostic.Create(_services,
                    parameter.Locations.FirstOrDefault(), "Inject a service interface."));
            }
        }
    }

    private static void Resolution(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (ResolvedService(call) is { } type && IsConcrete(type))
        {
            context.ReportDiagnostic(Diagnostic.Create(_services,
                call.Syntax.GetLocation(), "Resolve a service interface."));
        }
    }

    private static bool IsConcrete(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return IsConcrete(array.ElementType);
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns is "System.Collections.Generic" or "System")
        {
            return named.TypeArguments.Any(IsConcrete);
        }

        return type.TypeKind == TypeKind.Class && !type.IsRecord &&
            ns.StartsWith("KeepWarm.", StringComparison.Ordinal) &&
            ns != "KeepWarm.Models" && ns != "KeepWarm.Transport" &&
            !ns.StartsWith("KeepWarm.Models.", StringComparison.Ordinal) &&
            !ns.StartsWith("KeepWarm.Transport.", StringComparison.Ordinal);
    }

    /// <summary>
    /// Identifies generic, keyed and runtime type lookups in the DI container.
    /// </summary>
    /// <param name="call">
    /// Invocation to inspect.
    /// </param>
    internal static ITypeSymbol? ResolvedService(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (method.Name is not ("GetService" or "GetRequiredService" or "GetServices"
            or "GetKeyedService" or "GetRequiredKeyedService" or "GetKeyedServices") ||
            (method.ContainingNamespace.ToDisplayString() !=
                "Microsoft.Extensions.DependencyInjection" &&
            method.ContainingType?.ToDisplayString() != "System.IServiceProvider"))
        {
            return null;
        }

        return method.TypeArguments.FirstOrDefault() ??
            call.Arguments.Select(a => a.Value).OfType<ITypeOfOperation>()
                .FirstOrDefault()?.TypeOperand;
    }

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "KeepWarm", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor _services =
        Rule("KW010", "Service dependency");
}
