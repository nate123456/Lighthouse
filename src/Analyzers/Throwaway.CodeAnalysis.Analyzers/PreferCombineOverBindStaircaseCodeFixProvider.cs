using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PreferCombineOverBindStaircaseCodeFixProvider))]
[Shared]
public class PreferCombineOverBindStaircaseCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(PreferCombineOverBindStaircaseAnalyzer.DiagnosticId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var node = root.FindNode(diagnostic.Location.SourceSpan);
        if (node == null) return;

        var codeAction = CodeAction.Create(
            "Refactor to Result.Combine()",
            c => AddTodoCommentAsync(context.Document, root, node, c),
            "RefactorToResultCombineBindStaircase");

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

        // Preserve existing indentation
        foreach (var trivia in leadingTrivia)
        {
            if (trivia.IsKind(SyntaxKind.WhitespaceTrivia))
            {
                indentation = indentation.Add(trivia);
            }
        }

        var todoComment = SyntaxFactory.Comment("// TODO: Refactor to Result.Combine()");
        var newTrivia = indentation
            .Add(todoComment)
            .Add(SyntaxFactory.EndOfLine("\n"))
            .AddRange(leadingTrivia);

        var newNode = node.WithLeadingTrivia(newTrivia);
        var newRoot = root.ReplaceNode(node, newNode);

        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }
}
