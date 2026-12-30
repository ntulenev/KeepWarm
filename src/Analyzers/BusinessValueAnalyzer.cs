using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Protects domain values in application and storage signatures and model members.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BusinessValueAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_business];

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
        var symbol = context.Symbol;
        if (symbol.DeclaredAccessibility != Accessibility.Public ||
            symbol.IsImplicitlyDeclared || symbol.IsStatic)
        {
            return;
        }

        var ns = symbol.ContainingNamespace.ToDisplayString();
        var contract = ns == "KeepWarm.Abstractions" ||
            ns.StartsWith("KeepWarm.Abstractions.", StringComparison.Ordinal);
        if (!contract && ns != "KeepWarm.Models" &&
            !ns.StartsWith("KeepWarm.Models.", StringComparison.Ordinal))
        {
            return;
        }

        switch (symbol)
        {
            case IMethodSymbol { MethodKind: MethodKind.Ordinary } method when contract:
                Inspect(method, method.ReturnType, false);
                foreach (var parameter in method.Parameters)
                {
                    Inspect(parameter, parameter.Type, true);
                }
                break;
            case IPropertySymbol property:
                Inspect(property, property.Type, false);
                break;
            case IFieldSymbol field:
                Inspect(field, field.Type, false);
                break;
            default:
                return;
        }

        void Inspect(ISymbol member, ITypeSymbol type, bool input)
        {
            var known = BusinessName(member.Name);
            if ((contract || known) && Primitive(type, input || known))
            {
                context.ReportDiagnostic(Diagnostic.Create(_business,
                    member.Locations.FirstOrDefault(), member.Name));
            }
        }
    }

    private static bool Primitive(ITypeSymbol type, bool number)
    {
        if (type is IArrayTypeSymbol array)
        {
            return Primitive(array.ElementType, number);
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (named.Name is "Dictionary" or "IDictionary" or "IReadOnlyDictionary" or
            "ImmutableDictionary" or "IImmutableDictionary" or "FrozenDictionary" &&
            named.TypeArguments.Length != 0 && Primitive(named.TypeArguments[0], true))
        {
            return true;
        }

        return named.SpecialType is SpecialType.System_String or SpecialType.System_Object
            or SpecialType.System_Decimal or SpecialType.System_Double
            or SpecialType.System_Single or SpecialType.System_Char ||
            named.ToDisplayString() == "System.Guid" ||
            (number && named.SpecialType is >= SpecialType.System_SByte
                and <= SpecialType.System_UInt64) ||
            named.TypeArguments.Any(t => Primitive(t, number));
    }

    private static bool BusinessName(string name) =>
        name.ToUpperInvariant() is "LOGIN" or "PASSWORD" or "PERMISSION" or "GRANT"
            or "TOKEN" or "APIKEY" or "OWNER" or "PORTAL" or "PORTALNAME" or "ACTOR"
            or "JOBID" or "RUNID" or "JOBNAME" or "NAME" or "DESCRIPTION" or "METHOD"
            or "URL" or "TIMEOUT" or "REVISION" or "OUTCOME" or "ATTEMPTOUTCOME"
            or "SKIP" or "TRIGGER" or "CHANNEL" or "ERROR" or "STATE" or "REASON"
            or "ATTEMPTREASON" or "CODE" or "EXPECTEDCODE" or "TYPEDNAME";

    private static readonly DiagnosticDescriptor _business = new(
        "KW012", "Typed business values",
        "Use a validated domain type for '{0}'", "KeepWarm",
        DiagnosticSeverity.Error, true);
}
