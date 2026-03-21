using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class CombineArityAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0063";
    private const int ArityThreshold = 8;

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Combine arity exceeds recommended limit",
        "Combine arity exceeds 7. Consider grouping related values into a record or class instead of nesting Combine calls.",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Nesting Result.Combine calls with 8 or more total elements suggests the values should be grouped into a domain type.");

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

        // Only analyze outermost Combine calls to avoid double-reporting
        if (IsNestedInsideCombine(invocation))
            return;

        if (!IsCombineCall(invocation))
            return;

        var totalArity = CountTotalArity(invocation);
        if (totalArity >= ArityThreshold)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
        }
    }

    private static bool IsCombineCall(InvocationExpressionSyntax invocation)
    {
        // Match Result.Combine(...) — static call via member access on "Result"
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Combine")
        {
            // Check if the target is "Result" (simple identifier) or a qualified name ending in "Result"
            if (memberAccess.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == "Result")
            {
                return true;
            }

            // Also handle fully qualified: Throwaway.Core.Result.Combine(...)
            if (memberAccess.Expression is MemberAccessExpressionSyntax qualifiedAccess &&
                qualifiedAccess.Name.Identifier.ValueText == "Result")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNestedInsideCombine(InvocationExpressionSyntax invocation)
    {
        // Walk up through argument lists to see if we're nested inside another Combine call
        var current = invocation.Parent;
        while (current != null)
        {
            if (current is ArgumentSyntax arg &&
                arg.Parent is ArgumentListSyntax argList &&
                argList.Parent is InvocationExpressionSyntax parentInvocation &&
                IsCombineCall(parentInvocation))
            {
                return true;
            }

            // Stop at statement/member boundaries
            if (current is StatementSyntax || current is MemberDeclarationSyntax)
                break;

            current = current.Parent;
        }

        return false;
    }

    private static int CountTotalArity(InvocationExpressionSyntax combineInvocation)
    {
        var totalArity = 0;

        foreach (var argument in combineInvocation.ArgumentList.Arguments)
        {
            if (argument.Expression is InvocationExpressionSyntax nestedInvocation &&
                IsCombineCall(nestedInvocation))
            {
                // Recursively count nested Combine arity
                totalArity += CountTotalArity(nestedInvocation);
            }
            else
            {
                // Each non-Combine argument counts as 1
                totalArity += 1;
            }
        }

        return totalArity;
    }
}
