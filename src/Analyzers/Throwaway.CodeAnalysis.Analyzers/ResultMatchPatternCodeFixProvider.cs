using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultMatchPatternCodeFixProvider))]
[Shared]
public class ResultMatchPatternCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(
            ResultMatchPatternAnalyzer.ImperativeResultHandlingId,
            ResultMatchPatternAnalyzer.ControllerActionMappingId,
            ResultMatchPatternAnalyzer.NestedResultHandlingId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        foreach (var diagnostic in context.Diagnostics)
        {
            var diagnosticSpan = diagnostic.Location.SourceSpan;
            var node = root.FindNode(diagnosticSpan);

            switch (diagnostic.Id)
            {
                case ResultMatchPatternAnalyzer.ImperativeResultHandlingId:
                    RegisterImperativeResultFix(context, root, node, diagnostic);
                    break;

                case ResultMatchPatternAnalyzer.ControllerActionMappingId:
                    RegisterControllerActionFix(context, root, node, diagnostic);
                    break;

                case ResultMatchPatternAnalyzer.NestedResultHandlingId:
                    RegisterNestedResultFix(context, root, node, diagnostic);
                    break;
            }
        }
    }

    private static void RegisterImperativeResultFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not IfStatementSyntax ifStatement)
            return;

        var action = CodeAction.Create(
            "Replace with Match() pattern",
            c => ReplaceWithMatchPattern(context.Document, root, ifStatement, c),
            "ReplaceWithMatch");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterControllerActionFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var action = CodeAction.Create(
            "Replace with Match() for ActionResult mapping",
            c => ReplaceWithControllerMatch(context.Document, root, node, c),
            "ReplaceWithControllerMatch");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterNestedResultFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var action = CodeAction.Create(
            "Flatten with Bind() and Match()",
            c => FlattenNestedResults(context.Document, root, node, c),
            "FlattenNestedResults");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static async Task<Document> ReplaceWithMatchPattern(Document document, SyntaxNode root, IfStatementSyntax ifStatement,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        var resultVariable = ExtractResultVariable(ifStatement.Condition);
        if (resultVariable == null) return document;

        var successExpression = ExtractSuccessExpression(ifStatement.Statement);
        var failureExpression = ExtractFailureExpression(ifStatement.Else?.Statement);

        if (successExpression == null || failureExpression == null)
            return document;

        // Create Match() expression
        var matchExpression = CreateMatchExpression(resultVariable, successExpression, failureExpression);

        // Replace the if statement with the match expression
        var newRoot = root.ReplaceNode(ifStatement, SyntaxFactory.ExpressionStatement(matchExpression));
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ReplaceWithControllerMatch(Document document, SyntaxNode root, SyntaxNode node,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        if (node is not IfStatementSyntax ifStatement)
            return document;

        var resultVariable = ExtractResultVariable(ifStatement.Condition);
        if (resultVariable == null) return document;

        // Create controller-specific Match() pattern
        var okExpression = SyntaxFactory.SimpleLambdaExpression(
            SyntaxFactory.Parameter(SyntaxFactory.Identifier("_")),
            SyntaxFactory.InvocationExpression(SyntaxFactory.IdentifierName("Ok"))
                .WithArgumentList(
                    SyntaxFactory.ArgumentList(
                        SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.Argument(
                                SyntaxFactory.MemberAccessExpression(
                                    SyntaxKind.SimpleMemberAccessExpression,
                                    SyntaxFactory.IdentifierName(resultVariable),
                                    SyntaxFactory.IdentifierName("Value")))))));

        var badRequestExpression = SyntaxFactory.SimpleLambdaExpression(
            SyntaxFactory.Parameter(SyntaxFactory.Identifier("error")),
            SyntaxFactory.InvocationExpression(SyntaxFactory.IdentifierName("BadRequest"))
                .WithArgumentList(
                    SyntaxFactory.ArgumentList(
                        SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.Argument(
                                SyntaxFactory.MemberAccessExpression(
                                    SyntaxKind.SimpleMemberAccessExpression,
                                    SyntaxFactory.IdentifierName("error"),
                                    SyntaxFactory.IdentifierName("Message")))))));

        var matchExpression = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(resultVariable),
                    SyntaxFactory.IdentifierName("Match")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(
                    [
                        SyntaxFactory.Argument(okExpression)
                            .WithNameColon(SyntaxFactory.NameColon("onSuccess")),
                        SyntaxFactory.Argument(badRequestExpression)
                            .WithNameColon(SyntaxFactory.NameColon("onFailure"))
                    ])));

        var returnStatement = SyntaxFactory.ReturnStatement(matchExpression);
        var newRoot = root.ReplaceNode(ifStatement, returnStatement);
        return document.WithSyntaxRoot(newRoot);
    }

    private static Task<Document> FlattenNestedResults(Document document, SyntaxNode root, SyntaxNode node, CancellationToken cancellationToken)
    {
        // This is a more complex transformation that would require significant analysis
        // For now, we'll provide a simpler placeholder that suggests the pattern
        var comment = SyntaxFactory.Comment("// TODO: Consider flattening nested Result checks with Bind() chains and Match()");
        var commentTrivia = SyntaxFactory.SyntaxTrivia(SyntaxKind.SingleLineCommentTrivia, comment.ToString());

        if (node is IfStatementSyntax ifStatement)
        {
            var newIfStatement = ifStatement.WithLeadingTrivia(ifStatement.GetLeadingTrivia().Add(commentTrivia));
            var newRoot = root.ReplaceNode(ifStatement, newIfStatement);
            return Task.FromResult(document.WithSyntaxRoot(newRoot));
        }

        return Task.FromResult(document);
    }

    private static string? ExtractResultVariable(ExpressionSyntax condition) => condition switch
    {
        // result.IsSuccess
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax identifier } => identifier.Identifier.ValueText,
        // !result.IsSuccess  
        PrefixUnaryExpressionSyntax { Operand: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax identifier } } => identifier.Identifier
            .ValueText,
        _ => null
    };

    private static ExpressionSyntax? ExtractSuccessExpression(StatementSyntax statement)
    {
        var statements = GetBlockStatements(statement);
        var returnStatement = statements.OfType<ReturnStatementSyntax>().FirstOrDefault();
        return returnStatement?.Expression;
    }

    private static ExpressionSyntax? ExtractFailureExpression(StatementSyntax? statement)
    {
        if (statement == null) return null;

        var statements = GetBlockStatements(statement);
        var returnStatement = statements.OfType<ReturnStatementSyntax>().FirstOrDefault();
        return returnStatement?.Expression;
    }

    private static InvocationExpressionSyntax CreateMatchExpression(string resultVariable, ExpressionSyntax successExpression,
        ExpressionSyntax failureExpression)
    {
        // Create lambda expressions for success and failure cases
        var successLambda = CreateLambdaFromExpression(successExpression, false);
        var failureLambda = CreateLambdaFromExpression(failureExpression, true);

        // Create the Match() call
        return SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(resultVariable),
                    SyntaxFactory.IdentifierName("Match")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(
                    [
                        SyntaxFactory.Argument(successLambda)
                            .WithNameColon(SyntaxFactory.NameColon("onSuccess")),
                        SyntaxFactory.Argument(failureLambda)
                            .WithNameColon(SyntaxFactory.NameColon("onFailure"))
                    ])));
    }

    private static LambdaExpressionSyntax CreateLambdaFromExpression(ExpressionSyntax expression, bool isFailureCase)
    {
        // For success case: () => expression
        // For failure case: error => expression (with error parameter)

        if (isFailureCase)
        {
            // Replace result.Error references with just error
            var modifiedExpression = ReplaceResultErrorReferences(expression);
            return SyntaxFactory.SimpleLambdaExpression(
                SyntaxFactory.Parameter(SyntaxFactory.Identifier("error")),
                modifiedExpression);
        }
        else
        {
            // Replace result.Value references with just the value or use parameter
            var modifiedExpression = ReplaceResultValueReferences(expression);
            return SyntaxFactory.ParenthesizedLambdaExpression(
                SyntaxFactory.ParameterList(),
                modifiedExpression);
        }
    }

    private static ExpressionSyntax ReplaceResultErrorReferences(ExpressionSyntax expression)
    {
        // Simple replacement - in a full implementation, this would use a syntax rewriter
        var expressionText = expression.ToString();
        if (expressionText.Contains(".Error"))
        {
            expressionText = expressionText.Replace(".Error", "");
            return SyntaxFactory.ParseExpression(expressionText);
        }

        return expression;
    }

    private static ExpressionSyntax ReplaceResultValueReferences(ExpressionSyntax expression)
    {
        // Simple replacement - in a full implementation, this would use a syntax rewriter  
        var expressionText = expression.ToString();
        if (expressionText.Contains(".Value"))
        {
            expressionText = expressionText.Replace(".Value", "");
            return SyntaxFactory.ParseExpression(expressionText);
        }

        return expression;
    }

    private static StatementSyntax[] GetBlockStatements(StatementSyntax statement) => statement switch
    {
        BlockSyntax block => block.Statements.ToArray(),
        _ => [statement]
    };
}