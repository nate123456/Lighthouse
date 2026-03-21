using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferCombineOverBindStaircaseAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0060";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer Combine over Bind staircase for independent operations",
        "Independent operations are nested inside Bind. Use Result.Combine() instead of a Bind staircase for independent operations.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "When operations inside a Bind lambda do not depend on the lambda parameter, they can be composed with Result.Combine() for clarity and parallelism.");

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
        if (!IsBindCall(invocation))
            return;

        // Get the lambda argument
        var lambda = GetLambdaArgument(invocation);
        if (lambda == null)
            return;

        // Get the lambda parameter name
        var parameterName = GetLambdaParameterName(lambda);
        if (parameterName == null)
            return;

        // Get the immediate child expression of the lambda body
        var bodyExpression = GetLambdaBodyExpression(lambda);
        if (bodyExpression == null)
            return;

        // Get the receiver of any chained call (the immediate child expression)
        // For `IndependentOp().Bind(b => ...)`, the immediate child is `IndependentOp()`
        // For `DependentOp(a).Bind(b => ...)`, the immediate child is `DependentOp(a)`
        var immediateExpression = GetImmediateExpression(bodyExpression);
        if (immediateExpression == null)
            return;

        // Check if the immediate expression references the lambda parameter
        if (ExpressionReferencesParameter(immediateExpression, parameterName))
            return; // Dependent — do not fire

        // Independent operation detected — fire the diagnostic
        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
    }

    private static bool IsBindCall(InvocationExpressionSyntax invocation)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            return memberAccess.Name.Identifier.ValueText == "Bind";

        return false;
    }

    private static SyntaxNode? GetLambdaArgument(InvocationExpressionSyntax invocation)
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

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            if (parenthesized.ParameterList.Parameters.Count == 1)
                return parenthesized.ParameterList.Parameters[0].Identifier.ValueText;
        }

        return null;
    }

    private static ExpressionSyntax? GetLambdaBodyExpression(SyntaxNode lambda)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            if (simple.Body is ExpressionSyntax expr)
                return expr;

            if (simple.Body is BlockSyntax block)
                return GetFirstStatementExpression(block);
        }

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            if (parenthesized.Body is ExpressionSyntax expr)
                return expr;

            if (parenthesized.Body is BlockSyntax block)
                return GetFirstStatementExpression(block);
        }

        return null;
    }

    private static ExpressionSyntax? GetFirstStatementExpression(BlockSyntax block)
    {
        if (block.Statements.Count == 0)
            return null;

        var first = block.Statements[0];

        if (first is ReturnStatementSyntax returnStatement)
            return returnStatement.Expression;

        if (first is ExpressionStatementSyntax expressionStatement)
            return expressionStatement.Expression;

        return null;
    }

    /// <summary>
    /// Gets the immediate/outermost expression in a chain.
    /// For <c>IndependentOp().Bind(b => Use(a, b))</c>, returns <c>IndependentOp()</c>.
    /// For <c>_service.DoSomething().Bind(b => ...)</c>, returns <c>_service.DoSomething()</c>.
    /// </summary>
    private static ExpressionSyntax? GetImmediateExpression(ExpressionSyntax body)
    {
        // If the body is a method chain like `Something().Bind(...)`, we want the receiver `Something()`
        if (body is InvocationExpressionSyntax invocation &&
            invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            // This is a chained call: receiver.MethodName(args)
            // The immediate expression is the receiver
            return memberAccess.Expression;
        }

        // If the body itself is a simple invocation like `DoSomething()` with no further chain,
        // then the whole expression is the immediate expression
        return body;
    }

    /// <summary>
    /// Checks whether any <see cref="IdentifierNameSyntax"/> in the given expression matches
    /// the lambda parameter name. Only checks the immediate expression, not nested lambdas.
    /// </summary>
    private static bool ExpressionReferencesParameter(ExpressionSyntax expression, string parameterName)
    {
        // Check all identifier names in the expression (excluding nested lambdas)
        foreach (var node in expression.DescendantNodesAndSelf())
        {
            // Stop descending into nested lambdas
            if (node is SimpleLambdaExpressionSyntax || node is ParenthesizedLambdaExpressionSyntax)
                continue;

            if (node is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == parameterName)
                return true;
        }

        return false;
    }
}
