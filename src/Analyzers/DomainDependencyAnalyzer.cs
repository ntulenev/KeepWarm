using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Keeps host, protocol and persistence types outside the domain and application core.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DomainDependencyAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_dependency];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Check, SyntaxKind.IdentifierName,
            SyntaxKind.GenericName);
    }

    private static void Check(SyntaxNodeAnalysisContext context)
    {
        if (!IsCore(context))
        {
            return;
        }

        var symbol = context.SemanticModel.GetSymbolInfo(context.Node,
            context.CancellationToken).Symbol;
        var type = symbol switch
        {
            INamedTypeSymbol named => named,
            IAliasSymbol { Target: INamedTypeSymbol target } => target,
            IMethodSymbol method => method.ContainingType,
            IPropertySymbol property => property.ContainingType,
            _ => null
        };
        if (type?.ContainingNamespace is not { } space)
        {
            return;
        }

        var ns = space.ToDisplayString();
        if (type.ToDisplayString() == "System.IServiceProvider" ||
            _forbidden.Any(prefix => ns == prefix ||
                ns.StartsWith(prefix + ".", StringComparison.Ordinal)))
        {
            context.ReportDiagnostic(Diagnostic.Create(_dependency,
                context.Node.GetLocation(), type.Name));
        }
    }

    private static bool IsCore(SyntaxNodeAnalysisContext context)
    {
        if (context.Compilation.AssemblyName is "KeepWarm.Models" or "KeepWarm.Logic")
        {
            return true;
        }

        var ns = context.ContainingSymbol?.ContainingNamespace?.ToDisplayString();
        return ns is "KeepWarm.Models" or "KeepWarm.Logic" ||
            ns?.StartsWith("KeepWarm.Models.", StringComparison.Ordinal) == true ||
            ns?.StartsWith("KeepWarm.Logic.", StringComparison.Ordinal) == true;
    }

    private static readonly string[] _forbidden =
    [
        "Microsoft.AspNetCore", "Microsoft.Extensions.Configuration",
        "Microsoft.Extensions.Hosting", "Microsoft.Extensions.DependencyInjection",
        "Microsoft.EntityFrameworkCore", "System.Net.Http", "System.Net.Mail",
        "System.Text.Json", "Newtonsoft.Json", "System.Data", "Npgsql",
        "Microsoft.Data.SqlClient", "KeepWarm.Hosting", "KeepWarm.Persistence",
        "KeepWarm.Transport", "KeepWarm.Outbound", "KeepWarm.Routing"
    ];
    private static readonly DiagnosticDescriptor _dependency = new(
        "KW014", "Domain dependencies", "Keep '{0}' in a host or infrastructure adapter",
        "KeepWarm", DiagnosticSeverity.Error, true);
}
