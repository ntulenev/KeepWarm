using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Rejects mutable members in domain snapshots and public ports.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SnapshotAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_immutable];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(Check, SymbolKind.Method, SymbolKind.Property,
            SymbolKind.Field);
    }

    private static void Check(SymbolAnalysisContext context)
    {
        var member = context.Symbol;
        if (member.DeclaredAccessibility != Accessibility.Public ||
            member.IsImplicitlyDeclared)
        {
            return;
        }

        var ns = member.ContainingNamespace.ToDisplayString();
        var model = ns == "KeepWarm.Models" ||
            ns.StartsWith("KeepWarm.Models.", StringComparison.Ordinal);
        if (!model && ns != "KeepWarm.Abstractions" &&
            !ns.StartsWith("KeepWarm.Abstractions.", StringComparison.Ordinal))
        {
            return;
        }

        switch (member)
        {
            case IPropertySymbol property:
                Inspect(property, property.Type, property.SetMethod is
                { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false });
                break;
            case IFieldSymbol field:
                Inspect(field, field.Type, !field.IsConst && !field.IsReadOnly);
                break;
            case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                Inspect(method, method.ReturnType, false);
                if (!model)
                {
                    foreach (var parameter in method.Parameters)
                    {
                        Inspect(parameter, parameter.Type, false);
                    }
                }
                break;
            default:
                return;
        }

        void Inspect(ISymbol symbol, ITypeSymbol type, bool writable)
        {
            if (writable || Mutable(type))
            {
                context.ReportDiagnostic(Diagnostic.Create(_immutable,
                    symbol.Locations.FirstOrDefault(), symbol.Name));
            }
        }
    }

    private static bool Mutable(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol)
        {
            return true;
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var ns = named.ContainingNamespace?.ToDisplayString();
        return (ns is "System.Collections" or "System.Collections.Generic" or
            "System.Collections.ObjectModel" or "System.Collections.Concurrent" &&
            named.Name is "List" or "Dictionary" or "IList" or "ICollection" or
                "IDictionary" or "ISet" or "HashSet" or "SortedSet" or "SortedList" or
                "SortedDictionary" or "Queue" or "Stack" or "Collection" or
                "ObservableCollection" or "ConcurrentDictionary" or "ConcurrentBag"
                or "ConcurrentQueue" or "ConcurrentStack" or "ArrayList") ||
            named.TypeArguments.Any(Mutable);
    }

    private static readonly DiagnosticDescriptor _immutable = new(
        "KW013", "Immutable snapshots",
        "Expose '{0}' as an immutable value", "KeepWarm", DiagnosticSeverity.Error, true);
}
