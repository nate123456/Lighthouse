using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferMatchOverConditionalAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0040";
    public const string CombinedMatchPreferenceId = "THR0025";

    private static readonly DiagnosticDescriptor PreferMatchRule = new(
        DiagnosticId,
        "Prefer Result.Match() over manual conditional checks",
        "Consider using Result<{0}>.Match() instead of manual IsSuccess/IsFailure checks for better functional composition",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Result.Match() provides a more functional approach to handling both success and failure cases, improving code readability and composability.");

    private static readonly DiagnosticDescriptor CombinedMatchPreferenceRule = new(
        CombinedMatchPreferenceId,
        "Multiple conditional Result checks should use Match() pattern",
        "Multiple Result<{0}> conditional checks detected - consider consolidating with Match() for cleaner functional composition",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "When handling multiple Result conditional checks, Match() provides better readability and maintains functional programming principles.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(PreferMatchRule, CombinedMatchPreferenceRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeConditionalExpression, SyntaxKind.ConditionalExpression);
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;

        if (IsResultConditionalCheck(ifStatement.Condition, context.SemanticModel, out var resultType))
            // Check if this is part of a pattern that could benefit from Match()
            if (HasCorrespondingElseForResult(ifStatement))
            {
                var typeArgument = GetResultTypeArgument(resultType);
                var typeArgumentName = typeArgument?.Name ?? "T";

                var diagnostic = Diagnostic.Create(
                    PreferMatchRule,
                    ifStatement.GetLocation(),
                    typeArgumentName);

                context.ReportDiagnostic(diagnostic);
            }
    }

    private static void AnalyzeConditionalExpression(SyntaxNodeAnalysisContext context)
    {
        var conditionalExpression = (ConditionalExpressionSyntax)context.Node;

        if (IsResultConditionalCheck(conditionalExpression.Condition, context.SemanticModel, out var resultType))
        {
            var typeArgument = GetResultTypeArgument(resultType);
            var typeArgumentName = typeArgument?.Name ?? "T";

            var diagnostic = Diagnostic.Create(
                PreferMatchRule,
                conditionalExpression.GetLocation(),
                typeArgumentName);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;

        var resultConditionals = method.DescendantNodes()
            .OfType<IfStatementSyntax>()
            .Where(ifStmt => IsResultConditionalCheck(ifStmt.Condition, context.SemanticModel, out _))
            .ToList();

        if (resultConditionals.Count >= 3)
        {
            // Multiple Result conditionals suggest a pattern that could benefit from Match()
            var diagnostic = Diagnostic.Create(
                CombinedMatchPreferenceRule,
                method.Identifier.GetLocation(),
                "multiple");

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsResultConditionalCheck(ExpressionSyntax condition, SemanticModel semanticModel, out ITypeSymbol? resultType)
    {
        resultType = null;

        // Check for member access like result.IsSuccess or result.IsFailure
        if (condition is MemberAccessExpressionSyntax memberAccess)
        {
            var memberName = memberAccess.Name.Identifier.ValueText;
            if (memberName is "IsSuccess" or "IsFailure")
            {
                var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
                if (IsResultType(typeInfo.Type))
                {
                    resultType = typeInfo.Type;
                    return true;
                }
            }
        }

        // Check for unary expression like !result.IsSuccess
        if (condition is PrefixUnaryExpressionSyntax unaryExpression &&
            unaryExpression.IsKind(SyntaxKind.LogicalNotExpression))
            return IsResultConditionalCheck(unaryExpression.Operand, semanticModel, out resultType);

        // Check for binary expressions combining Result checks
        if (condition is BinaryExpressionSyntax binaryExpression)
            if (IsResultConditionalCheck(binaryExpression.Left, semanticModel, out resultType) ||
                IsResultConditionalCheck(binaryExpression.Right, semanticModel, out resultType))
                return true;

        return false;
    }

    private static bool HasCorrespondingElseForResult(IfStatementSyntax ifStatement) =>
        // Check if there's an else clause that likely handles the other case
        ifStatement.Else != null;

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static ITypeSymbol? GetResultTypeArgument(ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol namedType && namedType.IsGenericType && namedType.TypeArguments.Length > 0) return namedType.TypeArguments[0];
        return null;
    }
}
