using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferOrElseOverFallbackAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0070";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer .OrElse() over manual IsFailure check with reassignment",
        "Use .OrElse(() => fallback()) instead of manual IsFailure check with reassignment.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "The OrElse method provides a cleaner functional alternative to manually checking IsFailure and reassigning the result variable.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var ifStatement = (IfStatementSyntax)context.Node;

        // Must NOT have an else clause — OrElse only handles the failure case
        if (ifStatement.Else != null)
            return;

        // Check the condition is result.IsFailure or !result.IsSuccess
        if (!TryGetResultVariableName(ifStatement.Condition, context.SemanticModel, out var variableName))
            return;

        // Check the body is a simple assignment back to the same variable
        if (!IsSimpleReassignment(ifStatement.Statement, variableName))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, ifStatement.GetLocation()));
    }

    private static bool TryGetResultVariableName(
        ExpressionSyntax condition,
        SemanticModel semanticModel,
        out string variableName)
    {
        variableName = string.Empty;

        // Pattern: result.IsFailure
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsFailure" &&
            memberAccess.Expression is IdentifierNameSyntax identifier)
        {
            var typeInfo = semanticModel.GetTypeInfo(identifier);
            if (ResultTypeFacts.IsResult(typeInfo.Type))
            {
                variableName = identifier.Identifier.ValueText;
                return true;
            }
        }

        // Pattern: !result.IsSuccess
        if (condition is PrefixUnaryExpressionSyntax unary &&
            unary.IsKind(SyntaxKind.LogicalNotExpression) &&
            unary.Operand is MemberAccessExpressionSyntax negatedAccess &&
            negatedAccess.Name.Identifier.ValueText == "IsSuccess" &&
            negatedAccess.Expression is IdentifierNameSyntax negatedIdentifier)
        {
            var typeInfo = semanticModel.GetTypeInfo(negatedIdentifier);
            if (ResultTypeFacts.IsResult(typeInfo.Type))
            {
                variableName = negatedIdentifier.Identifier.ValueText;
                return true;
            }
        }

        return false;
    }

    private static bool IsSimpleReassignment(StatementSyntax statement, string variableName)
    {
        // Handle block with a single statement
        StatementSyntax targetStatement;
        if (statement is BlockSyntax block)
        {
            if (block.Statements.Count != 1)
                return false;
            targetStatement = block.Statements[0];
        }
        else
        {
            targetStatement = statement;
        }

        // Must be an expression statement containing an assignment
        if (!(targetStatement is ExpressionStatementSyntax expressionStatement))
            return false;

        if (!(expressionStatement.Expression is AssignmentExpressionSyntax assignment))
            return false;

        // Must be simple assignment (=), not compound (+=, etc.)
        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
            return false;

        // Left side must be the same variable
        if (!(assignment.Left is IdentifierNameSyntax leftIdentifier))
            return false;

        return leftIdentifier.Identifier.ValueText == variableName;
    }
}
