using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PreferDestructuredLambdaCodeFixProvider))]
[Shared]
public class PreferDestructuredLambdaCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(PreferDestructuredLambdaAnalyzer.DiagnosticId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var node = root.FindNode(diagnostic.Location.SourceSpan);
        if (node == null) return;

        // The diagnostic is reported on the InvocationExpressionSyntax
        var invocation = node as InvocationExpressionSyntax;
        if (invocation == null)
            invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (invocation == null) return;

        var codeAction = CodeAction.Create(
            "Use destructured lambda parameters",
            c => DestructureLambdaAsync(context.Document, root, invocation, c),
            "UseDestructuredLambdaParameters");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static Task<Document> DestructureLambdaAsync(
        Document document,
        SyntaxNode root,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        if (invocation.ArgumentList.Arguments.Count != 1)
            return Task.FromResult(document);

        var argument = invocation.ArgumentList.Arguments[0].Expression;

        string parameterName;
        CSharpSyntaxNode body;

        if (argument is SimpleLambdaExpressionSyntax simpleLambda)
        {
            parameterName = simpleLambda.Parameter.Identifier.ValueText;
            body = simpleLambda.Body;
        }
        else if (argument is ParenthesizedLambdaExpressionSyntax parenLambda &&
                 parenLambda.ParameterList.Parameters.Count == 1)
        {
            parameterName = parenLambda.ParameterList.Parameters[0].Identifier.ValueText;
            body = parenLambda.Body;
        }
        else
        {
            return Task.FromResult(document);
        }

        // Find all ItemN accesses on the parameter
        var maxItemIndex = 0;
        var memberAccesses = body.DescendantNodesAndSelf()
            .OfType<MemberAccessExpressionSyntax>()
            .Where(ma => ma.Expression is IdentifierNameSyntax id &&
                         id.Identifier.ValueText == parameterName &&
                         IsTupleItemAccess(ma.Name.Identifier.ValueText))
            .ToList();

        if (memberAccesses.Count == 0)
            return Task.FromResult(document);

        foreach (var ma in memberAccesses)
        {
            var itemName = ma.Name.Identifier.ValueText;
            if (itemName.StartsWith("Item") && int.TryParse(itemName.Substring(4), out var idx))
            {
                if (idx > maxItemIndex)
                    maxItemIndex = idx;
            }
        }

        if (maxItemIndex == 0)
            return Task.FromResult(document);

        // Build parameter names: item1, item2, ..., itemN
        var parameterNames = new string[maxItemIndex];
        for (var i = 0; i < maxItemIndex; i++)
            parameterNames[i] = "item" + (i + 1);

        // Replace all t.ItemN accesses with itemN in the body
        var newBody = body.ReplaceNodes(memberAccesses, (original, _) =>
        {
            var itemName = original.Name.Identifier.ValueText;
            if (itemName.StartsWith("Item") && int.TryParse(itemName.Substring(4), out var idx) && idx >= 1 && idx <= maxItemIndex)
            {
                return SyntaxFactory.IdentifierName(parameterNames[idx - 1])
                    .WithLeadingTrivia(original.GetLeadingTrivia())
                    .WithTrailingTrivia(original.GetTrailingTrivia());
            }

            return original;
        });

        // Build the new parenthesized lambda with destructured parameters
        var parameters = SyntaxFactory.SeparatedList(
            parameterNames.Select(name =>
                SyntaxFactory.Parameter(SyntaxFactory.Identifier(name))));

        var parameterList = SyntaxFactory.ParameterList(parameters);

        ParenthesizedLambdaExpressionSyntax newLambda;
        if (newBody is ExpressionSyntax exprBody)
        {
            newLambda = SyntaxFactory.ParenthesizedLambdaExpression(parameterList, exprBody);
        }
        else if (newBody is BlockSyntax blockBody)
        {
            newLambda = SyntaxFactory.ParenthesizedLambdaExpression(parameterList, blockBody);
        }
        else
        {
            return Task.FromResult(document);
        }

        // Preserve trivia from the original lambda
        newLambda = newLambda
            .WithLeadingTrivia(argument.GetLeadingTrivia())
            .WithTrailingTrivia(argument.GetTrailingTrivia());

        var newRoot = root.ReplaceNode(argument, newLambda);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static bool IsTupleItemAccess(string memberName)
    {
        if (memberName.StartsWith("Item") && memberName.Length > 4)
        {
            var suffix = memberName.Substring(4);
            return int.TryParse(suffix, out var n) && n >= 1;
        }

        return false;
    }
}
