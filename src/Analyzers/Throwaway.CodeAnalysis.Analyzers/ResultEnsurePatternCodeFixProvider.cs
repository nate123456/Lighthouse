using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultEnsurePatternCodeFixProvider))]
[Shared]
public class ResultEnsurePatternCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(
            ResultEnsurePatternAnalyzer.ManualValidationAfterSuccessId,
            ResultEnsurePatternAnalyzer.ValidationInConditionalId,
            ResultEnsurePatternAnalyzer.SequentialValidationId);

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
                case ResultEnsurePatternAnalyzer.ValidationInConditionalId:
                    RegisterValidationInConditionalFix(context, root, node, diagnostic);
                    break;
                case ResultEnsurePatternAnalyzer.ManualValidationAfterSuccessId:
                    RegisterManualValidationFix(context, root, node, diagnostic);
                    break;
                case ResultEnsurePatternAnalyzer.SequentialValidationId:
                    RegisterSequentialValidationFix(context, root, node, diagnostic);
                    break;
            }
        }
    }

    private static void RegisterValidationInConditionalFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is BinaryExpressionSyntax binaryExpr && binaryExpr.IsKind(SyntaxKind.LogicalAndExpression))
        {
            var title = "Convert to .Ensure() pattern";
            var action = CodeAction.Create(
                title,
                c => ConvertBinaryExpressionToEnsure(context.Document, root, binaryExpr, c),
                title);

            context.RegisterCodeFix(action, diagnostic);
        }
        else if (node is ConditionalExpressionSyntax conditionalExpr)
        {
            var title = "Convert conditional to .Ensure() pattern";
            var action = CodeAction.Create(
                title,
                c => ConvertConditionalToEnsure(context.Document, root, conditionalExpr, c),
                title);

            context.RegisterCodeFix(action, diagnostic);
        }
    }

    private static void RegisterManualValidationFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is IfStatementSyntax ifStatement)
        {
            var title = "Convert to .Ensure() pattern";
            var action = CodeAction.Create(
                title,
                c => ConvertIfStatementToEnsure(context.Document, root, ifStatement, c),
                title);

            context.RegisterCodeFix(action, diagnostic);
        }
    }

    private static void RegisterSequentialValidationFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var title = "Convert to .EnsureAll() pattern";
        var action = CodeAction.Create(
            title,
            c => ConvertSequentialValidationToEnsureAll(context.Document, root, node, c),
            title);

        context.RegisterCodeFix(action, diagnostic);
    }

    private static async Task<Document> ConvertBinaryExpressionToEnsure(Document document, SyntaxNode root, BinaryExpressionSyntax binaryExpr,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        // Extract result variable and validation predicate
        var (resultExpression, validationPredicate) = ExtractResultAndValidation(binaryExpr, semanticModel);
        if (resultExpression == null || validationPredicate == null) return document;

        // Find the containing statement to replace
        var containingStatement = binaryExpr.FirstAncestorOrSelf<StatementSyntax>();
        if (containingStatement == null) return document;

        // Create the .Ensure() call
        var ensureCall = CreateEnsureExpression(resultExpression, validationPredicate);

        // Replace the containing statement with the .Ensure() pattern
        var newStatement = CreateEnsureStatement(containingStatement, ensureCall);
        var newRoot = root.ReplaceNode(containingStatement, newStatement);

        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ConvertConditionalToEnsure(Document document, SyntaxNode root, ConditionalExpressionSyntax conditionalExpr,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        if (conditionalExpr.Condition is BinaryExpressionSyntax binaryCondition &&
            binaryCondition.IsKind(SyntaxKind.LogicalAndExpression))
        {
            var (resultExpression, validationPredicate) = ExtractResultAndValidation(binaryCondition, semanticModel);
            if (resultExpression == null || validationPredicate == null) return document;

            // Create the .Ensure() call
            var ensureCall = CreateEnsureExpression(resultExpression, validationPredicate);

            // Replace the conditional expression
            var newRoot = root.ReplaceNode(conditionalExpr, ensureCall);
            return document.WithSyntaxRoot(newRoot);
        }

        return document;
    }

    private static async Task<Document> ConvertIfStatementToEnsure(Document document, SyntaxNode root, IfStatementSyntax ifStatement,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        // Find the parent if statement that checks IsSuccess
        var parentIf = ifStatement.Parent?.Parent as IfStatementSyntax;
        if (parentIf == null) return document;

        var validationPredicate = ifStatement.Condition;
        var resultExpression = ExtractResultFromSuccessCheck(parentIf.Condition, semanticModel);
        if (resultExpression == null) return document;

        // Create the .Ensure() call
        var ensureCall = CreateEnsureExpression(resultExpression, validationPredicate);

        // Replace the parent if statement with the .Ensure() pattern
        var newStatement = CreateEnsureStatement(parentIf, ensureCall);
        var newRoot = root.ReplaceNode(parentIf, newStatement);

        return document.WithSyntaxRoot(newRoot);
    }

    private static Task<Document> ConvertSequentialValidationToEnsureAll(Document document, SyntaxNode root, SyntaxNode node,
        CancellationToken cancellationToken) =>
        // This is a more complex transformation that would require analyzing multiple statements
        // For now, we'll provide a basic implementation that suggests using EnsureAll
        Task.FromResult(document);

    private static (ExpressionSyntax? result, ExpressionSyntax? validation) ExtractResultAndValidation(BinaryExpressionSyntax binaryExpr,
        SemanticModel semanticModel)
    {
        var left = binaryExpr.Left;
        var right = binaryExpr.Right;

        // Check if left side is result.IsSuccess
        if (IsResultSuccessCheck(left, semanticModel))
        {
            var resultExpression = ExtractResultFromSuccessCheck(left, semanticModel);
            return (resultExpression, right);
        }

        return (null, null);
    }

    private static ExpressionSyntax? ExtractResultFromSuccessCheck(SyntaxNode node, SemanticModel semanticModel)
    {
        if (node is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            if (IsResultType(typeInfo.Type)) return memberAccess.Expression;
        }

        return null;
    }

    private static bool IsResultSuccessCheck(SyntaxNode node, SemanticModel semanticModel)
    {
        if (node is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return IsResultType(typeInfo.Type);
        }

        return false;
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static InvocationExpressionSyntax CreateEnsureExpression(ExpressionSyntax resultExpression, ExpressionSyntax validationPredicate)
    {
        // Create lambda expression from validation predicate
        var lambdaParameter = SyntaxFactory.Parameter(SyntaxFactory.Identifier("x"));
        var lambdaBody = TransformValidationToLambda(validationPredicate);
        var lambda = SyntaxFactory.SimpleLambdaExpression(lambdaParameter, lambdaBody);

        // Create error argument (placeholder for now)
        var errorArgument = SyntaxFactory.ParseExpression("Error.Create(ConsumerDomainErrors.SchemaPropertyValidationFailed)");

        // Create .Ensure() call
        var ensureCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    resultExpression,
                    SyntaxFactory.IdentifierName("Ensure")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(
                    [
                        SyntaxFactory.Argument(lambda),
                        SyntaxFactory.Argument(errorArgument)
                    ])));

        return ensureCall;
    }

    private static ExpressionSyntax TransformValidationToLambda(ExpressionSyntax validationPredicate)
    {
        // Transform result.Value to x in the validation predicate
        var transformer = new ValidationPredicateTransformer();
        return (ExpressionSyntax)transformer.Visit(validationPredicate);
    }

    private static StatementSyntax CreateEnsureStatement(StatementSyntax originalStatement, InvocationExpressionSyntax ensureCall)
    {
        if (originalStatement is ReturnStatementSyntax) return SyntaxFactory.ReturnStatement(ensureCall);

        if (originalStatement is ExpressionStatementSyntax) return SyntaxFactory.ExpressionStatement(ensureCall);

        // For other statement types, create an expression statement
        return SyntaxFactory.ExpressionStatement(ensureCall);
    }

    private class ValidationPredicateTransformer : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
        {
            // Replace result.Value with x
            if (node.Name.Identifier.ValueText == "Value" &&
                node.Expression is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Name.Identifier.ValueText == "IsSuccess") return SyntaxFactory.IdentifierName("x");

            if (node.Name.Identifier.ValueText == "Value")
            {
                // Check if this might be a result.Value access
                var expressionText = node.Expression.ToString();
                if (expressionText.Contains("result")) return SyntaxFactory.IdentifierName("x");
            }

            return base.VisitMemberAccessExpression(node);
        }
    }
}
