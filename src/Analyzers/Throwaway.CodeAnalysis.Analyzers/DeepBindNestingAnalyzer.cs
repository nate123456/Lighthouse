using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class DeepBindNestingAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0066";
    private const int DepthThreshold = 5;

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Deeply nested Bind chain detected",
        "Bind chain is {0} levels deep. Consider using Result.Combine() for independent operations or breaking into smaller methods.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Deeply nested Bind chains reduce readability. Consider flattening with Result.Combine() or extracting helper methods.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var invocation = (InvocationExpressionSyntax)context.Node;

        if (!IsBindCall(invocation))
            return;

        // Only report on outermost Bind calls to avoid double-reporting
        if (IsNestedInsideBindLambda(invocation))
            return;

        // Count the depth of nested Bind calls within lambdas
        var depth = CountBindDepth(invocation);
        if (depth >= DepthThreshold)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), depth.ToString()));
        }
    }

    private static bool IsBindCall(InvocationExpressionSyntax invocation)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            var name = memberAccess.Name.Identifier.ValueText;
            return name == "Bind" || name == "BindAsync";
        }

        return false;
    }

    private static bool IsNestedInsideBindLambda(InvocationExpressionSyntax invocation)
    {
        // Walk up through ancestors to see if we're inside a lambda argument of a Bind call
        var current = invocation.Parent;
        while (current != null)
        {
            // If we hit a lambda expression, check if its parent chain leads to a Bind call
            if (current is LambdaExpressionSyntax lambda)
            {
                var lambdaParent = lambda.Parent;

                // Lambda is an argument: lambda -> argument -> argumentlist -> invocation
                if (lambdaParent is ArgumentSyntax arg &&
                    arg.Parent is ArgumentListSyntax argList &&
                    argList.Parent is InvocationExpressionSyntax parentInvocation &&
                    IsBindCall(parentInvocation))
                {
                    return true;
                }
            }

            // Stop at method/type boundaries
            if (current is MethodDeclarationSyntax ||
                current is LocalFunctionStatementSyntax ||
                current is TypeDeclarationSyntax)
            {
                break;
            }

            current = current.Parent;
        }

        return false;
    }

    private static int CountBindDepth(InvocationExpressionSyntax bindInvocation)
    {
        // Start at depth 1 for this Bind call
        var maxChildDepth = 0;

        // Look for Bind calls inside lambda arguments of this Bind
        foreach (var argument in bindInvocation.ArgumentList.Arguments)
        {
            if (argument.Expression is LambdaExpressionSyntax lambda)
            {
                var childDepth = FindMaxBindDepthInBody(lambda.Body);
                if (childDepth > maxChildDepth)
                    maxChildDepth = childDepth;
            }
        }

        return 1 + maxChildDepth;
    }

    private static int FindMaxBindDepthInBody(SyntaxNode body)
    {
        var maxDepth = 0;

        // Find all Bind invocations in the lambda body (direct children, not nested in other lambdas)
        foreach (var descendant in body.DescendantNodes())
        {
            // Skip nested lambdas — they'll be counted by their own Bind call's recursion
            if (descendant is LambdaExpressionSyntax)
                continue;

            if (descendant is InvocationExpressionSyntax invocation && IsBindCall(invocation))
            {
                // Check this Bind isn't inside a nested lambda within the body
                if (!IsInsideNestedLambda(invocation, body))
                {
                    var depth = CountBindDepth(invocation);
                    if (depth > maxDepth)
                        maxDepth = depth;
                }
            }
        }

        return maxDepth;
    }

    private static bool IsInsideNestedLambda(SyntaxNode node, SyntaxNode boundary)
    {
        var current = node.Parent;
        while (current != null && current != boundary)
        {
            if (current is LambdaExpressionSyntax)
                return true;

            current = current.Parent;
        }

        return false;
    }
}
