using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultBindPatternAnalyzer : DiagnosticAnalyzer
{
    public const string NestedIfPatternId = "THR0043";
    public const string SequentialOperationsId = "THR0044";
    public const string ManualErrorPropagationId = "THR0045";
    public const string EarlyReturnPatternId = "THR0046";

    private static readonly DiagnosticDescriptor NestedIfPatternRule = new(
        NestedIfPatternId,
        "Nested Result checks should use Bind() for cleaner composition",
        "Consider using Bind() to chain Result operations instead of nested if checks: '{0}'",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Nested if (result.IsSuccess) patterns can be simplified using Bind() for better readability and functional composition. " +
        "Example: result.Bind(value => AnotherOperation(value)) instead of nested if statements.");

    private static readonly DiagnosticDescriptor SequentialOperationsRule = new(
        SequentialOperationsId,
        "Sequential Result operations should use Bind() chaining",
        "Consider chaining Result operations with Bind() instead of sequential assignments: '{0}'",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Sequential Result operations can be chained using Bind() for cleaner functional composition. " +
        "Example: result.Bind(ProcessStep1).Bind(ProcessStep2) instead of separate assignments with checks.");

    private static readonly DiagnosticDescriptor ManualErrorPropagationRule = new(
        ManualErrorPropagationId,
        "Manual error propagation should end with Bind().ToResult()",
        "Use Bind() to compose the next step and finish with .ToResult() instead of manual if checks: '{0}'",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Manual error propagation can be simplified using Bind() plus the Result.ToResult() helper which automatically handles success/failure flow while dropping unused payloads!");

    private static readonly DiagnosticDescriptor EarlyReturnPatternRule = new(
        EarlyReturnPatternId,
        "Early return patterns in Result processing should use Bind() composition",
        "Consider using Bind() composition instead of early returns for Result processing: '{0}'",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Early return patterns in Result processing can be replaced with Bind() composition for cleaner flow control. " +
        "Bind() naturally handles the success/failure branching without explicit returns.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(NestedIfPatternRule, SequentialOperationsRule, ManualErrorPropagationRule, EarlyReturnPatternRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeBlock, SyntaxKind.Block);
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;

        // Analyze for early return patterns
        AnalyzeEarlyReturnPatterns(context, method);

        // Analyze for sequential operations
        AnalyzeSequentialOperations(context, method);

        // Analyze for manual error propagation in method body
        if (method.Body != null) AnalyzeManualErrorPropagation(context, method.Body);
    }

    private static void AnalyzeBlock(SyntaxNodeAnalysisContext context)
    {
        var block = (BlockSyntax)context.Node;

        // Analyze for nested if patterns (only if not part of a method that has sequential operations)
        AnalyzeNestedIfPatterns(context, block);

        // Note: Manual error propagation is analyzed at the method level to avoid duplicates
    }

    private static void AnalyzeNestedIfPatterns(SyntaxNodeAnalysisContext context, BlockSyntax block)
    {
        // Only analyze if statements that are direct children of this block to avoid duplicates
        var ifStatements = block.Statements.OfType<IfStatementSyntax>().ToList();

        foreach (var ifStatement in ifStatements)
        {
            if (!IsResultSuccessCheck(ifStatement.Condition, context.SemanticModel))
                continue;

            // Sequential pattern takes priority over nested if pattern
            // (For now, we'll let both run to avoid missing diagnostics)

            // Look for nested if statements within this if block
            var nestedIfs = ifStatement.Statement.DescendantNodes().OfType<IfStatementSyntax>()
                .Where(nested => IsResultSuccessCheck(nested.Condition, context.SemanticModel))
                .ToList();

            if (nestedIfs.Count > 0)
            {
                // Create a location that includes the "if" keyword and condition
                var ifKeyword = ifStatement.IfKeyword;
                var closeParenToken = ifStatement.CloseParenToken;
                var location = Location.Create(
                    ifStatement.SyntaxTree,
                    TextSpan.FromBounds(ifKeyword.SpanStart, closeParenToken.Span.End));

                var diagnostic = Diagnostic.Create(
                    NestedIfPatternRule,
                    location,
                    $"nested if checks on Results (depth: {nestedIfs.Count + 1})");

                context.ReportDiagnostic(diagnostic);
            }

            // Look for variable assignments followed by if checks in the same block
            if (ifStatement.Statement is BlockSyntax innerBlock)
            {
                var statements = innerBlock.Statements;
                for (var i = 0; i < statements.Count - 1; i++)
                    if (statements[i] is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } &&
                        IsResultReturningCall(assignment.Right, context.SemanticModel) &&
                        statements[i + 1] is IfStatementSyntax nextIf &&
                        IsResultSuccessCheck(nextIf.Condition, context.SemanticModel))
                    {
                        var diagnostic = Diagnostic.Create(
                            NestedIfPatternRule,
                            ifStatement.Condition.GetLocation(),
                            "assignment followed by Result check");

                        context.ReportDiagnostic(diagnostic);
                    }
            }
        }
    }

    private static void AnalyzeSequentialOperations(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax method)
    {
        if (method.Body == null) return;

        var statements = method.Body.Statements;
        var resultAssignments = new List<(int index, StatementSyntax stmt, string varName)>();

        // Find sequential Result assignments at method level
        for (var i = 0; i < statements.Count; i++)
            if (statements[i] is LocalDeclarationStatementSyntax localDecl)
                foreach (var variable in localDecl.Declaration.Variables)
                    if (variable.Initializer?.Value != null &&
                        IsResultReturningCall(variable.Initializer.Value, context.SemanticModel))
                        resultAssignments.Add((i, statements[i], variable.Identifier.ValueText));

        // Look for sequential operations pattern: assignment followed by if check containing another assignment
        foreach (var (index, stmt, varName) in resultAssignments)
            // Look for an if statement immediately following this assignment
            if (index + 1 < statements.Count &&
                statements[index + 1] is IfStatementSyntax ifStmt &&
                IsResultSuccessCheck(ifStmt.Condition, context.SemanticModel, varName))
            {
                // Check if the if block contains another Result assignment that uses the first result
                var nestedAssignments = ifStmt.Statement.DescendantNodes()
                    .OfType<LocalDeclarationStatementSyntax>()
                    .SelectMany(decl => decl.Declaration.Variables)
                    .Where(variable => variable.Initializer?.Value != null &&
                                       IsResultReturningCall(variable.Initializer.Value, context.SemanticModel))
                    .ToList();

                if (nestedAssignments.Any())
                {
                    var firstVarName = varName;
                    var secondVarName = nestedAssignments.First().Identifier.ValueText;

                    var diagnostic = Diagnostic.Create(
                        SequentialOperationsRule,
                        stmt.GetLocation(),
                        $"sequential Result operations with {firstVarName} -> {secondVarName}");

                    context.ReportDiagnostic(diagnostic);
                }
            }
    }

    private static void AnalyzeManualErrorPropagation(SyntaxNodeAnalysisContext context, BlockSyntax block)
    {
        var ifStatements = block.DescendantNodes().OfType<IfStatementSyntax>();

        foreach (var ifStatement in ifStatements)
        {
            // Look for patterns like: if (!result.IsSuccess) return result.Error;
            if (ifStatement.Condition is PrefixUnaryExpressionSyntax { OperatorToken.ValueText: "!" } unary &&
                IsResultSuccessCheck(unary.Operand, context.SemanticModel))
            {
                // Check if the if statement contains a return with the result's error
                var returnStatements = ifStatement.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>();
                if (returnStatements.Any(ret => ret.Expression != null && IsResultErrorAccess(ret.Expression, context.SemanticModel)))
                {
                    // Create a location that includes the "if" keyword and condition (without closing paren)
                    var ifKeyword = ifStatement.IfKeyword;
                    var condition = ifStatement.Condition;
                    var location = Location.Create(
                        ifStatement.SyntaxTree,
                        TextSpan.FromBounds(ifKeyword.SpanStart, condition.Span.End));

                    var diagnostic = Diagnostic.Create(
                        ManualErrorPropagationRule,
                        location,
                        "manual error propagation with early return");

                    context.ReportDiagnostic(diagnostic);
                }
            }

            // Look for patterns like: if (result.IsFailure) return Result.Failure(result.Error);
            if (IsResultFailureCheck(ifStatement.Condition, context.SemanticModel))
            {
                var returnStatements = ifStatement.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>();
                if (returnStatements.Any(ret => ret.Expression != null && IsResultFailureReturn(ret.Expression, context.SemanticModel)))
                {
                    // Create a location that includes the "if" keyword and condition (without closing paren)
                    var ifKeyword = ifStatement.IfKeyword;
                    var condition = ifStatement.Condition;
                    var location = Location.Create(
                        ifStatement.SyntaxTree,
                        TextSpan.FromBounds(ifKeyword.SpanStart, condition.Span.End));

                    var diagnostic = Diagnostic.Create(
                        ManualErrorPropagationRule,
                        location,
                        "manual error propagation with Result.Failure");

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private static void AnalyzeEarlyReturnPatterns(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax method)
    {
        if (method.Body == null) return;

        // For now, disable early return pattern detection until we can fix the logic
        // The manual error propagation patterns are being detected correctly
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static bool IsResultReturningCall(SyntaxNode expression, SemanticModel semanticModel)
    {
        if (expression is InvocationExpressionSyntax invocation)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(invocation);
            if (symbolInfo.Symbol is IMethodSymbol method) return IsResultType(method.ReturnType);
        }

        // Also check for member access expressions (like accessing a Result property)
        if (expression is MemberAccessExpressionSyntax memberAccess)
        {
            var typeInfo = semanticModel.GetTypeInfo(expression);
            return IsResultType(typeInfo.Type);
        }

        // Check for identifier references to Result variables
        if (expression is IdentifierNameSyntax identifier)
        {
            var typeInfo = semanticModel.GetTypeInfo(expression);
            return IsResultType(typeInfo.Type);
        }

        return false;
    }

    private static bool IsResultSuccessCheck(SyntaxNode condition, SemanticModel semanticModel, string? specificVariable = null)
    {
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            if (IsResultType(typeInfo.Type))
            {
                if (specificVariable != null)
                    return memberAccess.Expression is IdentifierNameSyntax identifier &&
                           identifier.Identifier.ValueText == specificVariable;
                return true;
            }
        }

        return false;
    }

    private static bool IsResultFailureCheck(SyntaxNode condition, SemanticModel semanticModel)
    {
        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsFailure")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return IsResultType(typeInfo.Type);
        }

        return false;
    }

    private static bool IsResultErrorAccess(SyntaxNode expression, SemanticModel semanticModel)
    {
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Error")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return IsResultType(typeInfo.Type);
        }

        // Also check if the expression is being converted to a Result type
        // This handles cases like "return input.Error;" where Error gets implicitly converted to Result
        var expressionTypeInfo = semanticModel.GetTypeInfo(expression);
        if (expressionTypeInfo.ConvertedType != null && IsResultType(expressionTypeInfo.ConvertedType))
            // Check if the original expression is accessing Error on a Result
            if (expression is MemberAccessExpressionSyntax memberAccess2 &&
                memberAccess2.Name.Identifier.ValueText == "Error")
            {
                var baseTypeInfo = semanticModel.GetTypeInfo(memberAccess2.Expression);
                return IsResultType(baseTypeInfo.Type);
            }

        return false;
    }

    private static bool IsResultFailureReturn(SyntaxNode expression, SemanticModel semanticModel)
    {
        // Check for Result.Failure(...) or Result<T>.Failure(...)
        if (expression is InvocationExpressionSyntax invocation &&
            invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Failure")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return typeInfo.Type?.ToString().StartsWith("Throwaway.Core.Result") == true;
        }

        return false;
    }

    private static bool IsReturnConvertedToResult(SyntaxNode expression, SemanticModel semanticModel)
    {
        var expressionTypeInfo = semanticModel.GetTypeInfo(expression);
        return expressionTypeInfo.ConvertedType != null && IsResultType(expressionTypeInfo.ConvertedType);
    }

    private static bool IsPartOfSequentialPattern(SyntaxNodeAnalysisContext context, IfStatementSyntax ifStatement, BlockSyntax block)
    {
        // Check if this if statement is part of a sequential operations pattern
        // Pattern: variable assignment immediately before this if statement, 
        // and the if contains another Result assignment

        var parentMethod = ifStatement.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (parentMethod?.Body == null) return false;

        var methodStatements = parentMethod.Body.Statements;
        var ifIndex = -1;

        // Find the index of this if statement in the method
        for (var i = 0; i < methodStatements.Count; i++)
            if (methodStatements[i] == ifStatement)
            {
                ifIndex = i;
                break;
            }

        if (ifIndex <= 0) return false; // No previous statement

        // Check if the previous statement is a Result assignment
        if (methodStatements[ifIndex - 1] is LocalDeclarationStatementSyntax prevDecl)
        {
            var hasResultAssignment = prevDecl.Declaration.Variables.Any(variable =>
                variable.Initializer?.Value != null &&
                IsResultReturningCall(variable.Initializer.Value, context.SemanticModel));

            if (hasResultAssignment)
            {
                // Check if the if block contains another Result assignment
                var nestedAssignments = ifStatement.Statement.DescendantNodes()
                    .OfType<LocalDeclarationStatementSyntax>()
                    .SelectMany(decl => decl.Declaration.Variables)
                    .Any(variable => variable.Initializer?.Value != null &&
                                     IsResultReturningCall(variable.Initializer.Value, context.SemanticModel));

                return nestedAssignments;
            }
        }

        return false;
    }
}
