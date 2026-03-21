using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PreferOrElseOverFallbackCodeFixProvider))]
[Shared]
public class PreferOrElseOverFallbackCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(PreferOrElseOverFallbackAnalyzer.DiagnosticId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var node = root.FindNode(diagnostic.Location.SourceSpan);
        if (node == null) return;

        var ifStatement = node as IfStatementSyntax;
        if (ifStatement == null)
            ifStatement = node.FirstAncestorOrSelf<IfStatementSyntax>();
        if (ifStatement == null) return;

        var codeAction = CodeAction.Create(
            "Use .OrElse()",
            c => TransformToOrElseAsync(context.Document, root, ifStatement, c),
            "UseOrElse");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static Task<Document> TransformToOrElseAsync(
        Document document,
        SyntaxNode root,
        IfStatementSyntax ifStatement,
        CancellationToken cancellationToken)
    {
        // Extract the variable name from the condition
        var variableName = GetVariableNameFromCondition(ifStatement.Condition);
        if (variableName == null)
            return Task.FromResult(document);

        // Extract the fallback expression from the body
        var fallbackExpression = GetFallbackExpression(ifStatement.Statement);
        if (fallbackExpression == null)
            return Task.FromResult(document);

        // Build: variableName = variableName.OrElse(() => fallbackExpr);
        var orElseCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(variableName),
                    SyntaxFactory.IdentifierName("OrElse")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Argument(
                            SyntaxFactory.ParenthesizedLambdaExpression(
                                SyntaxFactory.ParameterList(),
                                fallbackExpression)))));

        var assignment = SyntaxFactory.AssignmentExpression(
            SyntaxKind.SimpleAssignmentExpression,
            SyntaxFactory.IdentifierName(variableName),
            orElseCall);

        var newStatement = SyntaxFactory.ExpressionStatement(assignment)
            .WithLeadingTrivia(ifStatement.GetLeadingTrivia())
            .WithTrailingTrivia(ifStatement.GetTrailingTrivia());

        var newRoot = root.ReplaceNode(ifStatement, newStatement);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static string? GetVariableNameFromCondition(ExpressionSyntax condition)
    {
        // Pattern: result.IsFailure
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsFailure" &&
            memberAccess.Expression is IdentifierNameSyntax identifier)
        {
            return identifier.Identifier.ValueText;
        }

        // Pattern: !result.IsSuccess
        if (condition is PrefixUnaryExpressionSyntax unary &&
            unary.IsKind(SyntaxKind.LogicalNotExpression) &&
            unary.Operand is MemberAccessExpressionSyntax negatedAccess &&
            negatedAccess.Name.Identifier.ValueText == "IsSuccess" &&
            negatedAccess.Expression is IdentifierNameSyntax negatedIdentifier)
        {
            return negatedIdentifier.Identifier.ValueText;
        }

        return null;
    }

    private static ExpressionSyntax? GetFallbackExpression(StatementSyntax statement)
    {
        // Get the target statement (unwrap block if needed)
        StatementSyntax targetStatement;
        if (statement is BlockSyntax block)
        {
            if (block.Statements.Count != 1)
                return null;
            targetStatement = block.Statements[0];
        }
        else
        {
            targetStatement = statement;
        }

        // Must be an expression statement with an assignment
        if (!(targetStatement is ExpressionStatementSyntax expressionStatement))
            return null;

        if (!(expressionStatement.Expression is AssignmentExpressionSyntax assignment))
            return null;

        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
            return null;

        // Return the right-hand side (the fallback expression)
        return assignment.Right;
    }
}
