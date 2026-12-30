using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Detects unguarded record copies that bypass a throwing domain initializer.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RecordGuardAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [_guard];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Check, SyntaxKind.PropertyDeclaration);
    }

    private static void Check(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not PropertyDeclarationSyntax
            {
                Parent: RecordDeclarationSyntax record,
                Initializer.Value: { } expression
            } || !expression.DescendantNodesAndSelf().OfType<ThrowExpressionSyntax>().Any() ||
            context.SemanticModel.GetDeclaredSymbol(record, context.CancellationToken) is not INamedTypeSymbol type ||
            type.ContainingNamespace.ToDisplayString() != "KeepWarm.Models")
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol
                is not IParameterSymbol parameter || !seen.Add(parameter.Name) ||
                !SymbolEqualityComparer.Default.Equals(parameter.ContainingType, type))
            {
                continue;
            }

            var member = type.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault();
            if (member?.SetMethod is not { DeclaredAccessibility: Accessibility.Public, IsInitOnly: true } setter ||
                setter.DeclaringSyntaxReferences.Any(r => r.GetSyntax(context.CancellationToken)
                    is AccessorDeclarationSyntax a && (a.Body != null || a.ExpressionBody != null)))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(_guard, name.GetLocation(), parameter.Name));
        }
    }

    private static readonly DiagnosticDescriptor _guard = new(
        "KW016", "Record copy validation",
        "Keep '{0}' get-only or validate it when copying a record", "KeepWarm",
        DiagnosticSeverity.Error, true);
}
