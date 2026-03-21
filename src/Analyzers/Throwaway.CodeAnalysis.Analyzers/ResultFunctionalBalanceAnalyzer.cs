using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResultFunctionalBalanceAnalyzer : DiagnosticAnalyzer
{
    public const string BindUsedForTapId = "THR330";
    public const string MapReturnsResultId = "THR331";

    private static readonly DiagnosticDescriptor BindUsedForTapRule = new(
        BindUsedForTapId,
        "Use Tap for side effects",
        "Bind/BindAsync lambda returns the original Result; prefer Tap/TapAsync to keep transformations explicit",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Bind should only be used when the lambda transforms the value into a new Result. Returning the original Result hides intent and is more expressive as Tap.");

    private static readonly DiagnosticDescriptor MapReturnsResultRule = new(
        MapReturnsResultId,
        "Map lambda returns Result",
        "Map/MapAsync lambda returns a Result; use Bind/BindAsync to avoid nested Results",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Map should project values. When a lambda returns Result<T> it produces Result<Result<T>> and should be converted to Bind.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(BindUsedForTapRule, MapReturnsResultRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        var methodName = methodSymbol?.Name ?? invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            _ => null
        };

        if (methodName is null)
            return;

        if (methodName is "Bind" or "BindAsync")
        {
            var lambda = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression as LambdaExpressionSyntax;
            var receiverSymbol = GetReceiverSymbol(invocation, context.SemanticModel);
            if (lambda != null && LambdaReturnsOriginalResult(lambda, receiverSymbol, context.SemanticModel))
            {
                context.ReportDiagnostic(Diagnostic.Create(BindUsedForTapRule, lambda.GetLocation()));
            }

            return;
        }

        if (methodName is "Map" or "MapAsync")
        {
            var lambda = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression as LambdaExpressionSyntax;
            if (lambda == null)
                return;

            var delegateType = context.SemanticModel.GetTypeInfo(lambda).ConvertedType as INamedTypeSymbol;
            var returnType = delegateType?.DelegateInvokeMethod?.ReturnType;

            if (ResultTypeFacts.IsResult(returnType))
                context.ReportDiagnostic(Diagnostic.Create(MapReturnsResultRule, lambda.GetLocation()));
        }
    }

    private static bool LambdaReturnsOriginalResult(LambdaExpressionSyntax lambda, ISymbol? receiverSymbol, SemanticModel semanticModel)
    {
        var parameterNames = GetParameterNames(lambda);
        return lambda switch
        {
            SimpleLambdaExpressionSyntax simple when ReturnsParameterOrReceiver(simple.Body, parameterNames, receiverSymbol, semanticModel) => true,
            ParenthesizedLambdaExpressionSyntax parenthesized when ReturnsParameterOrReceiver(parenthesized.Body, parameterNames, receiverSymbol, semanticModel) => true,
            SimpleLambdaExpressionSyntax simple when receiverSymbol != null && ReturnsReceiver(simple.Body, receiverSymbol, semanticModel) => true,
            ParenthesizedLambdaExpressionSyntax parenthesized when receiverSymbol != null && ReturnsReceiver(parenthesized.Body, receiverSymbol, semanticModel) => true,
            _ => false
        };
    }

    private static bool ReturnsParameterOrReceiver(CSharpSyntaxNode body, ImmutableHashSet<string> parameterNames, ISymbol? receiverSymbol, SemanticModel semanticModel)
    {
        return body switch
        {
            IdentifierNameSyntax identifier => parameterNames.Contains(identifier.Identifier.ValueText) || IsReceiverReference(identifier, receiverSymbol, semanticModel),
            InvocationExpressionSyntax invocation when ReturnsResultSuccess(invocation, parameterNames, receiverSymbol, semanticModel) => true,
            BlockSyntax block => block.DescendantNodes().OfType<ReturnStatementSyntax>().All(returnStatement =>
                returnStatement.Expression != null &&
                (IsParameterReference(returnStatement.Expression, parameterNames) ||
                 IsReceiverReference(returnStatement.Expression, receiverSymbol, semanticModel) ||
                 ReturnsResultSuccess(returnStatement.Expression as InvocationExpressionSyntax, parameterNames, receiverSymbol, semanticModel))),
            _ => false
        };
    }

    private static bool ReturnsReceiver(CSharpSyntaxNode body, ISymbol receiverSymbol, SemanticModel semanticModel)
    {
        return body switch
        {
            IdentifierNameSyntax identifier => IsReceiverReference(identifier, receiverSymbol, semanticModel),
            BlockSyntax block => block.DescendantNodes().OfType<ReturnStatementSyntax>().All(returnStatement =>
                returnStatement.Expression != null && IsReceiverReference(returnStatement.Expression, receiverSymbol, semanticModel)),
            _ => false
        };
    }

    private static bool ReturnsResultSuccess(InvocationExpressionSyntax? invocation, ImmutableHashSet<string> parameterNames, ISymbol? receiverSymbol, SemanticModel semanticModel)
    {
        if (invocation == null)
            return false;

        if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return false;

        if (method.Name != "Success")
            return false;

        var argument = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        return argument != null && (IsParameterReference(argument, parameterNames) || IsReceiverReference(argument, receiverSymbol, semanticModel));
    }

    private static bool IsParameterReference(ExpressionSyntax expression, ImmutableHashSet<string> parameterNames)
    {
        return expression switch
        {
            IdentifierNameSyntax identifier => parameterNames.Contains(identifier.Identifier.ValueText),
            _ => false
        };
    }

    private static bool IsReceiverReference(ExpressionSyntax expression, ISymbol? receiverSymbol, SemanticModel semanticModel)
    {
        if (receiverSymbol == null)
            return false;

        if (expression is not IdentifierNameSyntax identifier)
            return false;

        var symbol = semanticModel.GetSymbolInfo(identifier).Symbol;
        return SymbolEqualityComparer.Default.Equals(symbol, receiverSymbol);
    }

    private static ImmutableHashSet<string> GetParameterNames(LambdaExpressionSyntax lambda)
    {
        return lambda switch
        {
            SimpleLambdaExpressionSyntax simple => ImmutableHashSet.Create(simple.Parameter.Identifier.ValueText),
            ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters.Count == 0
                ? ImmutableHashSet<string>.Empty
                : parenthesized.ParameterList.Parameters.Select(p => p.Identifier.ValueText).ToImmutableHashSet(),
            _ => ImmutableHashSet<string>.Empty
        };
    }
    private static ISymbol? GetReceiverSymbol(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            return semanticModel.GetSymbolInfo(memberAccess.Expression).Symbol;

        return null;
    }
}
