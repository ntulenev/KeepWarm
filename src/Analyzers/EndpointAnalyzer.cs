using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace KeepWarm.Analyzers;

/// <summary>
/// Checks endpoint dependencies and the values projected into wire responses.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EndpointAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_routes, _contracts, _responses];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Route, OperationKind.Invocation);
        context.RegisterOperationAction(Projection, OperationKind.Return);
        context.RegisterSymbolAction(Contract, SymbolKind.Property, SymbolKind.Field);
    }

    private static void Contract(SymbolAnalysisContext context)
    {
        var member = context.Symbol;
        if (member.DeclaredAccessibility != Accessibility.Public || member.IsStatic ||
            !IsContract(member.ContainingNamespace.ToDisplayString()))
        {
            return;
        }

        var type = member is IPropertySymbol property
            ? property.Type
            : ((IFieldSymbol)member).Type;
        if (ContainsModel(type))
        {
            context.ReportDiagnostic(Diagnostic.Create(_contracts,
                member.Locations.FirstOrDefault(),
                "Map domain values to explicit transport members."));
        }
    }

    private static bool ContainsModel(ITypeSymbol type) =>
        ContainsModel(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));

    private static bool IsContract(string ns) =>
        ns == CONTRACT_NAMESPACE ||
        ns.StartsWith(CONTRACT_NAMESPACE + ".", StringComparison.Ordinal);

    private static bool ContainsModel(ITypeSymbol type, HashSet<ITypeSymbol> visited)
    {
        if (type is IArrayTypeSymbol array)
        {
            return ContainsModel(array.ElementType, visited);
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        var ns = named.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns == MODEL_NAMESPACE ||
            ns.StartsWith(MODEL_NAMESPACE + ".", StringComparison.Ordinal))
        {
            return true;
        }

        if (named.TypeArguments.Any(t => ContainsModel(t, visited)))
        {
            return true;
        }

        // Follow DTOs, including anonymous payloads and base records. Avoid expanding
        // framework implementation details and recursive generic member graphs.
        if (!named.IsAnonymousType && !IsContract(ns) &&
            !named.Locations.Any(location => location.IsInSource))
        {
            return false;
        }

        if (!visited.Add(named.OriginalDefinition))
        {
            return false;
        }

        try
        {
            if (named.BaseType is { } parent && ContainsModel(parent, visited))
            {
                return true;
            }

            foreach (var member in named.GetMembers())
            {
                if (member.IsStatic ||
                    member.DeclaredAccessibility != Accessibility.Public)
                {
                    continue;
                }

                var memberType = member switch
                {
                    IPropertySymbol { IsIndexer: false } property => property.Type,
                    IFieldSymbol field => field.Type,
                    _ => null
                };
                if (memberType != null && ContainsModel(memberType, visited))
                {
                    return true;
                }
            }
            return false;
        }
        finally
        {
            _ = visited.Remove(named.OriginalDefinition);
        }
    }

    private static void Projection(OperationAnalysisContext context)
    {
        if (context.Operation is not IReturnOperation { ReturnedValue: { } result } ||
            context.ContainingSymbol is not IMethodSymbol method ||
            !OpaqueResult(ReturnType(context.Operation, method)))
        {
            return;
        }

        var ns = method.ContainingNamespace.ToDisplayString();
        if ((IsContract(ns) || ns == "KeepWarm.Routing" ||
            context.Compilation.AssemblyName == "KeepWarm") &&
            PayloadHasModel(result, context.CancellationToken))
        {
            ReportResponse(context, result);
        }
    }

    private static ITypeSymbol ReturnType(IOperation operation, IMethodSymbol method)
    {
        for (var owner = operation.Parent; owner != null; owner = owner.Parent)
        {
            if (owner is IAnonymousFunctionOperation lambda)
            {
                return lambda.Symbol.ReturnType;
            }

            if (owner is ILocalFunctionOperation local)
            {
                return local.Symbol.ReturnType;
            }
        }

        return method.ReturnType;
    }

    private static bool OpaqueResult(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_Object ||
        (type is INamedTypeSymbol named &&
            (IsTask(named) || IsCollection(named)) &&
            named.TypeArguments.Any(OpaqueResult));

    private static bool MapsRoute(IInvocationOperation call) =>
        call.TargetMethod.ContainingNamespace.ToDisplayString() ==
            "Microsoft.AspNetCore.Builder" &&
        call.TargetMethod.Name.StartsWith("Map", StringComparison.Ordinal);

    private static bool WithinRoute(IOperation call)
    {
        for (var owner = call.Parent; owner != null; owner = owner.Parent)
        {
            if (owner is IInvocationOperation outer && MapsRoute(outer))
            {
                return true;
            }
        }

        return false;
    }

    private static void Route(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (ServiceAnalyzer.ResolvedService(call) is { } service &&
            !PermittedParameter(service) &&
            (context.ContainingSymbol.ContainingNamespace.ToDisplayString() ==
                "KeepWarm.Routing" || WithinRoute(call)))
        {
            context.ReportDiagnostic(Diagnostic.Create(_routes, call.Syntax.GetLocation(),
                "Resolve an application interface in a route handler."));
            return;
        }

        if (call.TargetMethod.ContainingType?.ToDisplayString() is
            "Microsoft.AspNetCore.Http.Results"
                or "Microsoft.AspNetCore.Http.TypedResults")
        {
            foreach (var argument in call.Arguments)
            {
                if (argument.Parameter?.Name is not ("value" or "data"))
                {
                    continue;
                }

                if (PayloadHasModel(argument.Value, context.CancellationToken))
                {
                    ReportResponse(context, argument);
                }
            }
            return;
        }
        if (!MapsRoute(call))
        {
            return;
        }

        foreach (var argument in call.Arguments)
        {
            var value = Unwrap(argument.Value, context.CancellationToken);
            if (value is IDelegateCreationOperation creation)
            {
                value = creation.Target;
            }

            var handler = value switch
            {
                IAnonymousFunctionOperation lambda => lambda.Symbol,
                IMethodReferenceOperation reference => reference.Method,
                _ => (value.Type as INamedTypeSymbol)?.DelegateInvokeMethod
            };
            if (handler is null)
            {
                continue;
            }

            if (ContainsModel(handler.ReturnType) ||
                (value is IAnonymousFunctionOperation body &&
                    MayWrapPayload(handler.ReturnType) &&
                    ReturnsModel(body.Body, context.CancellationToken)))
            {
                ReportResponse(context, argument);
            }

            foreach (var parameter in handler.Parameters)
            {
                if (PermittedParameter(parameter.Type))
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(
                    _routes, argument.Syntax.GetLocation(),
                    "Only application interfaces and transport contracts" +
                    " belong in a route handler."));
            }
        }
    }

    private static bool MayWrapPayload(ITypeSymbol? type) =>
        type?.SpecialType == SpecialType.System_Object ||
        type is IArrayTypeSymbol or INamedTypeSymbol { IsAnonymousType: true } ||
        (type is INamedTypeSymbol { IsGenericType: true } wrapper &&
            (IsTask(wrapper) || IsCollection(wrapper)));

    private static bool IsCollection(INamedTypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T ||
        type.AllInterfaces.Any(contract => contract.OriginalDefinition.SpecialType ==
            SpecialType.System_Collections_Generic_IEnumerable_T);

    private static bool IsTask(INamedTypeSymbol type) =>
        type.Name is "Task" or "ValueTask" &&
        type.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks";

    private static bool PayloadHasModel(
        IOperation result, CancellationToken token, HashSet<SyntaxNode>? seen = null)
    {
        token.ThrowIfCancellationRequested();
        var value = Unwrap(result, token);
        if (value.Type is { } type && ContainsModel(type))
        {
            return true;
        }

        seen ??= [];
        if (!seen.Add(value.Syntax))
        {
            return false;
        }

        // Only inspect values that can reach the wire. The condition, pattern
        // and switch input can legally read a model to compute a scalar response.
        return value switch
        {
            IAwaitOperation awaited =>
                PayloadHasModel(awaited.Operation, token, seen),
            IAnonymousObjectCreationOperation projection =>
                projection.Initializers.OfType<ISimpleAssignmentOperation>()
                    .Any(member => PayloadHasModel(member.Value, token, seen)),
            ICollectionExpressionOperation collection =>
                collection.Elements.Any(item => PayloadHasModel(item, token, seen)),
            IObjectCreationOperation { Initializer: { } initializer } =>
                initializer.Initializers.OfType<ISimpleAssignmentOperation>()
                    .Any(member => PayloadHasModel(member.Value, token, seen)) ||
                initializer.Initializers.OfType<IInvocationOperation>()
                    .Any(add => add.IsImplicit && add.TargetMethod.Name == "Add" &&
                        add.Arguments.Any(arg => PayloadHasModel(arg.Value, token, seen))),
            IArrayCreationOperation { Initializer: { } items } =>
                PayloadHasModel(items, token, seen),
            IArrayInitializerOperation elements =>
                elements.ElementValues.Any(item => PayloadHasModel(item, token, seen)),
            IInvocationOperation call when
                call.TargetMethod.Name == "FromResult" &&
                IsTask(call.TargetMethod.ContainingType) &&
                call.Arguments.Length == 1 =>
                    PayloadHasModel(call.Arguments[0].Value, token, seen),
            IConditionalOperation choice =>
                PayloadHasModel(choice.WhenTrue, token, seen) ||
                (choice.WhenFalse != null &&
                    PayloadHasModel(choice.WhenFalse, token, seen)),
            ISwitchExpressionOperation branches =>
                branches.Arms.Any(arm => PayloadHasModel(arm.Value, token, seen)),
            ICoalesceOperation fallback =>
                PayloadHasModel(fallback.Value, token, seen) ||
                PayloadHasModel(fallback.WhenNull, token, seen),
            _ => false
        };
    }

    private static bool ReturnsModel(IOperation operation, CancellationToken token)
    {
        if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation)
        {
            return false;
        }

        if (operation is IReturnOperation { ReturnedValue: { } result })
        {
            return PayloadHasModel(result, token);
        }

        foreach (var child in operation.ChildOperations)
        {
            if (ReturnsModel(child, token))
            {
                return true;
            }
        }

        return false;
    }

    private static IOperation Unwrap(IOperation value, CancellationToken token)
    {
        HashSet<ILocalSymbol>? visited = null;
        while (true)
        {
            if (value is IConversionOperation { OperatorMethod: null } conversion)
            {
                value = conversion.Operand;
                continue;
            }
            if (value is not ILocalReferenceOperation reference ||
                (!MayWrapPayload(reference.Type) &&
                    reference.Type?.SpecialType != SpecialType.System_Delegate))
            {
                return value;
            }

            visited ??= new(SymbolEqualityComparer.Default);
            if (!visited.Add(reference.Local) ||
                InitialValue(reference, token) is not { } initial)
            {
                return value;
            }

            value = initial;
        }
    }

    private static IOperation? InitialValue(
        ILocalReferenceOperation reference, CancellationToken token)
    {
        var model = reference.SemanticModel;
        var syntax = reference.Local.DeclaringSyntaxReferences.FirstOrDefault();
        if (model == null || syntax?.SyntaxTree != model.SyntaxTree ||
            syntax.GetSyntax(token) is not VariableDeclaratorSyntax
            {
                Initializer.Value: { } initializer,
                Parent.Parent: LocalDeclarationStatementSyntax declaration
            } ||
            declaration.Parent is not BlockSyntax block ||
            declaration.Declaration.Variables.Count != 1)
        {
            return null;
        }

        var following = block.Statements.IndexOf(declaration) + 1;
        if (following >= block.Statements.Count)
        {
            return null;
        }

        var flow = model.AnalyzeDataFlow(
            block.Statements[following], block.Statements.Last());
        if (flow is not { Succeeded: true } ||
            flow.WrittenInside.Contains(reference.Local, SymbolEqualityComparer.Default))
        {
            return null;
        }

        return model.GetOperation(initializer, token);
    }

    private static void ReportResponse(
        OperationAnalysisContext context,
        IOperation argument) =>
        context.ReportDiagnostic(Diagnostic.Create(_responses,
            argument.Syntax.GetLocation(),
            "Map domain results to a response contract before returning them."));

    private static bool PermittedParameter(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return PermittedParameter(array.ElementType);
        }

        if (type is not INamedTypeSymbol named)
        {
            return true;
        }

        var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
        if (ns.StartsWith("KeepWarm", StringComparison.Ordinal) &&
            !IsContract(ns) &&
            !(ns == "KeepWarm.Abstractions.Application" &&
                type.TypeKind == TypeKind.Interface))
        {
            return false;
        }

        return named.TypeArguments.All(PermittedParameter);
    }

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "KeepWarm", DiagnosticSeverity.Error, true);

    private const string CONTRACT_NAMESPACE = "KeepWarm.Transport";
    private const string MODEL_NAMESPACE = "KeepWarm.Models";
    private static readonly DiagnosticDescriptor _contracts =
        Rule("KW008", "Transport contract");
    private static readonly DiagnosticDescriptor _responses =
        Rule("KW009", "HTTP response");
    private static readonly DiagnosticDescriptor _routes =
        Rule("KW007", "Route dependency");
}
