using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

/// <summary>
///     Analyzer that detects blocking async calls on Task&lt;Result&lt;T&gt;&gt; that can cause deadlocks.
///     Detects patterns like .Result, .Wait(), and .GetAwaiter().GetResult() usage.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BlockingAsyncResultCallsAnalyzer : DiagnosticAnalyzer
{
    // THR015: Task.Result property access on Task<Result<T>>
    public const string TaskResultPropertyId = "THR015";

    // THR016: Task.Wait() method call on Task<Result<T>>
    public const string TaskWaitMethodId = "THR016";

    // THR017: GetAwaiter().GetResult() pattern on Task<Result<T>>
    public const string GetAwaiterGetResultId = "THR017";

    // THR018: Blocking in async context (elevated severity)
    public const string BlockingInAsyncContextId = "THR018";


    public static readonly DiagnosticDescriptor TaskResultPropertyRule = new(
        TaskResultPropertyId,
        "Blocking call on Task<Result<T>>",
        "Calling .Result on Task<Result<T>> blocks the calling thread and can cause deadlocks. Use 'await' instead.",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Accessing .Result on Task<Result<T>> blocks the calling thread and can cause deadlocks in async contexts. Use 'await' instead to maintain non-blocking async patterns.");

    public static readonly DiagnosticDescriptor TaskWaitMethodRule = new(
        TaskWaitMethodId,
        "Blocking wait on Task<Result<T>>",
        "Calling .Wait() on Task<Result<T>> blocks the calling thread and can cause deadlocks. Use 'await' instead.",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Calling .Wait() on Task<Result<T>> blocks the calling thread and can cause deadlocks. Use 'await' instead for non-blocking async operations.");

    public static readonly DiagnosticDescriptor GetAwaiterGetResultRule = new(
        GetAwaiterGetResultId,
        "Blocking GetAwaiter().GetResult() on Task<Result<T>>",
        "Calling .GetAwaiter().GetResult() on Task<Result<T>> blocks the calling thread and can cause deadlocks. Use 'await' instead.",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Calling .GetAwaiter().GetResult() on Task<Result<T>> blocks the calling thread and can cause deadlocks. Use 'await' instead for proper async patterns.");

    public static readonly DiagnosticDescriptor BlockingInAsyncContextRule = new(
        BlockingInAsyncContextId,
        "Blocking async Result operations in async context",
        "Blocking async Result operations in async method '{0}' can cause deadlocks. Use await instead.",
        "Safety",
        DiagnosticSeverity.Error,
        true,
        "Blocking async Result operations within async methods can cause deadlocks. This is extremely dangerous and should be replaced with proper 'await' patterns.");


    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            TaskResultPropertyRule,
            TaskWaitMethodRule,
            GetAwaiterGetResultRule,
            BlockingInAsyncContextRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeMemberAccess, SyntaxKind.SimpleMemberAccessExpression);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeAwaitExpression, SyntaxKind.AwaitExpression);
    }

    private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context)
    {
        var memberAccess = (MemberAccessExpressionSyntax)context.Node;
        var memberName = memberAccess.Name.Identifier.ValueText;

        // Check for .Result property access
        if (memberName == "Result")
        {
            if (IsContinuationTaskParameter(memberAccess, context.SemanticModel))
                return;

            if (context.SemanticModel.GetSymbolInfo(memberAccess).Symbol is IPropertySymbol property &&
                IsTaskOfResultType(property.ContainingType) &&
                IsResultType(property.Type))
            {
                var diagnostic = CreateAppropriateResultDiagnostic(memberAccess, context);
                context.ReportDiagnostic(diagnostic);
            }
            else if (IsTaskOfResult(memberAccess.Expression, context.SemanticModel))
            {
                var diagnostic = CreateAppropriateResultDiagnostic(memberAccess, context);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        // Check for .Wait() method calls
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            var methodName = memberAccess.Name.Identifier.ValueText;

            if (methodName == "Wait")
            {
                if (IsTaskOfResult(memberAccess.Expression, context.SemanticModel))
                {
                    var diagnostic = CreateAppropriateWaitDiagnostic(invocation, context);
                    context.ReportDiagnostic(diagnostic);
                }
            }
            else if (methodName == "GetResult" && memberAccess.Expression is InvocationExpressionSyntax getAwaiterInvocation)
            {
                // Check for .GetAwaiter().GetResult() pattern
                if (getAwaiterInvocation.Expression is MemberAccessExpressionSyntax getAwaiterAccess &&
                    getAwaiterAccess.Name.Identifier.ValueText == "GetAwaiter")
                    if (IsTaskOfResult(getAwaiterAccess.Expression, context.SemanticModel))
                    {
                        var diagnostic = CreateAppropriateGetAwaiterGetResultDiagnostic(invocation, context);
                        context.ReportDiagnostic(diagnostic);
                    }
            }
        }
    }

    private static void AnalyzeAwaitExpression(SyntaxNodeAnalysisContext context)
    {
        var awaitExpression = (AwaitExpressionSyntax)context.Node;
        // This method is placeholder - ConfigureAwait rules removed as they're biased toward .NET Framework patterns
    }

    private static bool IsTaskOfResult(SyntaxNode expression, SemanticModel semanticModel)
    {
        var symbol = semanticModel.GetSymbolInfo(expression).Symbol;
        if (symbol is ILocalSymbol local && IsTaskOfResultType(local.Type))
            return true;
        if (symbol is IParameterSymbol parameter && IsTaskOfResultType(parameter.Type))
            return true;
        if (symbol is IPropertySymbol property && IsTaskOfResultType(property.Type))
            return true;

        var operation = semanticModel.GetOperation(expression);
        if (operation?.Type is ITypeSymbol opType && IsTaskOfResultType(opType))
            return true;

        var typeInfo = semanticModel.GetTypeInfo(expression);
        return IsTaskOfResultType(typeInfo.Type);
    }


    private static bool IsTaskOfResultType(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol namedType || !namedType.IsGenericType)
            return false;

        // Check if it's Task<T> first by checking namespace, name, and generic arity
        if (namedType.ContainingNamespace?.ToDisplayString() != "System.Threading.Tasks" ||
            namedType.Name != "Task" ||
            namedType.TypeArguments.Length != 1)
            return false;

        // Now check if T is Result<U>
        var taskArgument = namedType.TypeArguments[0];
        return IsResultType(taskArgument);
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static bool IsContinuationTaskParameter(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        if (memberAccess.Expression is not IdentifierNameSyntax identifier)
            return false;

        var lambda = identifier.FirstAncestorOrSelf<LambdaExpressionSyntax>();
        if (lambda == null)
            return false;

        var parameterSymbol = GetLambdaParameterSymbol(lambda, identifier, semanticModel);
        if (parameterSymbol == null)
            return false;

        if (lambda.Parent is not ArgumentSyntax argument ||
            argument.Parent is not ArgumentListSyntax argumentList ||
            argumentList.Parent is not InvocationExpressionSyntax invocation)
            return false;

        var symbolInfo = semanticModel.GetSymbolInfo(invocation);
        var continueSymbol = symbolInfo.Symbol as IMethodSymbol ??
                              symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
        if (continueSymbol == null)
            return false;

        if (continueSymbol.Name != "ContinueWith")
            return false;

        var containingType = continueSymbol.ContainingType;
        return containingType != null &&
               containingType.Name == "Task" &&
               containingType.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks";
    }

    private static IParameterSymbol? GetLambdaParameterSymbol(LambdaExpressionSyntax lambda, IdentifierNameSyntax identifier, SemanticModel semanticModel)
    {
        if (semanticModel.GetSymbolInfo(identifier).Symbol is IParameterSymbol parameterSymbol)
            return parameterSymbol;

        if (lambda is SimpleLambdaExpressionSyntax simpleLambda)
            return semanticModel.GetDeclaredSymbol(simpleLambda.Parameter) as IParameterSymbol;

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesizedLambda)
        {
            foreach (var parameter in parenthesizedLambda.ParameterList.Parameters)
                if (parameter.Identifier.ValueText == identifier.Identifier.ValueText)
                    return semanticModel.GetDeclaredSymbol(parameter) as IParameterSymbol;
        }

        return null;
    }

    private static bool IsInAsyncContext(SyntaxNode node)
    {
        // Check if we're inside an async method
        var method = node.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method?.Modifiers.Any(SyntaxKind.AsyncKeyword) == true)
            return true;

        // Check if we're inside an async local function
        var localFunction = node.FirstAncestorOrSelf<LocalFunctionStatementSyntax>();
        if (localFunction?.Modifiers.Any(SyntaxKind.AsyncKeyword) == true)
            return true;

        // Check if we're inside an async lambda/anonymous method
        var lambda = node.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>();
        if (lambda?.Modifiers.Any(SyntaxKind.AsyncKeyword) == true)
            return true;

        return false;
    }

    private static string GetContainingMethodName(SyntaxNode node)
    {
        var method = node.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method != null)
            return method.Identifier.ValueText;

        var localFunction = node.FirstAncestorOrSelf<LocalFunctionStatementSyntax>();
        if (localFunction != null)
            return localFunction.Identifier.ValueText;

        var lambda = node.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>();
        if (lambda != null)
            return "<anonymous lambda>";

        return "<unknown>";
    }


    private static Diagnostic CreateAppropriateResultDiagnostic(MemberAccessExpressionSyntax memberAccess, SyntaxNodeAnalysisContext context)
    {
        if (IsInAsyncContext(memberAccess))
        {
            var methodName = GetContainingMethodName(memberAccess);
            return Diagnostic.Create(
                BlockingInAsyncContextRule,
                memberAccess.GetLocation(),
                methodName);
        }

        return Diagnostic.Create(
            TaskResultPropertyRule,
            memberAccess.GetLocation());
    }

    private static Diagnostic CreateAppropriateWaitDiagnostic(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context)
    {
        if (IsInAsyncContext(invocation))
        {
            var methodName = GetContainingMethodName(invocation);
            return Diagnostic.Create(
                BlockingInAsyncContextRule,
                invocation.GetLocation(),
                methodName);
        }

        return Diagnostic.Create(
            TaskWaitMethodRule,
            invocation.GetLocation());
    }

    private static Diagnostic CreateAppropriateGetAwaiterGetResultDiagnostic(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context)
    {
        if (IsInAsyncContext(invocation))
        {
            var methodName = GetContainingMethodName(invocation);
            return Diagnostic.Create(
                BlockingInAsyncContextRule,
                invocation.GetLocation(),
                methodName);
        }

        return Diagnostic.Create(
            GetAwaiterGetResultRule,
            invocation.GetLocation());
    }
}
