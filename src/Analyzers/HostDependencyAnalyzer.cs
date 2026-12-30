using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Guards logger and configuration access at composition boundaries.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HostDependencyAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_logging, _configuration];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            _ = options.TryGetValue("build_property.IsTestProject", out var test);
            var tests = bool.TryParse(test, out var value) && value;
            start.RegisterSyntaxNodeAction(c => Dependencies(c, tests),
                SyntaxKind.IdentifierName, SyntaxKind.GenericName);
            start.RegisterSyntaxNodeAction(LoggerParameter, SyntaxKind.Parameter);
        });
    }

    private static void LoggerParameter(SyntaxNodeAnalysisContext context)
    {
        var p = (ParameterSyntax)context.Node;
        if (context.SemanticModel
            .GetDeclaredSymbol(p) is not IParameterSymbol parameter ||
            parameter.Type.Name != "ILogger" ||
            parameter.Type.ContainingNamespace
                .ToDisplayString() != "Microsoft.Extensions.Logging")
        {
            return;
        }

        if (parameter.NullableAnnotation == NullableAnnotation.Annotated ||
            parameter.IsOptional)
        {
            Report(context, _logging, "Require a non-nullable logger.");
        }

        if (p.Parent?.Parent is TypeDeclarationSyntax)
        {
            Report(context, _logging,
                "Use an explicit constructor to guard the logger before initialization.");
        }

        if (p.Parent?.Parent is ConstructorDeclarationSyntax
            {
                Initializer: { } initializer
            } &&
            initializer.ArgumentList.Arguments.Any(a =>
                a.Expression.ToString() == parameter.Name))
        {
            return;
        }

        var owner = p.Parent is SimpleLambdaExpressionSyntax simple
            ? simple : p.Parent?.Parent;
        if (owner is not (BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
            or AnonymousFunctionExpressionSyntax)
            or BaseMethodDeclarationSyntax { Body: null, ExpressionBody: null }
            or LocalFunctionStatementSyntax { Body: null, ExpressionBody: null })
        {
            return;
        }

        var body = owner switch
        {
            BaseMethodDeclarationSyntax method => method.Body,
            LocalFunctionStatementSyntax local => local.Body,
            AnonymousFunctionExpressionSyntax anonymous => anonymous.Block,
            _ => null
        };
        bool IsGuard(ExpressionSyntax expression, out bool matches)
        {
            matches = false;
            if (expression is not InvocationExpressionSyntax call ||
                context.SemanticModel.GetSymbolInfo(call).Symbol is not IMethodSymbol
                { Name: "ThrowIfNull", ContainingType.Name: "ArgumentNullException" })
            {
                return false;
            }

            var argument = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
            matches = argument != null &&
                parameter.Equals(context.SemanticModel.GetSymbolInfo(argument).Symbol,
                    SymbolEqualityComparer.Default);
            return true;
        }

        if (owner is LambdaExpressionSyntax { ExpressionBody: { } expression } &&
            IsGuard(expression, out var guarded) && guarded)
        {
            return;
        }

        if (body != null)
        {
            foreach (var statement in body.Statements)
            {
                if (statement is not ExpressionStatementSyntax invocation ||
                    !IsGuard(invocation.Expression, out var matches))
                {
                    break;
                }

                if (matches)
                {
                    return;
                }
            }
        }

        Report(context, _logging,
            "Check the logger with ArgumentNullException.ThrowIfNull before use.");
    }

    private static void Dependencies(SyntaxNodeAnalysisContext context, bool tests)
    {
        var name = ((SimpleNameSyntax)context.Node).Identifier.ValueText;
        if (name is "NullLogger" or "NullLoggerFactory")
        {
            Report(context, _logging,
                "Use a configured logger or an explicit test logger.");
        }

        if (tests || name is not ("GetEnvironmentVariable"
            or "GetEnvironmentVariables" or "BindConfiguration" or
            "IConfiguration" or "IConfigurationSection" or "IConfigurationRoot" or
            "IConfigurationBuilder" or "GetConnectionString"
                or "GetChildren" or "AsEnumerable" or
            "ConfigurationManager" or "ConfigurationBuilder"
                or "ConfigurationBinder" or "GetSection" or
            "GetRequiredSection" or "GetValue" or "Bind" or "Get" or "Configuration"))
        {
            return;
        }

        var symbol = context.SemanticModel.GetSymbolInfo(context.Node).Symbol;
        var ns = symbol?.ContainingNamespace?.ToDisplayString();
        if (ns != "Microsoft.Extensions.Configuration" &&
            !(name == "BindConfiguration" &&
                ns == "Microsoft.Extensions.DependencyInjection") &&
            symbol?.ContainingType?.ToDisplayString() != "System.Environment" &&
            symbol is not IPropertySymbol { Type.Name: "IConfiguration" })
        {
            return;
        }

        var type = context.ContainingSymbol?.ContainingType;
        if (type?.ToDisplayString() is not ("KeepWarm.Hosting.Composition" or
            "KeepWarm.Hosting.ServiceCollectionExtensions"))
        {
            Report(context, _configuration,
                "Read configuration only in the host or DI registration.");
        }
    }

    private static void Report(
        SyntaxNodeAnalysisContext c,
        DiagnosticDescriptor rule,
        string message) =>
        c.ReportDiagnostic(Diagnostic.Create(rule, c.Node.GetLocation(), message));

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "KeepWarm", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor _logging =
        Rule("KW003", "Logger dependency");
    private static readonly DiagnosticDescriptor _configuration =
        Rule("KW004", "Configuration boundary");
}
