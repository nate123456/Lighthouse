using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class RedundantIsSuccessCheckAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0068";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Redundant IsSuccess check before Value access",
        "Redundant IsSuccess check before accessing Value. Use .Map(), .Bind(), or .Match() instead of manual checks.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Checking IsSuccess before accessing Value is redundant when functional Result methods (Map, Bind, Match) handle this automatically.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.IfStatement);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var ifStatement = (IfStatementSyntax)context.Node;

        // Check if condition is result.IsSuccess
        if (!TryGetResultVariable(ifStatement.Condition, context.SemanticModel, out var resultVariableName))
            return;

        // Check if the if body contains .Value access on the same variable
        if (!BodyContainsValueAccess(ifStatement.Statement, resultVariableName!))
            return;

        // Don't fire if there's a meaningful else clause (anything beyond simple return/throw)
        if (ifStatement.Else != null && HasMeaningfulElse(ifStatement.Else))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, ifStatement.IfKeyword.GetLocation()));
    }

    private static bool TryGetResultVariable(ExpressionSyntax condition, SemanticModel semanticModel, out string? variableName)
    {
        variableName = null;

        if (condition is not MemberAccessExpressionSyntax memberAccess)
            return false;

        if (memberAccess.Name.Identifier.ValueText != "IsSuccess")
            return false;

        var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
        if (!ResultTypeFacts.IsResult(typeInfo.Type))
            return false;

        // Extract the variable name from the expression
        variableName = GetExpressionName(memberAccess.Expression);
        return variableName != null;
    }

    private static string? GetExpressionName(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case IdentifierNameSyntax identifier:
                return identifier.Identifier.ValueText;
            case MemberAccessExpressionSyntax memberAccess:
                return memberAccess.ToString();
            default:
                return null;
        }
    }

    private static bool BodyContainsValueAccess(StatementSyntax body, string resultVariableName)
    {
        return body.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Any(ma =>
                ma.Name.Identifier.ValueText == "Value" &&
                GetExpressionName(ma.Expression) == resultVariableName);
    }

    private static bool HasMeaningfulElse(ElseClauseSyntax elseClause)
    {
        var statement = elseClause.Statement;

        // A block with a single return or throw is not "meaningful" (still redundant pattern)
        if (statement is BlockSyntax block)
        {
            if (block.Statements.Count == 1)
            {
                var single = block.Statements[0];
                if (single is ReturnStatementSyntax || single is ThrowStatementSyntax)
                    return false;
            }

            // Multiple statements in else = meaningful
            if (block.Statements.Count > 1)
                return true;

            // Empty else block = not meaningful
            return block.Statements.Count != 0;
        }

        // Direct return/throw without block
        if (statement is ReturnStatementSyntax || statement is ThrowStatementSyntax)
            return false;

        // Anything else is meaningful
        return true;
    }
}
