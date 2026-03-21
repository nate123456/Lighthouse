using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class EmptyTapErrorAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0067";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Empty TapError body",
        "TapError has an empty body. Remove the TapError call or add error handling logic.",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "TapError with an empty lambda body has no effect. Either remove the call or add error handling logic.");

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

        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return;

        var methodName = memberAccess.Name.Identifier.ValueText;
        if (methodName != "TapError" && methodName != "TapErrorAsync")
            return;

        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count == 0)
            return;

        var argument = arguments[0].Expression;

        if (HasEmptyLambdaBody(argument))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
        }
    }

    private static bool HasEmptyLambdaBody(ExpressionSyntax expression)
    {
        BlockSyntax? block = null;

        switch (expression)
        {
            case SimpleLambdaExpressionSyntax simpleLambda:
                block = simpleLambda.Body as BlockSyntax;
                break;
            case ParenthesizedLambdaExpressionSyntax parenthesizedLambda:
                block = parenthesizedLambda.Body as BlockSyntax;
                break;
        }

        return block != null && block.Statements.Count == 0;
    }
}
