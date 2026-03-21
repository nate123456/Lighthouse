using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferBindOverNestedChecksAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0041";
    public const string NestedResultHandlingId = "THR0042";

    private static readonly DiagnosticDescriptor PreferBindRule = new(
        DiagnosticId,
        "Prefer Result.Bind() over nested conditional checks",
        "Consider using Result<{0}>.Bind() for chaining operations that return Result instead of nested conditional checks",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Result.Bind() enables functional composition and eliminates nested conditionals when chaining operations that return Result types.");

    private static readonly DiagnosticDescriptor NestedResultHandlingRule = new(
        NestedResultHandlingId,
        "Deeply nested Result handling detected",
        "Deeply nested Result<{0}> conditional checks detected (depth: {1}) - consider using Bind() chain for better composition",
        "Functional",
        DiagnosticSeverity.Warning,
        true,
        "Deep nesting of Result conditional checks reduces readability. Consider using Bind() to create a flat chain of operations.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(PreferBindRule, NestedResultHandlingRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;

        if (IsResultConditionalCheck(ifStatement.Condition, context.SemanticModel, out var resultType))
            // Check if the if-block contains operations that return Result
            if (ContainsResultReturningOperations(ifStatement.Statement, context.SemanticModel))
            {
                var typeArgument = GetResultTypeArgument(resultType);
                var typeArgumentName = typeArgument?.Name ?? "T";

                var diagnostic = Diagnostic.Create(
                    PreferBindRule,
                    ifStatement.GetLocation(),
                    typeArgumentName);

                context.ReportDiagnostic(diagnostic);
            }
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;

        // Check for deeply nested Result conditional checks
        var maxDepth = AnalyzeNestingDepth(method, context.SemanticModel);
        if (maxDepth >= 3)
        {
            var diagnostic = Diagnostic.Create(
                NestedResultHandlingRule,
                method.Identifier.GetLocation(),
                "Result",
                maxDepth.ToString());

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static int AnalyzeNestingDepth(SyntaxNode node, SemanticModel semanticModel)
    {
        var maxDepth = 0;

        foreach (var ifStatement in node.DescendantNodes().OfType<IfStatementSyntax>())
            if (IsResultConditionalCheck(ifStatement.Condition, semanticModel, out _))
            {
                var depth = CalculateResultConditionalDepth(ifStatement, semanticModel);
                maxDepth = Math.Max(maxDepth, depth);
            }

        return maxDepth;
    }

    private static int CalculateResultConditionalDepth(SyntaxNode startNode, SemanticModel semanticModel)
    {
        var depth = 0;
        var current = startNode.Parent;

        while (current != null)
        {
            if (current is IfStatementSyntax ifStmt &&
                IsResultConditionalCheck(ifStmt.Condition, semanticModel, out _)) depth++;

            current = current.Parent;

            // Stop at method boundaries
            if (current is MethodDeclarationSyntax)
                break;
        }

        return depth;
    }

    private static bool ContainsResultReturningOperations(StatementSyntax statement, SemanticModel semanticModel)
    {
        // Check for invocations that return Result types
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();

        foreach (var invocation in invocations)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(invocation);
            if (symbolInfo.Symbol is IMethodSymbol method && IsResultType(method.ReturnType)) return true;
        }

        // Check for return statements with Result values
        var returnStatements = statement.DescendantNodes().OfType<ReturnStatementSyntax>();

        foreach (var returnStmt in returnStatements)
            if (returnStmt.Expression != null)
            {
                var typeInfo = semanticModel.GetTypeInfo(returnStmt.Expression);
                if (IsResultType(typeInfo.Type)) return true;
            }

        // Check for variable assignments with Result values
        var assignments = statement.DescendantNodes().OfType<AssignmentExpressionSyntax>();

        foreach (var assignment in assignments)
        {
            var typeInfo = semanticModel.GetTypeInfo(assignment.Right);
            if (IsResultType(typeInfo.Type)) return true;
        }

        return false;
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

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static ITypeSymbol? GetResultTypeArgument(ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol namedType && namedType.IsGenericType && namedType.TypeArguments.Length > 0) return namedType.TypeArguments[0];
        return null;
    }
}
