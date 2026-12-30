using System.Collections.Immutable;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace KeepWarm.Analyzers;

/// <summary>
/// Enforces source conventions across hand-written KeepWarm code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectRules : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_documentation, _ordering, _literal, _typeCount];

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
            start.RegisterSyntaxNodeAction(c => Member(c, tests),
                SyntaxKind.ClassDeclaration,
                SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration,
                SyntaxKind.RecordStructDeclaration,
                SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration,
                SyntaxKind.DelegateDeclaration,
                SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
                SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration,
                SyntaxKind.PropertyDeclaration,
                SyntaxKind.IndexerDeclaration, SyntaxKind.EnumMemberDeclaration,
                SyntaxKind.FieldDeclaration, SyntaxKind.EventDeclaration,
                SyntaxKind.EventFieldDeclaration);
            if (!tests)
            {
                start.RegisterSyntaxNodeAction(Number,
                    SyntaxKind.NumericLiteralExpression);
            }
        });
    }

    private static void Member(SyntaxNodeAnalysisContext context, bool tests)
    {
        var node = (MemberDeclarationSyntax)context.Node;
        if (node is BaseMethodDeclarationSyntax &&
            node.Parent is TypeDeclarationSyntax owner &&
            owner.Members.TakeWhile(m => m != node).Any(m => m is FieldDeclarationSyntax))
        {
            Report(context, _ordering,
                "Place methods and constructors before fields and constants.");
        }

        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
        {
            var firstType = node.SyntaxTree.GetRoot().DescendantNodes()
                .First(n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
            if (node != firstType)
            {
                Report(context, _typeCount, "Move this declaration to a separate file.");
            }
        }
        if (tests)
        {
            return;
        }

        var docs = node.GetLeadingTrivia().Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>().LastOrDefault();
        var symbol = context.SemanticModel
            .GetDeclaredSymbol(node is BaseFieldDeclarationSyntax field
            ? field.Declaration.Variables.First() : node);
        if (node is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) &&
            symbol?.DeclaredAccessibility is not (
                Accessibility.Public or Accessibility.Internal or
                Accessibility.ProtectedOrInternal) && docs is null)
        {
            return;
        }

        if (docs is null)
        {
            Report(context, _documentation, "Add XML documentation.");
            return;
        }

        var tree = node.SyntaxTree;
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(tree);
        _ = options.TryGetValue("max_line_length", out var configured);
        var limit = int.TryParse(configured, out var length) ? length : DEFAULT_WIDTH;
        var lines = tree.GetText().Lines;
        var declaration = lines.GetLineFromPosition(node.SpanStart);
        var indent = declaration.ToString().Substring(0,
            node.SpanStart - declaration.Start);
        var first = lines.GetLineFromPosition(docs.SpanStart).LineNumber;
        var content = new List<string>();
        foreach (var line in lines.Skip(first).Take(declaration.LineNumber - first))
        {
            var text = line.ToString();
            if (!text.StartsWith(indent + PREFIX, StringComparison.Ordinal) ||
                text.Length > limit)
            {
                Report(context, _documentation,
                    $"Align /// with the declaration and stay within {limit} columns.");
                return;
            }
            content.Add(text.Substring(indent.Length + PREFIX.Length).Trim());
        }
        foreach (var tag in docs.DescendantNodes().OfType<XmlElementSyntax>())
        {
            var span = tag.GetLocation().GetLineSpan();
            string Markup(int index)
            {
                return lines[index].ToString().Trim().Substring(PREFIX.Length).Trim();
            }

            if (span.StartLinePosition.Line == span.EndLinePosition.Line ||
                Markup(span.StartLinePosition.Line) != tag.StartTag.ToString()
                || Markup(span.EndLinePosition.Line) != tag.EndTag.ToString())
            {
                Report(context, _documentation, "Put paired XML tags on separate lines.");
            }
        }
        XElement xml;
        try
        {
            xml = XElement.Parse("<doc>" + string.Join("\n", content) + "</doc>");
        }
        catch (System.Xml.XmlException)
        {
            Report(context, _documentation, "Invalid XML documentation.");
            return;
        }
        if (xml.Element("inheritdoc") != null && symbol is INamedTypeSymbol inherited &&
            (inherited.Interfaces.Length > 0 ||
                inherited.BaseType?.SpecialType == SpecialType.None))
        {
            return;
        }

        if (xml.Element("inheritdoc") != null &&
            symbol is { ContainingType: not null } method &&
            (method.IsOverride || method is IMethodSymbol
            {
                ExplicitInterfaceImplementations.Length: > 0
            } ||
             method.ContainingType.AllInterfaces
                 .SelectMany(i => i.GetMembers(method.Name))
                .Any(m => method.Equals(method.ContainingType
                    .FindImplementationForInterfaceMember(m),
                    SymbolEqualityComparer.Default))))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(xml.Element("summary")?.Value))
        {
            Report(context, _documentation,
                "Provide a meaningful summary or inherit the contract.");
        }

        var names = node.ChildNodes().OfType<BaseParameterListSyntax>()
            .SelectMany(p => p.Parameters).Select(p => p.Identifier.ValueText).ToList();
        foreach (var param in xml.Elements("param"))
        {
            if (!names.Remove((string?)param.Attribute("name") ?? "") ||
                string.IsNullOrWhiteSpace(param.Value))
            {
                Report(context, _documentation,
                    "Use a unique parameter name and nonempty description.");
            }
        }

        if (names.Count > 0)
        {
            Report(context, _documentation,
                "Document parameters " + string.Join(", ", names));
        }
    }

    private static void Number(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.ToString() is "0" or "1" || context.Node.Ancestors().Any(n =>
            n is AttributeSyntax or EnumMemberDeclarationSyntax or ParameterSyntax
                or PropertyDeclarationSyntax { Initializer: not null } ||
            (n is LocalDeclarationStatementSyntax local &&
            (local.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                IsNamedLiteral(context.Node))) ||
            (n is FieldDeclarationSyntax field &&
            (field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)))))
        {
            return;
        }

        Report(context, _literal, "Give the numeric value a descriptive name.");
    }

    private static bool IsNamedLiteral(SyntaxNode node)
    {
        if (node.Parent is PrefixUnaryExpressionSyntax unary &&
            (unary.IsKind(SyntaxKind.UnaryMinusExpression) ||
             unary.IsKind(SyntaxKind.UnaryPlusExpression)))
        {
            node = unary;
        }

        return node.Parent is EqualsValueClauseSyntax
        {
            Parent: VariableDeclaratorSyntax
        };
    }

    private static void Report(
        SyntaxNodeAnalysisContext c,
        DiagnosticDescriptor rule,
        string message) =>
        c.ReportDiagnostic(Diagnostic.Create(rule, c.Node.GetLocation(), message));

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "KeepWarm", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor _typeCount =
        Rule("KW006", "One type per file");
    private const int DEFAULT_WIDTH = 120;
    private const string PREFIX = "///";
    private static readonly DiagnosticDescriptor _documentation =
        Rule("KW001", "XML documentation");
    private static readonly DiagnosticDescriptor _ordering =
        Rule("KW002", "Field order");
    private static readonly DiagnosticDescriptor _literal =
        Rule("KW005", "Numeric literal");
}
