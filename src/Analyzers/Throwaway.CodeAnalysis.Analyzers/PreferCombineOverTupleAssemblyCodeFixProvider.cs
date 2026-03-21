using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PreferCombineOverTupleAssemblyCodeFixProvider))]
[Shared]
public class PreferCombineOverTupleAssemblyCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(PreferCombineOverTupleAssemblyAnalyzer.DiagnosticId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var node = root.FindNode(diagnostic.Location.SourceSpan);
        if (node == null) return;

        var invocation = node as InvocationExpressionSyntax;
        if (invocation == null)
            invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (invocation == null) return;

        var codeAction = CodeAction.Create(
            "Use Result.Combine()",
            c => TransformToCombineAsync(context.Document, root, invocation, c),
            "UseResultCombineTupleAssembly");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static Task<Document> TransformToCombineAsync(
        Document document,
        SyntaxNode root,
        InvocationExpressionSyntax outerBindInvocation,
        CancellationToken cancellationToken)
    {
        // The pattern is: a.Bind(x => b.Map(y => (x, y)))
        // We want to produce: Result.Combine(a, b)

        // Get the receiver of Bind (this is 'a')
        if (!(outerBindInvocation.Expression is MemberAccessExpressionSyntax bindMemberAccess))
            return Task.FromResult(document);

        var receiverA = bindMemberAccess.Expression;

        // Get the Bind lambda
        if (outerBindInvocation.ArgumentList.Arguments.Count != 1)
            return Task.FromResult(document);

        var bindLambdaNode = outerBindInvocation.ArgumentList.Arguments[0].Expression;
        var bodyExpression = GetLambdaBodyExpression(bindLambdaNode);
        if (bodyExpression == null)
            return Task.FromResult(document);

        // The body should be a .Map(...) call
        if (!(bodyExpression is InvocationExpressionSyntax mapInvocation))
            return Task.FromResult(document);

        if (!(mapInvocation.Expression is MemberAccessExpressionSyntax mapMemberAccess))
            return Task.FromResult(document);

        // The receiver of Map is 'b'
        var receiverB = mapMemberAccess.Expression;

        // Build: Result.Combine(a, b)
        var combineCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName("Result"),
                    SyntaxFactory.IdentifierName("Combine")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(new[]
                    {
                        SyntaxFactory.Argument(receiverA.WithoutTrivia()),
                        SyntaxFactory.Argument(receiverB.WithoutTrivia())
                    })))
            .WithLeadingTrivia(outerBindInvocation.GetLeadingTrivia())
            .WithTrailingTrivia(outerBindInvocation.GetTrailingTrivia());

        var newRoot = root.ReplaceNode(outerBindInvocation, combineCall);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static ExpressionSyntax? GetLambdaBodyExpression(SyntaxNode lambda)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            if (simple.Body is ExpressionSyntax expr)
                return expr;

            if (simple.Body is BlockSyntax block && block.Statements.Count == 1 &&
                block.Statements[0] is ReturnStatementSyntax returnStmt)
                return returnStmt.Expression;
        }

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            if (parenthesized.Body is ExpressionSyntax expr)
                return expr;

            if (parenthesized.Body is BlockSyntax block && block.Statements.Count == 1 &&
                block.Statements[0] is ReturnStatementSyntax returnStmt)
                return returnStmt.Expression;
        }

        return null;
    }
}
