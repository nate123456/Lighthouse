using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultBindPatternCodeFixProvider))]
[Shared]
public class ResultBindPatternCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(
            ResultBindPatternAnalyzer.NestedIfPatternId,
            ResultBindPatternAnalyzer.SequentialOperationsId,
            ResultBindPatternAnalyzer.ManualErrorPropagationId,
            ResultBindPatternAnalyzer.EarlyReturnPatternId);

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
                case ResultBindPatternAnalyzer.NestedIfPatternId:
                    RegisterNestedIfPatternFix(context, root, node, diagnostic);
                    break;

                case ResultBindPatternAnalyzer.SequentialOperationsId:
                    RegisterSequentialOperationsFix(context, root, node, diagnostic);
                    break;

                case ResultBindPatternAnalyzer.ManualErrorPropagationId:
                    RegisterManualErrorPropagationFix(context, root, node, diagnostic);
                    break;

                case ResultBindPatternAnalyzer.EarlyReturnPatternId:
                    RegisterEarlyReturnPatternFix(context, root, node, diagnostic);
                    break;
            }
        }
    }

    private static void RegisterNestedIfPatternFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not IfStatementSyntax ifStatement) return;

        var action = CodeAction.Create(
            "Convert to Bind() chain",
            c => ConvertNestedIfToBindAsync(context.Document, root, ifStatement, c),
            "ConvertToBindChain");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterSequentialOperationsFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var action = CodeAction.Create(
            "Convert sequential operations to Bind() chain",
            c => ConvertSequentialOperationsToBindAsync(context.Document, root, node, c),
            "ConvertSequentialToBindChain");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterManualErrorPropagationFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var action = CodeAction.Create(
            "Remove manual error propagation (use Bind() instead)",
            c => RemoveManualErrorPropagationAsync(context.Document, root, node, c),
            "RemoveManualErrorPropagation");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterEarlyReturnPatternFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        var action = CodeAction.Create(
            "Convert to Bind() composition",
            c => ConvertEarlyReturnToBindAsync(context.Document, root, node, c),
            "ConvertEarlyReturnToBind");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static async Task<Document> ConvertNestedIfToBindAsync(Document document, SyntaxNode root, IfStatementSyntax ifStatement,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        // Find the method containing this if statement
        var containingMethod = ifStatement.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null) return document;

        // Try to convert nested if patterns to bind chains
        var convertedMethod = ConvertMethodToBindPattern(containingMethod, semanticModel);
        if (convertedMethod == null) return document;

        var newRoot = root.ReplaceNode(containingMethod, convertedMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ConvertSequentialOperationsToBindAsync(Document document, SyntaxNode root, SyntaxNode node,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        var containingMethod = node.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null) return document;

        var convertedMethod = ConvertSequentialOperationsToBindChain(containingMethod, semanticModel);
        if (convertedMethod == null) return document;

        var newRoot = root.ReplaceNode(containingMethod, convertedMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    private static Task<Document> RemoveManualErrorPropagationAsync(Document document, SyntaxNode root, SyntaxNode node,
        CancellationToken cancellationToken)
    {
        // For manual error propagation, we'll suggest removing the early return
        // and letting Bind() handle the error propagation automatically
        if (node is not IfStatementSyntax ifStatement) return Task.FromResult(document);

        var containingMethod = ifStatement.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null) return Task.FromResult(document);

        // Remove the if statement that manually checks for errors
        var newMethod = containingMethod.RemoveNode(ifStatement, SyntaxRemoveOptions.KeepNoTrivia);
        if (newMethod == null) return Task.FromResult(document);

        var newRoot = root.ReplaceNode(containingMethod, newMethod);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static async Task<Document> ConvertEarlyReturnToBindAsync(Document document, SyntaxNode root, SyntaxNode node,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return document;

        var containingMethod = node.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null) return document;

        var convertedMethod = ConvertEarlyReturnsToBindPattern(containingMethod, semanticModel);
        if (convertedMethod == null) return document;

        var newRoot = root.ReplaceNode(containingMethod, convertedMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    private static MethodDeclarationSyntax? ConvertMethodToBindPattern(MethodDeclarationSyntax method, SemanticModel semanticModel)
    {
        if (method.Body == null) return null;

        // Look for the pattern: if (result.IsSuccess) { nested operations }
        var ifStatements = method.Body.DescendantNodes().OfType<IfStatementSyntax>().ToList();

        foreach (var ifStatement in ifStatements)
        {
            if (!IsResultSuccessCheck(ifStatement.Condition, semanticModel)) continue;

            // Try to extract the bind chain from nested if statements
            var bindChain = ExtractBindChainFromNestedIfs(ifStatement, semanticModel);
            if (bindChain != null)
            {
                // Create a new method body with the bind chain
                var returnStatement = SyntaxFactory.ReturnStatement(bindChain)
                    .WithLeadingTrivia(SyntaxFactory.Whitespace("        "));

                var newBody = SyntaxFactory.Block(returnStatement)
                    .WithOpenBraceToken(method.Body.OpenBraceToken)
                    .WithCloseBraceToken(method.Body.CloseBraceToken);

                return method.WithBody(newBody);
            }
        }

        return null;
    }

    private static MethodDeclarationSyntax? ConvertSequentialOperationsToBindChain(MethodDeclarationSyntax method, SemanticModel semanticModel)
    {
        if (method.Body == null) return null;

        // Find sequential Result operations and convert them to a bind chain
        var statements = method.Body.Statements;
        var resultOperations = new List<(string varName, ExpressionSyntax operation)>();

        foreach (var statement in statements)
            if (statement is LocalDeclarationStatementSyntax localDecl)
                foreach (var variable in localDecl.Declaration.Variables)
                    if (variable.Initializer?.Value != null && IsResultReturningCall(variable.Initializer.Value, semanticModel))
                        resultOperations.Add((variable.Identifier.ValueText, variable.Initializer.Value));

        if (resultOperations.Count < 2) return null;

        // Create a bind chain from the operations
        var bindChain = CreateBindChainFromOperations(resultOperations);
        if (bindChain == null) return null;

        var returnStatement = SyntaxFactory.ReturnStatement(bindChain)
            .WithLeadingTrivia(SyntaxFactory.Whitespace("        "));

        var newBody = SyntaxFactory.Block(returnStatement)
            .WithOpenBraceToken(method.Body.OpenBraceToken)
            .WithCloseBraceToken(method.Body.CloseBraceToken);

        return method.WithBody(newBody);
    }

    private static MethodDeclarationSyntax? ConvertEarlyReturnsToBindPattern(MethodDeclarationSyntax method, SemanticModel semanticModel) =>
        // This is a complex transformation that would require significant analysis
        // For now, we'll provide a simplified conversion
        ConvertMethodToBindPattern(method, semanticModel);

    private static ExpressionSyntax? ExtractBindChainFromNestedIfs(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        // This is a simplified implementation that handles basic cases
        // A full implementation would need to handle complex nested structures

        if (ifStatement.Condition is not MemberAccessExpressionSyntax memberAccess ||
            memberAccess.Name.Identifier.ValueText != "IsSuccess") return null;

        var resultVariable = memberAccess.Expression;

        // Look for simple transformation patterns in the if body
        if (ifStatement.Statement is BlockSyntax block && block.Statements.Count == 1)
            if (block.Statements[0] is ReturnStatementSyntax returnStatement &&
                returnStatement.Expression is InvocationExpressionSyntax invocation)
            {
                // Create a simple bind chain: result.Bind(value => operation(value))
                var bindCall = SyntaxFactory.InvocationExpression(
                        SyntaxFactory.MemberAccessExpression(
                            SyntaxKind.SimpleMemberAccessExpression,
                            resultVariable,
                            SyntaxFactory.IdentifierName("Bind")))
                    .WithArgumentList(
                        SyntaxFactory.ArgumentList(
                            SyntaxFactory.SingletonSeparatedList(
                                SyntaxFactory.Argument(
                                    SyntaxFactory.SimpleLambdaExpression(
                                        SyntaxFactory.Parameter(SyntaxFactory.Identifier("value")),
                                        invocation)))));

                return bindCall;
            }

        return null;
    }

    private static ExpressionSyntax? CreateBindChainFromOperations(List<(string varName, ExpressionSyntax operation)> operations)
    {
        if (operations.Count == 0) return null;

        var chain = operations[0].operation;

        for (var i = 1; i < operations.Count; i++)
        {
            var operation = operations[i].operation;

            // Create: .Bind(value => nextOperation)
            var lambdaParameter = SyntaxFactory.Parameter(SyntaxFactory.Identifier("value"));
            var lambda = SyntaxFactory.SimpleLambdaExpression(lambdaParameter, operation);

            var bindCall = SyntaxFactory.InvocationExpression(
                    SyntaxFactory.MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        chain,
                        SyntaxFactory.IdentifierName("Bind")))
                .WithArgumentList(
                    SyntaxFactory.ArgumentList(
                        SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(lambda))));

            chain = bindCall;
        }

        return chain;
    }

    private static bool IsResultSuccessCheck(SyntaxNode condition, SemanticModel semanticModel)
    {
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return IsResultType(typeInfo.Type);
        }

        return false;
    }

    private static bool IsResultReturningCall(SyntaxNode expression, SemanticModel semanticModel)
    {
        if (expression is InvocationExpressionSyntax invocation)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(invocation);
            if (symbolInfo.Symbol is IMethodSymbol method) return IsResultType(method.ReturnType);
        }

        return false;
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);
}
