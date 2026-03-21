using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PreferTrySelectOverLoopCodeFixProvider))]
[Shared]
public class PreferTrySelectOverLoopCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(PreferTrySelectOverLoopAnalyzer.DiagnosticId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        // The diagnostic is reported on the foreach keyword token, find the ForEachStatementSyntax
        var node = root.FindNode(diagnostic.Location.SourceSpan);
        if (node == null) return;

        var forEachStatement = node as ForEachStatementSyntax;
        if (forEachStatement == null)
            forEachStatement = node.FirstAncestorOrSelf<ForEachStatementSyntax>();
        if (forEachStatement == null) return;

        var codeAction = CodeAction.Create(
            "Refactor to .TrySelect()",
            c => AddTodoCommentAsync(context.Document, root, forEachStatement, c),
            "RefactorToTrySelect");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static Task<Document> AddTodoCommentAsync(
        Document document,
        SyntaxNode root,
        SyntaxNode node,
        CancellationToken cancellationToken)
    {
        var leadingTrivia = node.GetLeadingTrivia();
        var indentation = SyntaxTriviaList.Empty;

        foreach (var trivia in leadingTrivia)
        {
            if (trivia.IsKind(SyntaxKind.WhitespaceTrivia))
            {
                indentation = indentation.Add(trivia);
            }
        }

        var todoComment = SyntaxFactory.Comment("// TODO: Refactor to .TrySelect()");
        var newTrivia = indentation
            .Add(todoComment)
            .Add(SyntaxFactory.EndOfLine("\n"))
            .AddRange(leadingTrivia);

        var newNode = node.WithLeadingTrivia(newTrivia);
        var newRoot = root.ReplaceNode(node, newNode);

        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }
}
