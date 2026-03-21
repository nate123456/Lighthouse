using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferCombineOverTupleAssemblyAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0071";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer Combine over manual tuple assembly via Bind+Map",
        "Manual tuple assembly via Bind+Map detected. Use Result.Combine(a, b) for independent operations.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Assembling tuples manually with a.Bind(x => b.Map(y => (x, y))) can be replaced with Result.Combine(a, b) when the operations are independent.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var invocation = (InvocationExpressionSyntax)context.Node;

        // Check if this is a .Bind(...) call
        if (!IsMethodCall(invocation, "Bind"))
            return;

        // Get the lambda argument to Bind
        var bindLambda = GetSingleLambdaArgument(invocation);
        if (bindLambda == null)
            return;

        var bindParameterName = GetLambdaParameterName(bindLambda);
        if (bindParameterName == null)
            return;

        // Get the lambda body expression
        var bodyExpression = GetLambdaBodyExpression(bindLambda);
        if (bodyExpression == null)
            return;

        // Check if the body is a .Map(...) call
        if (bodyExpression is not InvocationExpressionSyntax mapInvocation)
            return;

        if (!IsMethodCall(mapInvocation, "Map"))
            return;

        // Get the Map lambda
        var mapLambda = GetSingleLambdaArgument(mapInvocation);
        if (mapLambda == null)
            return;

        // Check if the Map lambda creates a tuple
        var mapBody = GetLambdaBodyExpression(mapLambda);
        if (mapBody is not TupleExpressionSyntax)
            return;

        // Check if the Map receiver does NOT reference the outer Bind lambda parameter
        // The receiver is the expression before .Map(...)
        if (mapInvocation.Expression is not MemberAccessExpressionSyntax mapMemberAccess)
            return;

        var mapReceiver = mapMemberAccess.Expression;
        if (ExpressionReferencesParameter(mapReceiver, bindParameterName))
            return; // Dependent — do not fire

        // Independent tuple assembly detected
        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
    }

    private static bool IsMethodCall(InvocationExpressionSyntax invocation, string methodName)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            return memberAccess.Name.Identifier.ValueText == methodName;

        return false;
    }

    private static SyntaxNode? GetSingleLambdaArgument(InvocationExpressionSyntax invocation)
    {
        if (invocation.ArgumentList.Arguments.Count != 1)
            return null;

        var argument = invocation.ArgumentList.Arguments[0].Expression;

        if (argument is SimpleLambdaExpressionSyntax || argument is ParenthesizedLambdaExpressionSyntax)
            return argument;

        return null;
    }

    private static string? GetLambdaParameterName(SyntaxNode lambda)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
            return simple.Parameter.Identifier.ValueText;

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized &&
            parenthesized.ParameterList.Parameters.Count == 1)
            return parenthesized.ParameterList.Parameters[0].Identifier.ValueText;

        return null;
    }

    private static ExpressionSyntax? GetLambdaBodyExpression(SyntaxNode lambda)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            if (simple.Body is ExpressionSyntax expr)
                return expr;

            if (simple.Body is BlockSyntax block && block.Statements.Count == 1)
            {
                if (block.Statements[0] is ReturnStatementSyntax returnStmt)
                    return returnStmt.Expression;
            }
        }

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            if (parenthesized.Body is ExpressionSyntax expr)
                return expr;

            if (parenthesized.Body is BlockSyntax block && block.Statements.Count == 1)
            {
                if (block.Statements[0] is ReturnStatementSyntax returnStmt)
                    return returnStmt.Expression;
            }
        }

        return null;
    }

    /// <summary>
    /// Checks whether any <see cref="IdentifierNameSyntax"/> in the given expression matches
    /// the parameter name. Does not descend into nested lambdas.
    /// </summary>
    private static bool ExpressionReferencesParameter(ExpressionSyntax expression, string parameterName)
    {
        foreach (var node in expression.DescendantNodesAndSelf())
        {
            if (node is SimpleLambdaExpressionSyntax || node is ParenthesizedLambdaExpressionSyntax)
                continue;

            if (node is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == parameterName)
                return true;
        }

        return false;
    }
}
