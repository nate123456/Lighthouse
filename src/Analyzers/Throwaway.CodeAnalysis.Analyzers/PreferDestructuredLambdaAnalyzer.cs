using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferDestructuredLambdaAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0062";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer destructured lambda parameters over tuple member access",
        "Use destructured lambda parameters instead of tuple member access. Write .Map((a, b) => a) instead of .Map(t => t.Item1).",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Destructured lambda parameters improve readability when working with Result<ValueTuple> types.");

    private static readonly string[] ChainMethods = { "Map", "Bind", "Tap" };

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

        // Must be a member access like result.Map(...)
        if (!(invocation.Expression is MemberAccessExpressionSyntax memberAccess))
            return;

        var methodName = memberAccess.Name.Identifier.ValueText;
        if (!ChainMethods.Contains(methodName))
            return;

        // Verify the receiver is a Result type
        var receiverType = context.SemanticModel.GetTypeInfo(memberAccess.Expression).Type;
        if (!ResultTypeFacts.IsResult(receiverType))
            return;

        // Check that the Result's type argument is a ValueTuple
        if (!IsResultOfValueTuple(receiverType))
            return;

        // Check the argument is a lambda with a single parameter
        if (invocation.ArgumentList.Arguments.Count != 1)
            return;

        var argument = invocation.ArgumentList.Arguments[0].Expression;

        // Handle SimpleLambdaExpression (single param: t => ...)
        if (argument is SimpleLambdaExpressionSyntax simpleLambda)
        {
            var paramName = simpleLambda.Parameter.Identifier.ValueText;
            if (LambdaBodyAccessesTupleItems(simpleLambda.Body, paramName))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
            }
        }
        // Handle ParenthesizedLambdaExpression with a single parameter: (t) => ...
        else if (argument is ParenthesizedLambdaExpressionSyntax parenLambda &&
                 parenLambda.ParameterList.Parameters.Count == 1)
        {
            var paramName = parenLambda.ParameterList.Parameters[0].Identifier.ValueText;
            if (LambdaBodyAccessesTupleItems(parenLambda.Body, paramName))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
            }
        }
    }

    private static bool IsResultOfValueTuple(ITypeSymbol? type)
    {
        if (type == null) return false;

        // Unwrap Task/ValueTask
        if (type is INamedTypeSymbol taskType &&
            taskType.TypeArguments.Length == 1 &&
            taskType.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks" &&
            (taskType.Name == "Task" || taskType.Name == "ValueTask"))
        {
            type = taskType.TypeArguments[0];
        }

        // Must be Result<T> where T is a ValueTuple
        if (type is INamedTypeSymbol namedType &&
            namedType.IsGenericType &&
            namedType.TypeArguments.Length == 1)
        {
            var innerType = namedType.TypeArguments[0];
            return IsValueTupleType(innerType);
        }

        return false;
    }

    private static bool IsValueTupleType(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named)
        {
            var fullName = named.OriginalDefinition.ContainingNamespace?.ToDisplayString();
            return fullName == "System" && named.OriginalDefinition.Name == "ValueTuple" && named.TypeArguments.Length >= 2;
        }

        return false;
    }

    private static bool LambdaBodyAccessesTupleItems(CSharpSyntaxNode body, string parameterName)
    {
        // Look for accesses like t.Item1, t.Item2, etc. on the lambda parameter
        var memberAccesses = body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>();

        foreach (var access in memberAccesses)
        {
            if (access.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText == parameterName &&
                IsTupleItemAccess(access.Name.Identifier.ValueText))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTupleItemAccess(string memberName)
    {
        // Match Item1, Item2, ..., Item7, Rest
        if (memberName == "Rest") return true;
        if (memberName.StartsWith("Item") && memberName.Length > 4)
        {
            var suffix = memberName.Substring(4);
            return int.TryParse(suffix, out var n) && n >= 1;
        }

        return false;
    }
}
