using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferCombineOverSequentialGuardsAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0061";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer Combine over sequential guard checks",
        "Sequential Result guard checks detected. Use Result.Combine() to validate multiple results at once.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Multiple sequential if (result.IsFailure) return ... blocks can be replaced with a single Result.Combine() call for cleaner validation.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.Block);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var block = (BlockSyntax)context.Node;

        // Must NOT fire inside foreach loops — that's THR0069's territory
        if (block.Parent is ForEachStatementSyntax)
            return;

        var statements = block.Statements;
        var consecutiveGuardCount = 0;
        IfStatementSyntax? firstGuardInSequence = null;

        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] is IfStatementSyntax ifStatement &&
                IsResultFailureGuard(ifStatement, context.SemanticModel))
            {
                consecutiveGuardCount++;
                if (consecutiveGuardCount == 1)
                    firstGuardInSequence = ifStatement;

                if (consecutiveGuardCount >= 2)
                {
                    // Fire on the first if in the sequence
                    context.ReportDiagnostic(Diagnostic.Create(Rule, firstGuardInSequence!.GetLocation()));

                    // Reset to avoid reporting overlapping sequences from the same starting point
                    // But continue scanning for additional sequences
                    consecutiveGuardCount = 0;
                    firstGuardInSequence = null;
                }
            }
            else
            {
                consecutiveGuardCount = 0;
                firstGuardInSequence = null;
            }
        }
    }

    /// <summary>
    /// Checks if an if statement matches the pattern:
    /// <c>if (someResult.IsFailure) return someResult.ConvertFailure&lt;...&gt;();</c>
    /// or similar single-return failure propagation.
    /// </summary>
    private static bool IsResultFailureGuard(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        // Condition must be `someResult.IsFailure`
        if (!IsIsFailureCheck(ifStatement.Condition, semanticModel))
            return false;

        // Body must be a single return statement
        var returnStatement = GetSingleReturnStatement(ifStatement.Statement);
        if (returnStatement == null)
            return false;

        // No else clause
        if (ifStatement.Else != null)
            return false;

        return true;
    }

    private static bool IsIsFailureCheck(ExpressionSyntax condition, SemanticModel semanticModel)
    {
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsFailure")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return ResultTypeFacts.IsResult(typeInfo.Type);
        }

        return false;
    }

    private static ReturnStatementSyntax? GetSingleReturnStatement(StatementSyntax statement)
    {
        // Direct return statement (no braces)
        if (statement is ReturnStatementSyntax returnStatement)
            return returnStatement;

        // Block with a single return statement
        if (statement is BlockSyntax block &&
            block.Statements.Count == 1 &&
            block.Statements[0] is ReturnStatementSyntax blockReturn)
            return blockReturn;

        return null;
    }
}
