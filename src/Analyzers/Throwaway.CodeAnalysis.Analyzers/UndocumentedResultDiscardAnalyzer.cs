using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class UndocumentedResultDiscardAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0064";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Result discarded without TapError",
        "Result value is discarded without .TapError(). Add .TapError() to document the intent or handle the error.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Discarding a Result without .TapError() hides potential errors. Add .TapError() to document the intent.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleAssignmentExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var assignment = (AssignmentExpressionSyntax)context.Node;

        // Check if left side is a discard
        if (assignment.Left is not IdentifierNameSyntax identifier || identifier.Identifier.ValueText != "_")
            return;

        var rightSide = assignment.Right;

        // Check if the right side's type is a Result type
        var typeInfo = context.SemanticModel.GetTypeInfo(rightSide);
        if (!ResultTypeFacts.IsResult(typeInfo.Type))
            return;

        // Check if the expression chain contains TapError
        if (ContainsTapError(rightSide))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, assignment.GetLocation()));
    }

    private static bool ContainsTapError(ExpressionSyntax expression)
    {
        // Walk the invocation chain looking for TapError/TapErrorAsync
        foreach (var node in expression.DescendantNodesAndSelf())
        {
            if (node is MemberAccessExpressionSyntax memberAccess)
            {
                var name = memberAccess.Name.Identifier.ValueText;
                if (name == "TapError" || name == "TapErrorAsync")
                    return true;
            }
        }

        return false;
    }
}
