using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Requires named results for public methods, properties and interface contracts.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NamedResultAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [_namedResult];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(CheckResult, SymbolKind.Method, SymbolKind.Property);
    }

    private static void CheckResult(SymbolAnalysisContext context)
    {
        var member = context.Symbol;
        if (member.IsImplicitlyDeclared || member.DeclaredAccessibility != Accessibility.Public)
        {
            return;
        }

        var result = member switch
        {
            IMethodSymbol { AssociatedSymbol: null } method => method.ReturnType,
            IPropertySymbol { GetMethod.DeclaredAccessibility: Accessibility.Public } property => property.Type,
            _ => null
        };
        if (result != null && ContainsTuple(result))
        {
            context.ReportDiagnostic(Diagnostic.Create(_namedResult,
                member.Locations.FirstOrDefault(), member.Name));
        }
    }

    private static bool ContainsTuple(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => ContainsTuple(array.ElementType),
        INamedTypeSymbol named => named.IsTupleType ||
            (named.Name is "Tuple" or "ValueTuple" &&
                named.ContainingNamespace?.ToDisplayString() == "System") ||
            named.TypeArguments.Any(ContainsTuple),
        _ => false
    };

    private static readonly DiagnosticDescriptor _namedResult = new(
        "KW011", "Named public result",
        "Replace the tuple returned by '{0}' with a named result type",
        "KeepWarm", DiagnosticSeverity.Error, true);
}
