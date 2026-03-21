using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultTapPatternCodeFixProvider))]
[Shared]
public class ResultTapPatternCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(ResultTapPatternAnalyzer.SideEffectInResultChainId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var diagnosticSpan = diagnostic.Location.SourceSpan;
        var node = root.FindNode(diagnosticSpan);

        if (node == null) return;

        // Handle side effects in method body (between Result operations)
        if (node is ExpressionStatementSyntax expressionStatement)
        {
            var containingMethod = expressionStatement.FirstAncestorOrSelf<MethodDeclarationSyntax>();
            if (containingMethod != null) RegisterExtractToTapFix(context, root, expressionStatement, containingMethod, diagnostic);
        }
        // Handle side effects in lambda expressions within Result chains
        else if (node.FirstAncestorOrSelf<LambdaExpressionSyntax>() is LambdaExpressionSyntax lambda)
        {
            var containingInvocation = lambda.FirstAncestorOrSelf<InvocationExpressionSyntax>();
            if (containingInvocation != null) RegisterExtractLambdaSideEffectFix(context, root, node, lambda, containingInvocation, diagnostic);
        }
    }

    private static void RegisterExtractToTapFix(
        CodeFixContext context,
        SyntaxNode root,
        ExpressionStatementSyntax sideEffectStatement,
        MethodDeclarationSyntax containingMethod,
        Diagnostic diagnostic)
    {
        var codeAction = CodeAction.Create(
            "Extract side effect to Tap()",
            c => ExtractSideEffectToTap(context.Document, root, sideEffectStatement, containingMethod, c),
            "ExtractToTap");

        context.RegisterCodeFix(codeAction, diagnostic);

        // Also register TapAsync variant if the method is async
        if (containingMethod.Modifiers.Any(SyntaxKind.AsyncKeyword))
        {
            var asyncCodeAction = CodeAction.Create(
                "Extract side effect to TapAsync()",
                c => ExtractSideEffectToTapAsync(context.Document, root, sideEffectStatement, containingMethod, c),
                "ExtractToTapAsync");

            context.RegisterCodeFix(asyncCodeAction, diagnostic);
        }
    }

    private static void RegisterExtractLambdaSideEffectFix(
        CodeFixContext context,
        SyntaxNode root,
        SyntaxNode sideEffectNode,
        LambdaExpressionSyntax lambda,
        InvocationExpressionSyntax containingInvocation,
        Diagnostic diagnostic)
    {
        var codeAction = CodeAction.Create(
            "Extract side effect to separate Tap() call",
            c => ExtractLambdaSideEffectToTap(context.Document, root, sideEffectNode, lambda, containingInvocation, c),
            "ExtractLambdaToTap");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static async Task<Document> ExtractSideEffectToTap(
        Document document,
        SyntaxNode root,
        ExpressionStatementSyntax sideEffectStatement,
        MethodDeclarationSyntax containingMethod,
        CancellationToken cancellationToken)
    {
        // Find the Result variable that's being operated on
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        var resultVariable = FindResultVariableInScope(semanticModel, containingMethod, sideEffectStatement);
        if (resultVariable == null) return document;

        // Create the Tap() call
        var tapCall = CreateTapCall(sideEffectStatement, resultVariable, false);

        // Find the Result operation that should have the Tap() call inserted
        var insertionPoint = FindResultOperationInsertionPoint(containingMethod, sideEffectStatement, resultVariable);
        if (insertionPoint == null) return document;

        // Replace the Result operation with a chain that includes Tap()
        var newStatement = CreateResultChainWithTap(insertionPoint, tapCall);

        // Remove the original side effect statement and update the Result operation
        var newMethod = containingMethod
            .RemoveNode(sideEffectStatement, SyntaxRemoveOptions.KeepNoTrivia)
            ?.ReplaceNode(insertionPoint, newStatement);

        if (newMethod == null) return document;

        var newRoot = root.ReplaceNode(containingMethod, newMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ExtractSideEffectToTapAsync(
        Document document,
        SyntaxNode root,
        ExpressionStatementSyntax sideEffectStatement,
        MethodDeclarationSyntax containingMethod,
        CancellationToken cancellationToken)
    {
        // Similar to ExtractSideEffectToTap but uses TapAsync
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        var resultVariable = FindResultVariableInScope(semanticModel, containingMethod, sideEffectStatement);
        if (resultVariable == null) return document;

        var tapCall = CreateTapCall(sideEffectStatement, resultVariable, true);
        var insertionPoint = FindResultOperationInsertionPoint(containingMethod, sideEffectStatement, resultVariable);
        if (insertionPoint == null) return document;

        var newStatement = CreateResultChainWithTap(insertionPoint, tapCall);

        var newMethod = containingMethod
            .RemoveNode(sideEffectStatement, SyntaxRemoveOptions.KeepNoTrivia)
            ?.ReplaceNode(insertionPoint, newStatement);

        if (newMethod == null) return document;

        var newRoot = root.ReplaceNode(containingMethod, newMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ExtractLambdaSideEffectToTap(
        Document document,
        SyntaxNode root,
        SyntaxNode sideEffectNode,
        LambdaExpressionSyntax lambda,
        InvocationExpressionSyntax containingInvocation,
        CancellationToken cancellationToken)
    {
        // Extract side effect from lambda and create a separate Tap() call
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        // Create a simplified lambda without the side effect
        var simplifiedLambda = RemoveSideEffectFromLambda(lambda, sideEffectNode);
        if (simplifiedLambda == null) return document;

        // Create a Tap() call with the extracted side effect
        var tapCall = CreateTapCallFromSideEffect(sideEffectNode, lambda, false);

        // Create the new method chain: originalChain.Tap(sideEffect).OriginalMethod(simplifiedLambda)
        var newChain = CreateChainWithExtractedTap(containingInvocation, tapCall, simplifiedLambda);

        var newRoot = root.ReplaceNode(containingInvocation, newChain);
        return document.WithSyntaxRoot(newRoot);
    }

    private static string? FindResultVariableInScope(
        SemanticModel semanticModel,
        MethodDeclarationSyntax method,
        ExpressionStatementSyntax sideEffectStatement)
    {
        // Find Result variables declared before the side effect statement
        var declarations = method.DescendantNodes()
            .OfType<VariableDeclarationSyntax>()
            .Where(d => d.SpanStart < sideEffectStatement.SpanStart);

        foreach (var declaration in declarations)
        {
            var typeInfo = semanticModel.GetTypeInfo(declaration.Type);
            if (IsResultType(typeInfo.Type)) return declaration.Variables.FirstOrDefault()?.Identifier.ValueText;
        }

        return null;
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static StatementSyntax? FindResultOperationInsertionPoint(
        MethodDeclarationSyntax method,
        ExpressionStatementSyntax sideEffectStatement,
        string resultVariable)
    {
        // Find the Result operation that comes before or after the side effect
        var statements = method.Body?.Statements ?? default;
        var sideEffectIndex = statements.IndexOf(sideEffectStatement);

        // Look backwards for a Result operation
        for (var i = sideEffectIndex - 1; i >= 0; i--)
            if (IsResultOperation(statements[i], resultVariable))
                return statements[i];

        // Look forwards for a Result operation
        for (var i = sideEffectIndex + 1; i < statements.Count; i++)
            if (IsResultOperation(statements[i], resultVariable))
                return statements[i];

        return null;
    }

    private static bool IsResultOperation(StatementSyntax statement, string resultVariable)
    {
        // Check if this statement operates on the Result variable
        var memberAccesses = statement.DescendantNodes().OfType<MemberAccessExpressionSyntax>();
        foreach (var memberAccess in memberAccesses)
            if (memberAccess.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == resultVariable)
            {
                var memberName = memberAccess.Name.Identifier.ValueText;
                if (IsResultMethod(memberName))
                    return true;
            }

        // Check for assignments to the Result variable
        var assignments = statement.DescendantNodes().OfType<AssignmentExpressionSyntax>();
        return assignments.Any(a => a.Left is IdentifierNameSyntax id && id.Identifier.ValueText == resultVariable);
    }

    private static bool IsResultMethod(string methodName) => methodName is "Bind" or "BindAsync" or "Map" or "MapAsync" or
        "Match" or "MatchAsync" or "Ensure" or "EnsureAsync" or
        "Tap" or "TapAsync";

    private static InvocationExpressionSyntax CreateTapCall(
        ExpressionStatementSyntax sideEffectStatement,
        string resultVariable,
        bool isAsync)
    {
        var methodName = isAsync ? "TapAsync" : "Tap";

        // Extract the expression from the side effect statement
        var sideEffectExpression = sideEffectStatement.Expression;

        // Create lambda parameter (assuming single parameter based on Result<T>)
        var parameter = SyntaxFactory.Parameter(SyntaxFactory.Identifier("x"));

        // Create lambda body
        var lambdaBody = isAsync && sideEffectExpression is AwaitExpressionSyntax
            ? sideEffectExpression
            : sideEffectExpression;

        var lambda = SyntaxFactory.SimpleLambdaExpression(parameter, lambdaBody);

        // Create the Tap() method call
        var tapCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(resultVariable),
                    SyntaxFactory.IdentifierName(methodName)))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Argument(lambda))));

        return tapCall;
    }

    private static StatementSyntax CreateResultChainWithTap(StatementSyntax originalStatement, InvocationExpressionSyntax tapCall)
    {
        // If the original statement is an assignment, modify the right-hand side
        if (originalStatement is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment })
        {
            var newAssignment = assignment.WithRight(
                SyntaxFactory.InvocationExpression(
                    SyntaxFactory.MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        SyntaxFactory.ParenthesizedExpression(tapCall),
                        ((MemberAccessExpressionSyntax)((InvocationExpressionSyntax)assignment.Right).Expression).Name)));

            return SyntaxFactory.ExpressionStatement(newAssignment);
        }

        return originalStatement;
    }

    private static LambdaExpressionSyntax? RemoveSideEffectFromLambda(LambdaExpressionSyntax lambda, SyntaxNode sideEffectNode)
    {
        if (lambda.Body is BlockSyntax block)
        {
            var statementToRemove = sideEffectNode.FirstAncestorOrSelf<StatementSyntax>();
            if (statementToRemove != null)
            {
                var newBlock = block.RemoveNode(statementToRemove, SyntaxRemoveOptions.KeepNoTrivia);
                if (newBlock != null) return lambda.WithBody(newBlock);
            }
        }
        else if (lambda.Body is ExpressionSyntax expression)
        {
            // For expression lambdas with side effects, this is more complex
            // For now, return null to indicate we can't handle this case
            return null;
        }

        return null;
    }

    private static InvocationExpressionSyntax CreateTapCallFromSideEffect(
        SyntaxNode sideEffectNode,
        LambdaExpressionSyntax originalLambda,
        bool isAsync)
    {
        var methodName = isAsync ? "TapAsync" : "Tap";

        // Get the lambda parameter
        var parameter = originalLambda is SimpleLambdaExpressionSyntax simpleLambda
            ? simpleLambda.Parameter
            : ((ParenthesizedLambdaExpressionSyntax)originalLambda).ParameterList.Parameters.FirstOrDefault();

        if (parameter == null) parameter = SyntaxFactory.Parameter(SyntaxFactory.Identifier("x"));

        // Create lambda with just the side effect
        var sideEffectStatement = sideEffectNode as StatementSyntax ??
                                  SyntaxFactory.ExpressionStatement((ExpressionSyntax)sideEffectNode);

        var lambdaBody = SyntaxFactory.Block(sideEffectStatement);
        var tapLambda = SyntaxFactory.SimpleLambdaExpression(parameter, lambdaBody);

        // Create placeholder for the method chain (this will be replaced with actual receiver)
        return SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName("placeholder"),
                    SyntaxFactory.IdentifierName(methodName)))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Argument(tapLambda))));
    }

    private static InvocationExpressionSyntax CreateChainWithExtractedTap(
        InvocationExpressionSyntax originalInvocation,
        InvocationExpressionSyntax tapCall,
        LambdaExpressionSyntax simplifiedLambda)
    {
        // Get the receiver of the original invocation
        var receiver = originalInvocation.Expression is MemberAccessExpressionSyntax memberAccess
            ? memberAccess.Expression
            : SyntaxFactory.IdentifierName("result");

        // Create the Tap call with the correct receiver
        var tapCallWithReceiver = tapCall.WithExpression(
            ((MemberAccessExpressionSyntax)tapCall.Expression).WithExpression(receiver));

        // Create the chained call: receiver.Tap(...).OriginalMethod(simplifiedLambda)
        var originalMethod = originalInvocation.Expression is MemberAccessExpressionSyntax originalMemberAccess
            ? originalMemberAccess.Name
            : SyntaxFactory.IdentifierName("Map");

        var chainedCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    tapCallWithReceiver,
                    originalMethod))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Argument(simplifiedLambda))));

        return chainedCall;
    }
}
