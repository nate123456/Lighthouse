using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

/// <summary>
///     Code fix provider for BlockingAsyncResultCallsAnalyzer.
///     Provides fixes to convert blocking async calls to proper await patterns.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BlockingAsyncResultCallsCodeFixProvider))]
[Shared]
public class BlockingAsyncResultCallsCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(
            BlockingAsyncResultCallsAnalyzer.TaskResultPropertyId,
            BlockingAsyncResultCallsAnalyzer.TaskWaitMethodId,
            BlockingAsyncResultCallsAnalyzer.GetAwaiterGetResultId,
            BlockingAsyncResultCallsAnalyzer.BlockingInAsyncContextId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        var diagnostic = context.Diagnostics.FirstOrDefault(d => FixableDiagnosticIds.Contains(d.Id));
        if (diagnostic == null) return;

        var diagnosticSpan = diagnostic.Location.SourceSpan;
        var node = root.FindNode(diagnosticSpan);

        switch (diagnostic.Id)
        {
            case BlockingAsyncResultCallsAnalyzer.TaskResultPropertyId:
            case BlockingAsyncResultCallsAnalyzer.BlockingInAsyncContextId when node is MemberAccessExpressionSyntax:
                await RegisterTaskResultFixAsync(context, root, node as MemberAccessExpressionSyntax);
                break;

            case BlockingAsyncResultCallsAnalyzer.TaskWaitMethodId:
            case BlockingAsyncResultCallsAnalyzer.BlockingInAsyncContextId
                when node is InvocationExpressionSyntax invocation && IsWaitCall(invocation):
                await RegisterTaskWaitFixAsync(context, root, node as InvocationExpressionSyntax);
                break;

            case BlockingAsyncResultCallsAnalyzer.GetAwaiterGetResultId:
            case BlockingAsyncResultCallsAnalyzer.BlockingInAsyncContextId
                when node is InvocationExpressionSyntax invocation2 && IsGetAwaiterGetResultCall(invocation2):
                await RegisterGetAwaiterGetResultFixAsync(context, root, node as InvocationExpressionSyntax);
                break;
        }
    }

    private static async Task RegisterTaskResultFixAsync(CodeFixContext context, SyntaxNode root, MemberAccessExpressionSyntax? memberAccess)
    {
        if (memberAccess?.Name.Identifier.ValueText != "Result") return;

        var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return;

        // Create await expression
        var awaitExpression = SyntaxFactory.AwaitExpression(memberAccess.Expression)
            .WithLeadingTrivia(memberAccess.GetLeadingTrivia())
            .WithTrailingTrivia(memberAccess.GetTrailingTrivia());

        var action = CodeAction.Create(
            "Replace with 'await'",
            c => ReplaceNodeAndMakeMethodAsync(context.Document, root, memberAccess, awaitExpression, semanticModel, c),
            "ReplaceTaskResultWithAwait");

        context.RegisterCodeFix(action, context.Diagnostics);
    }

    private static async Task RegisterTaskWaitFixAsync(CodeFixContext context, SyntaxNode root, InvocationExpressionSyntax? invocation)
    {
        if (invocation?.Expression is not MemberAccessExpressionSyntax memberAccess) return;
        if (memberAccess.Name.Identifier.ValueText != "Wait") return;

        var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return;

        // Create await expression
        var awaitExpression = SyntaxFactory.AwaitExpression(memberAccess.Expression)
            .WithLeadingTrivia(invocation.GetLeadingTrivia())
            .WithTrailingTrivia(invocation.GetTrailingTrivia());

        var action = CodeAction.Create(
            "Replace with 'await'",
            c => ReplaceNodeAndMakeMethodAsync(context.Document, root, invocation, awaitExpression, semanticModel, c),
            "ReplaceTaskWaitWithAwait");

        context.RegisterCodeFix(action, context.Diagnostics);
    }

    private static async Task RegisterGetAwaiterGetResultFixAsync(CodeFixContext context, SyntaxNode root, InvocationExpressionSyntax? invocation)
    {
        if (invocation?.Expression is not MemberAccessExpressionSyntax getResultAccess) return;
        if (getResultAccess.Name.Identifier.ValueText != "GetResult") return;
        if (getResultAccess.Expression is not MemberAccessExpressionSyntax getAwaiterAccess) return;
        if (getAwaiterAccess.Name.Identifier.ValueText != "GetAwaiter") return;

        var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (semanticModel == null) return;

        // Create await expression
        var awaitExpression = SyntaxFactory.AwaitExpression(getAwaiterAccess.Expression)
            .WithLeadingTrivia(invocation.GetLeadingTrivia())
            .WithTrailingTrivia(invocation.GetTrailingTrivia());

        var action = CodeAction.Create(
            "Replace with 'await'",
            c => ReplaceNodeAndMakeMethodAsync(context.Document, root, invocation, awaitExpression, semanticModel, c),
            "ReplaceGetAwaiterGetResultWithAwait");

        context.RegisterCodeFix(action, context.Diagnostics);
    }


    private static async Task<Document> ReplaceNodeAndMakeMethodAsync(
        Document document,
        SyntaxNode root,
        SyntaxNode nodeToReplace,
        AwaitExpressionSyntax awaitExpression,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var newRoot = root.ReplaceNode(nodeToReplace, awaitExpression);

        // Find the containing method and make it async if it isn't already
        var containingMethod = nodeToReplace.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod != null && !containingMethod.Modifiers.Any(SyntaxKind.AsyncKeyword))
        {
            var newMethod = await MakeMethodAsyncAsync(containingMethod, semanticModel);
            newRoot = newRoot.ReplaceNode(newRoot.FindNode(containingMethod.Span), newMethod);
        }

        // Check for local functions
        var localFunction = nodeToReplace.FirstAncestorOrSelf<LocalFunctionStatementSyntax>();
        if (localFunction != null && !localFunction.Modifiers.Any(SyntaxKind.AsyncKeyword))
        {
            var newLocalFunction = MakeLocalFunctionAsync(localFunction);
            newRoot = newRoot.ReplaceNode(newRoot.FindNode(localFunction.Span), newLocalFunction);
        }

        // Check for lambda expressions
        var lambda = nodeToReplace.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>();
        if (lambda != null && !lambda.Modifiers.Any(SyntaxKind.AsyncKeyword))
        {
            var newLambda = MakeLambdaAsync(lambda);
            newRoot = newRoot.ReplaceNode(newRoot.FindNode(lambda.Span), newLambda);
        }

        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<MethodDeclarationSyntax> MakeMethodAsyncAsync(MethodDeclarationSyntax method, SemanticModel semanticModel)
    {
        var asyncModifier = SyntaxFactory.Token(SyntaxKind.AsyncKeyword)
            .WithTrailingTrivia(SyntaxFactory.Space);

        var newModifiers = method.Modifiers.Add(asyncModifier);
        var newReturnType = await ConvertReturnTypeToTaskAsync(method.ReturnType, semanticModel);

        return method
            .WithModifiers(newModifiers)
            .WithReturnType(newReturnType);
    }

    private static LocalFunctionStatementSyntax MakeLocalFunctionAsync(LocalFunctionStatementSyntax localFunction)
    {
        var asyncModifier = SyntaxFactory.Token(SyntaxKind.AsyncKeyword)
            .WithTrailingTrivia(SyntaxFactory.Space);

        var newModifiers = localFunction.Modifiers.Add(asyncModifier);
        var newReturnType = ConvertReturnTypeToTask(localFunction.ReturnType);

        return localFunction
            .WithModifiers(newModifiers)
            .WithReturnType(newReturnType);
    }

    private static AnonymousFunctionExpressionSyntax MakeLambdaAsync(AnonymousFunctionExpressionSyntax lambda)
    {
        var asyncModifier = SyntaxFactory.Token(SyntaxKind.AsyncKeyword)
            .WithTrailingTrivia(SyntaxFactory.Space);

        var newModifiers = lambda.Modifiers.Add(asyncModifier);

        return lambda switch
        {
            SimpleLambdaExpressionSyntax simpleLambda => simpleLambda.WithModifiers(newModifiers),
            ParenthesizedLambdaExpressionSyntax parenLambda => parenLambda.WithModifiers(newModifiers),
            AnonymousMethodExpressionSyntax anonMethod => anonMethod.WithModifiers(newModifiers),
            _ => lambda
        };
    }

    private static Task<TypeSyntax> ConvertReturnTypeToTaskAsync(TypeSyntax returnType, SemanticModel semanticModel)
    {
        var typeInfo = semanticModel.GetTypeInfo(returnType);

        // void -> Task
        if (typeInfo.Type?.SpecialType == SpecialType.System_Void)
            return Task.FromResult<TypeSyntax>(SyntaxFactory.IdentifierName("Task"));

        // T -> Task<T>
        var taskType = SyntaxFactory.GenericName(SyntaxFactory.Identifier("Task"))
            .WithTypeArgumentList(
                SyntaxFactory.TypeArgumentList(
                    SyntaxFactory.SingletonSeparatedList(returnType)));

        return Task.FromResult<TypeSyntax>(taskType);
    }

    private static TypeSyntax ConvertReturnTypeToTask(TypeSyntax returnType)
    {
        // For local functions, we'll do a simple text-based conversion
        var returnTypeText = returnType.ToString();

        if (returnTypeText == "void") return SyntaxFactory.IdentifierName("Task");

        return SyntaxFactory.GenericName(SyntaxFactory.Identifier("Task"))
            .WithTypeArgumentList(
                SyntaxFactory.TypeArgumentList(
                    SyntaxFactory.SingletonSeparatedList(returnType)));
    }

    private static bool IsWaitCall(InvocationExpressionSyntax invocation) => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                                                                             memberAccess.Name.Identifier.ValueText == "Wait";

    private static bool IsGetAwaiterGetResultCall(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax getResultAccess &&
        getResultAccess.Name.Identifier.ValueText == "GetResult" &&
        getResultAccess.Expression is MemberAccessExpressionSyntax getAwaiterAccess &&
        getAwaiterAccess.Name.Identifier.ValueText == "GetAwaiter";
}