using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class SourceSyntax
{
    private const string _attributeSuffix = "Attribute";

    internal static IEnumerable<string> DeclarationsCarrying(string source, string attribute) =>
        Parse(source)
            .DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .Where(member => member.AttributeLists
                .SelectMany(list => list.Attributes)
                .Any(carried => IsAttributeNamed(carried, attribute)))
            .Select(DeclaredName)
            .OfType<string>();

    internal static IEnumerable<string> ChainRootsOfCallsTo(string source, string member) =>
        Parse(source)
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => string.Equals(InvokedName(invocation.Expression), member, StringComparison.Ordinal))
            .Select(ChainRoot);

    internal static IEnumerable<string> ErrorsDeclaredIn(string source)
    {
        var declarations = Parse(source).DescendantNodes().Where(DeclaresAnError).ToList();

        return declarations
            .Where(node => !node.Ancestors().Any(declarations.Contains))
            .Select(DescribeErrorDeclaration);
    }

    private static bool DeclaresAnError(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Error" } },
        } => true,
        InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax
            {
                Expression: IdentifierNameSyntax { Identifier.ValueText: "ProblemResponse" },
                Name.Identifier.ValueText: "WriteAsync",
            },
        } => true,
        ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax { Identifier.ValueText: "Error" } } => true,
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "ErrorType" } } => true,
        AssignmentExpressionSyntax
        {
            Left: ElementAccessExpressionSyntax
            {
                Expression: var extensions,
                ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax { Token.ValueText: "code" } }],
            },
        } => extensions.ToString().EndsWith("Extensions", StringComparison.Ordinal),
        _ => false,
    };

    private static string DescribeErrorDeclaration(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax invocation => $"{invocation.Expression}(...)",
        ObjectCreationExpressionSyntax creation => $"new {creation.Type}(...)",
        AssignmentExpressionSyntax assignment => $"{assignment.Left}",
        _ => $"{node}",
    };

    internal static IEnumerable<string> EntitiesWhoseConfigurationCalls(string source, string member) =>
        Parse(source)
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(configuration => configuration.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Any(invocation => string.Equals(InvokedName(invocation.Expression), member, StringComparison.Ordinal)))
            .SelectMany(ConfiguredEntities);

    internal static IEnumerable<string> TypesImplementing(string source, string contract) =>
        Parse(source)
            .DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .Where(type => (type.BaseList?.Types ?? default)
                .Select(baseType => baseType.Type)
                .OfType<NameSyntax>()
                .Any(name => string.Equals(RightmostName(name), contract, StringComparison.Ordinal)))
            .Select(type => type.Identifier.ValueText);

    internal static IEnumerable<string> NamesUsedInCode(string source) =>
        Parse(source)
            .DescendantNodes(node => node is not UsingDirectiveSyntax && !IsNameof(node))
            .OfType<SimpleNameSyntax>()
            .Select(name => name.Identifier.ValueText);

    private static SyntaxNode Parse(string source) => CSharpSyntaxTree.ParseText(source).GetRoot();

    private static bool IsAttributeNamed(AttributeSyntax carried, string attribute)
    {
        string name = RightmostName(carried.Name);

        return string.Equals(name, attribute, StringComparison.Ordinal)
            || string.Equals(name, attribute + _attributeSuffix, StringComparison.Ordinal);
    }

    private static string RightmostName(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString(),
    };

    private static string? DeclaredName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        _ => null,
    };

    private static string? InvokedName(ExpressionSyntax invoked) => invoked switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };

    private static string ChainRoot(InvocationExpressionSyntax call)
    {
        ExpressionSyntax? receiver = ReceiverOf(call);
        InvocationExpressionSyntax? root = null;

        while (receiver is InvocationExpressionSyntax inner)
        {
            root = inner;
            receiver = ReceiverOf(inner);
        }

        return root is null
            ? receiver?.ToString() ?? "(...)"
            : $"{InvokedName(root.Expression) ?? root.Expression.ToString()}({FirstArgumentOf(root)})";
    }

    private static ExpressionSyntax? ReceiverOf(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax access ? access.Expression : null;

    private static string FirstArgumentOf(InvocationExpressionSyntax invocation) =>
        invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression switch
        {
            null => "",
            LiteralExpressionSyntax literal => literal.Token.Text,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax access => access.ToString(),
            _ => "...",
        };

    private static IEnumerable<string> ConfiguredEntities(ClassDeclarationSyntax configuration) =>
        (configuration.BaseList?.Types ?? default)
            .Select(baseType => baseType.Type)
            .OfType<GenericNameSyntax>()
            .Where(contract => string.Equals(contract.Identifier.ValueText, "IEntityTypeConfiguration", StringComparison.Ordinal))
            .SelectMany(contract => contract.TypeArgumentList.Arguments.OfType<NameSyntax>())
            .Select(RightmostName);

    private static bool IsNameof(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };
}
