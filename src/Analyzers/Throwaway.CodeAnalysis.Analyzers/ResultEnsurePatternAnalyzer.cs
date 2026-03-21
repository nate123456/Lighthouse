using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultEnsurePatternAnalyzer : DiagnosticAnalyzer
{
    public const string ManualValidationAfterSuccessId = "THR0030";
    public const string SequentialValidationId = "THR0031";
    public const string ValidationInConditionalId = "THR0032";
    public const string GuardClauseInResultPipelineId = "THR0033";

    public static readonly DiagnosticDescriptor ManualValidationAfterSuccessRule = new(
        ManualValidationAfterSuccessId,
        "Manual validation after Result success check can use Ensure()",
        "Consider using .Ensure({0}) instead of manual validation after success check",
        "Usage",
        DiagnosticSeverity.Info,
        true,
        "Manual validation patterns after Result success checks can be replaced with .Ensure() for cleaner functional composition. " +
        "This enables better chaining and follows functional programming principles.");

    public static readonly DiagnosticDescriptor SequentialValidationRule = new(
        SequentialValidationId,
        "Sequential validation steps can be chained with Ensure()",
        "Multiple validation steps can be combined using .Ensure() or .EnsureAll() for better composition",
        "Usage",
        DiagnosticSeverity.Info,
        true,
        "Sequential validation steps can be chained together using .Ensure() or .EnsureAll() for cleaner, more composable validation pipelines.");

    public static readonly DiagnosticDescriptor ValidationInConditionalRule = new(
        ValidationInConditionalId,
        "Validation logic in conditional expression can use Ensure()",
        "Consider using .Ensure({0}) for validation instead of conditional logic",
        "Usage",
        DiagnosticSeverity.Info,
        true,
        "Validation logic within conditional expressions can often be replaced with .Ensure() for better functional composition and readability.");

    public static readonly DiagnosticDescriptor GuardClauseInResultPipelineRule = new(
        GuardClauseInResultPipelineId,
        "Guard clause in Result pipeline can use Ensure()",
        "Replace guard clause with .Ensure({0}) for better pipeline composition",
        "Usage",
        DiagnosticSeverity.Info,
        true,
        "Guard clauses that check Result values can be replaced with .Ensure() to maintain functional pipeline composition.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            ManualValidationAfterSuccessRule,
            SequentialValidationRule,
            ValidationInConditionalRule,
            GuardClauseInResultPipelineRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeConditionalExpression, SyntaxKind.ConditionalExpression);
        context.RegisterSyntaxNodeAction(AnalyzeLogicalAndExpression, SyntaxKind.LogicalAndExpression);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;
        if (method.Body == null)
            return;

        var successChecksByIdentifier = new Dictionary<string, List<IfStatementSyntax>>();
        foreach (var statement in method.Body.Statements)
        {
            if (statement is not IfStatementSyntax ifStatement)
                continue;

            if (!TryGetStatusCheck(ifStatement.Condition, context.SemanticModel, out var receiver, out var statusMember, out var isNegated))
                continue;

            if (statusMember != "IsSuccess" || isNegated)
                continue;

            if (receiver is not IdentifierNameSyntax identifier)
                continue;

            var key = identifier.Identifier.ValueText;
            if (string.IsNullOrEmpty(key))
                continue;

            if (!successChecksByIdentifier.TryGetValue(key, out var checks))
            {
                checks = [];
                successChecksByIdentifier[key] = checks;
            }

            checks.Add(ifStatement);
        }

        foreach (var group in successChecksByIdentifier.Values)
        {
            if (group.Count < 2)
                continue;

            var ordered = group.OrderBy(g => g.SpanStart).ToList();
            var first = ordered.First();
            var last = ordered.Last();
            var span = TextSpan.FromBounds(first.IfKeyword.SpanStart, last.Span.End);
            var location = Location.Create(method.SyntaxTree, span);

            context.ReportDiagnostic(Diagnostic.Create(SequentialValidationRule, location));
        }
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;
        var surroundingAliases = CollectResultValueAliasesBefore(ifStatement, context.SemanticModel);

        // Skip if this method already uses Result.Ensure patterns
        if (MethodAlreadyUsesEnsure(ifStatement, context.SemanticModel))
            return;

        var operands = FlattenLogicalAndOperands(ifStatement.Condition).ToList();
        var statusOperand = operands.FirstOrDefault(op => TryGetStatusCheck(op, context.SemanticModel, out _, out var member, out var isNegated) &&
                                                          member == "IsSuccess" && !isNegated);

        if (statusOperand != null && TryGetStatusCheck(statusOperand, context.SemanticModel, out var statusReceiver, out _, out _))
        {
            var statusIdentifier = statusReceiver as IdentifierNameSyntax;
            var validationOperand = operands.FirstOrDefault(op => op != statusOperand &&
                                                                  (ContainsValidationLogic(op, context.SemanticModel, surroundingAliases) ||
                                                                   OperandUsesResultValue(op, context.SemanticModel, statusIdentifier, surroundingAliases)));
            if (validationOperand != null)
            {
                var validationDescription = ExtractValidationDescription(validationOperand);
                var diagnostic = Diagnostic.Create(
                    ValidationInConditionalRule,
                    validationOperand.GetLocation(),
                    validationDescription);
                context.ReportDiagnostic(diagnostic);
                return;
            }
        }

        // Look for patterns like: if (result.IsSuccess) { if (SomeValidation(result.Value)) ... }
        // But only if we haven't already reported a diagnostic for this if statement
        if (IsResultSuccessCheck(ifStatement.Condition, context.SemanticModel))
        {
            var block = ifStatement.Statement as BlockSyntax;
            var statements = block?.Statements ?? [ifStatement.Statement];
            var valueAliases = CollectResultValueAliases(statements, context.SemanticModel);

            // Only report one diagnostic per if (result.IsSuccess) block
            var hasReportedDiagnostic = false;

            foreach (var statement in statements)
                if (!hasReportedDiagnostic && statement is IfStatementSyntax nestedIf &&
                    ContainsValidationLogic(nestedIf.Condition, context.SemanticModel, valueAliases))
                {
                    var validationDescription = ExtractValidationDescription(nestedIf.Condition);
                    var diagnostic = Diagnostic.Create(
                        ManualValidationAfterSuccessRule,
                        nestedIf.Condition.GetLocation(),
                        validationDescription);
                    context.ReportDiagnostic(diagnostic);
                    hasReportedDiagnostic = true;
                }
                else if (!hasReportedDiagnostic && statement is ReturnStatementSyntax returnStmt &&
                         IsFailureReturn(returnStmt, context.SemanticModel) &&
                         IsDirectGuardClause(returnStmt, statements))
                {
                    // Only report guard clause if it's a direct return without validation logic
                    var guardDescription = ExtractGuardDescription(returnStmt, context.SemanticModel);
                    if (!string.IsNullOrEmpty(guardDescription))
                    {
                        var diagnostic = Diagnostic.Create(
                            GuardClauseInResultPipelineRule,
                            returnStmt.GetLocation(),
                            guardDescription);
                        context.ReportDiagnostic(diagnostic);
                        hasReportedDiagnostic = true;
                    }
                }
        }

        if (!TryGetStatusCheck(ifStatement.Condition, context.SemanticModel, out _, out _, out _) &&
            ifStatement.Else == null &&
            ConditionUsesResultValue(ifStatement.Condition, context.SemanticModel, surroundingAliases) &&
            ContainsFailureReturn(ifStatement.Statement, context.SemanticModel))
        {
            var guardDescription = ExtractValidationDescription(ifStatement.Condition);
            var diagnostic = Diagnostic.Create(
                GuardClauseInResultPipelineRule,
                ifStatement.IfKeyword.GetLocation(),
                guardDescription);
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeConditionalExpression(SyntaxNodeAnalysisContext context)
    {
        var conditionalExpr = (ConditionalExpressionSyntax)context.Node;

        // Skip if this method already uses Result.Ensure patterns
        if (MethodAlreadyUsesEnsure(conditionalExpr, context.SemanticModel))
            return;

        // Look for: result.IsSuccess && validation ? result : failureResult
        var operands = FlattenLogicalAndOperands(conditionalExpr.Condition).ToList();
        var statusOperand = operands.FirstOrDefault(op => TryGetStatusCheck(op, context.SemanticModel, out _, out var member, out var isNegated) &&
                                                          member == "IsSuccess" && !isNegated);

        if (statusOperand != null && TryGetStatusCheck(statusOperand, context.SemanticModel, out var statusReceiver, out _, out _))
        {
            var statusIdentifier = statusReceiver as IdentifierNameSyntax;
            var validationOperand = operands.FirstOrDefault(op => op != statusOperand &&
                                                                  (ContainsValidationLogic(op, context.SemanticModel) ||
                                                                   OperandUsesResultValue(op, context.SemanticModel, statusIdentifier, null)));
            if (validationOperand != null)
            {
                var validationDescription = ExtractValidationDescription(validationOperand);
                var diagnostic = Diagnostic.Create(
                    ValidationInConditionalRule,
                    conditionalExpr.GetLocation(),
                    validationDescription);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    private static void AnalyzeLogicalAndExpression(SyntaxNodeAnalysisContext context)
    {
        var binaryExpr = (BinaryExpressionSyntax)context.Node;
        if (binaryExpr.Parent is BinaryExpressionSyntax parentBinary && parentBinary.IsKind(SyntaxKind.LogicalAndExpression))
            return;

        if (binaryExpr.Parent is IfStatementSyntax || binaryExpr.Parent is ConditionalExpressionSyntax)
            return;

        var operands = FlattenLogicalAndOperands(binaryExpr).ToList();
        var statusOperand = operands.FirstOrDefault(op => TryGetStatusCheck(op, context.SemanticModel, out _, out var member, out var isNegated) &&
                                                          member == "IsSuccess" && !isNegated);

        if (statusOperand != null && TryGetStatusCheck(statusOperand, context.SemanticModel, out var statusReceiver, out _, out _))
        {
            var statusIdentifier = statusReceiver as IdentifierNameSyntax;
            var validationOperand = operands.FirstOrDefault(op => op != statusOperand &&
                                                                  (ContainsValidationLogic(op, context.SemanticModel) ||
                                                                   OperandUsesResultValue(op, context.SemanticModel, statusIdentifier, null)));

            if (validationOperand != null)
            {
                var validationDescription = ExtractValidationDescription(validationOperand);
                var diagnostic = Diagnostic.Create(
                    ValidationInConditionalRule,
                    validationOperand.GetLocation(),
                    validationDescription);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    private static IEnumerable<ExpressionSyntax> FlattenLogicalAndOperands(ExpressionSyntax expression)
    {
        if (expression is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.LogicalAndExpression))
        {
            foreach (var left in FlattenLogicalAndOperands(binary.Left)) yield return left;
            foreach (var right in FlattenLogicalAndOperands(binary.Right)) yield return right;
        }
        else
        {
            yield return expression;
        }
    }

    private static bool OperandUsesResultValue(ExpressionSyntax operand, SemanticModel semanticModel, IdentifierNameSyntax? statusIdentifier,
        ISet<ISymbol>? aliasSymbols)
    {
        if (statusIdentifier != null)
        {
            var usesDirectValue = operand.DescendantNodesAndSelf()
                .OfType<MemberAccessExpressionSyntax>()
                .Any(member => member.Name.Identifier.ValueText == "Value" &&
                               member.Expression is IdentifierNameSyntax identifier &&
                               identifier.Identifier.ValueText == statusIdentifier.Identifier.ValueText);

            if (usesDirectValue)
                return true;
        }

        return ConditionUsesResultValue(operand, semanticModel, aliasSymbols);
    }

    private static bool ConditionUsesResultValue(ExpressionSyntax expression, SemanticModel semanticModel, ISet<ISymbol>? aliasSymbols)
    {
        var usesDirectValue = expression.DescendantNodesAndSelf()
            .OfType<MemberAccessExpressionSyntax>()
            .Any(member => member.Name.Identifier.ValueText == "Value" &&
                           IsResultType(semanticModel.GetTypeInfo(member.Expression).Type));

        if (usesDirectValue)
            return true;

        if (aliasSymbols == null || aliasSymbols.Count == 0)
            return false;

        return expression.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Any(id =>
            {
                var symbol = semanticModel.GetSymbolInfo(id).Symbol;
                return symbol != null && aliasSymbols.Contains(symbol);
            });
    }

    private static bool MethodAlreadyUsesEnsure(SyntaxNode node, SemanticModel semanticModel)
    {
        // Find the containing method
        var method = node.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method == null)
            return false;

        // Check if the method contains any Result.Ensure or Result.EnsureAll calls
        var invocations = method.DescendantNodes().OfType<InvocationExpressionSyntax>();
        foreach (var invocation in invocations)
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var methodName = memberAccess.Name.Identifier.ValueText;
                if (methodName == "Ensure" || methodName == "EnsureAll")
                {
                    var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
                    if (IsResultType(typeInfo.Type))
                        return true;
                }
            }

        return false;
    }


    private static bool IsResultSuccessCheck(SyntaxNode node, SemanticModel semanticModel)
    {
        if (node is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            return IsResultType(typeInfo.Type);
        }

        return false;
    }

    private static bool TryGetStatusCheck(ExpressionSyntax expression, SemanticModel semanticModel, out ExpressionSyntax? receiver,
        out string memberName, out bool isNegated)
    {
        receiver = null;
        memberName = string.Empty;
        isNegated = false;

        var target = expression;
        if (expression is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.LogicalNotExpression))
        {
            isNegated = true;
            target = prefix.Operand;
        }

        if (target is MemberAccessExpressionSyntax memberAccess)
        {
            var name = memberAccess.Name.Identifier.ValueText;
            if (name is "IsSuccess" or "IsFailure")
            {
                var receiverType = semanticModel.GetTypeInfo(memberAccess.Expression).Type;
                if (!IsResultType(receiverType))
                    return false;

                receiver = memberAccess.Expression;
                memberName = name;
                return true;
            }
        }

        return false;
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static bool ContainsValidationLogic(SyntaxNode node, SemanticModel semanticModel, ISet<ISymbol>? valueAliases = null)
    {
        // Look for method calls that seem like validation
        var invocations = node.DescendantNodes().OfType<InvocationExpressionSyntax>();

        foreach (var invocation in invocations)
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var methodName = memberAccess.Name.Identifier.ValueText;

                // Common validation method patterns
                if (IsValidationMethodName(methodName))
                    // Check if any argument to the validation method is result.Value
                    if (ContainsResultValueInArguments(invocation, semanticModel, valueAliases))
                        return true;

                // Check if accessing Result.Value in validation
                if (memberAccess.Expression is MemberAccessExpressionSyntax innerMember &&
                    innerMember.Name.Identifier.ValueText == "Value" &&
                    IsResultType(semanticModel.GetTypeInfo(innerMember.Expression).Type))
                    return true;
            }
            else if (invocation.Expression is IdentifierNameSyntax identifierName)
            {
                // Handle direct method calls like IsValidEmailFormat(result.Value)
                var methodName = identifierName.Identifier.ValueText;
                if (IsValidationMethodName(methodName))
                    if (ContainsResultValueInArguments(invocation, semanticModel, valueAliases))
                        return true;
            }

        // Look for comparison operations that might be validation
        var binaryExpressions = node.DescendantNodes().OfType<BinaryExpressionSyntax>();
        foreach (var expr in binaryExpressions)
            if (IsComparisonOperation(expr) &&
                (ContainsResultValueAccess(expr, semanticModel, valueAliases) ||
                 ContainsAliasReference(expr, semanticModel, valueAliases)))
                return true;

        // Fallback: syntactic check for result.Value access patterns in comparisons
        // This helps when semantic model has issues due to compilation errors
        var memberAccesses = node.DescendantNodes().OfType<MemberAccessExpressionSyntax>();
        foreach (var ma in memberAccesses)
            if (ma.Name.Identifier.ValueText == "Value" &&
                ma.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText.Contains("result"))
            {
                // Check if this member access is part of a comparison or validation
                var parentBinary = ma.FirstAncestorOrSelf<BinaryExpressionSyntax>();
                if (parentBinary != null && IsComparisonOperation(parentBinary)) return true;
            }

        // Consider alias usage directly
        if (ContainsAliasReference(node, semanticModel, valueAliases))
            return true;

        return false;
    }

    private static bool ContainsResultValueInArguments(InvocationExpressionSyntax invocation, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        // Check if any argument contains result.Value
        foreach (var argument in invocation.ArgumentList.Arguments)
            if (ContainsResultValueInExpression(argument.Expression, semanticModel, valueAliases))
                return true;
        return false;
    }

    private static bool ContainsResultValueInExpression(SyntaxNode expression, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        // Check if this expression is result.Value
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Value")
        {
            var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
            if (IsResultType(typeInfo.Type))
                return true;

            // Fallback: check by variable naming
            if (memberAccess.Expression is IdentifierNameSyntax identifier &&
                identifier.Identifier.ValueText.ToLowerInvariant().Contains("result"))
                return true;
        }

        if (expression is IdentifierNameSyntax identifierName &&
            IsAliasReference(identifierName, semanticModel, valueAliases))
            return true;

        if (expression is MemberAccessExpressionSyntax aliasAccess &&
            IsAliasReference(aliasAccess.Expression, semanticModel, valueAliases))
            return true;

        // Recursively check descendant nodes for result.Value access
        var memberAccesses = expression.DescendantNodes().OfType<MemberAccessExpressionSyntax>();
        foreach (var ma in memberAccesses)
            if (ma.Name.Identifier.ValueText == "Value")
            {
                var typeInfo = semanticModel.GetTypeInfo(ma.Expression);
                if (IsResultType(typeInfo.Type))
                    return true;

                // Fallback: check by variable naming
                if (ma.Expression is IdentifierNameSyntax identifier &&
                    identifier.Identifier.ValueText.ToLowerInvariant().Contains("result"))
                    return true;
            }

        if (ContainsAliasReference(expression, semanticModel, valueAliases))
            return true;

        return false;
    }

    private static bool ContainsResultValueInSubtree(SyntaxNode node, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        var memberAccesses = node.DescendantNodes().OfType<MemberAccessExpressionSyntax>();

        if (memberAccesses.Any(ma =>
                ma.Name.Identifier.ValueText == "Value" &&
                (IsResultType(semanticModel.GetTypeInfo(ma.Expression).Type) ||
                 (ma.Expression is IdentifierNameSyntax identifier && identifier.Identifier.ValueText.ToLowerInvariant().Contains("result")))))
            return true;

        return ContainsAliasReference(node, semanticModel, valueAliases);
    }

    private static bool IsValidationMethodName(string methodName)
    {
        var validationPrefixes = new[] { "Validate", "Check", "Verify", "Is", "Has", "Can", "Should", "Must" };
        var validationSuffixes = new[] { "Valid", "Empty", "Null", "Present", "Available", "Allowed" };

        return validationPrefixes.Any(prefix => methodName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
               validationSuffixes.Any(suffix => methodName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsComparisonOperation(BinaryExpressionSyntax expr) => expr.IsKind(SyntaxKind.EqualsExpression) ||
                                                                              expr.IsKind(SyntaxKind.NotEqualsExpression) ||
                                                                              expr.IsKind(SyntaxKind.LessThanExpression) ||
                                                                              expr.IsKind(SyntaxKind.LessThanOrEqualExpression) ||
                                                                              expr.IsKind(SyntaxKind.GreaterThanExpression) ||
                                                                              expr.IsKind(SyntaxKind.GreaterThanOrEqualExpression);

    private static bool ContainsResultValueAccess(SyntaxNode node, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        var memberAccesses = node.DescendantNodes().OfType<MemberAccessExpressionSyntax>();

        return memberAccesses.Any(ma =>
            ma.Name.Identifier.ValueText == "Value" &&
            IsResultType(semanticModel.GetTypeInfo(ma.Expression).Type))
               || ContainsAliasReference(node, semanticModel, valueAliases);
    }

    private static HashSet<ISymbol> CollectResultValueAliases(IEnumerable<StatementSyntax> statements, SemanticModel semanticModel)
    {
        var aliases = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        foreach (var statement in statements)
            if (statement is LocalDeclarationStatementSyntax local)
                foreach (var variable in local.Declaration.Variables)
                    if (variable.Initializer?.Value != null &&
                        ContainsResultValueInExpression(variable.Initializer.Value, semanticModel, null))
                    {
                        var symbol = semanticModel.GetDeclaredSymbol(variable);
                        if (symbol != null)
                            aliases.Add(symbol);
                    }

        return aliases;
    }

    private static HashSet<ISymbol> CollectResultValueAliasesBefore(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        if (ifStatement.Parent is not BlockSyntax block)
            return new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        var aliases = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var statement in block.Statements)
        {
            if (statement == ifStatement)
                break;

            if (statement is not LocalDeclarationStatementSyntax local)
                continue;

            foreach (var variable in local.Declaration.Variables)
            {
                if (variable.Initializer?.Value == null)
                    continue;

                if (!ContainsResultValueInExpression(variable.Initializer.Value, semanticModel, null))
                    continue;

                var symbol = semanticModel.GetDeclaredSymbol(variable);
                if (symbol != null)
                    aliases.Add(symbol);
            }
        }

        return aliases;
    }

    private static bool ContainsAliasReference(SyntaxNode node, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        if (valueAliases == null || valueAliases.Count == 0)
            return false;

        foreach (var identifier in node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            if (IsAliasReference(identifier, semanticModel, valueAliases))
                return true;

        return false;
    }

    private static bool IsAliasReference(SyntaxNode node, SemanticModel semanticModel, ISet<ISymbol>? valueAliases)
    {
        if (valueAliases == null || valueAliases.Count == 0)
            return false;

        var symbol = semanticModel.GetSymbolInfo(node).Symbol;
        return symbol != null && valueAliases.Contains(symbol);
    }


    private static bool IsFailureReturn(ReturnStatementSyntax returnStmt, SemanticModel semanticModel)
    {
        if (returnStmt.Expression == null)
            return false;

        // Check if returning a Result.Failure or similar
        var typeInfo = semanticModel.GetTypeInfo(returnStmt.Expression);
        if (IsResultType(typeInfo.Type))
        {
            // Look for Result.Failure patterns
            var text = returnStmt.Expression.ToString();
            return text.Contains("Failure") || text.Contains("Error");
        }

        return false;
    }

    private static bool ContainsFailureReturn(StatementSyntax statement, SemanticModel semanticModel)
    {
        return statement switch
        {
            ReturnStatementSyntax returnStatement => IsFailureReturn(returnStatement, semanticModel),
            BlockSyntax block => block.Statements.OfType<ReturnStatementSyntax>().Any(ret => IsFailureReturn(ret, semanticModel)),
            _ => false
        };
    }

    private static string ExtractValidationDescription(SyntaxNode node)
    {
        // Try to extract a meaningful description of the validation
        var invocations = node.DescendantNodes().OfType<InvocationExpressionSyntax>();

        foreach (var invocation in invocations)
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var methodName = memberAccess.Name.Identifier.ValueText;
                if (IsValidationMethodName(methodName)) return $"predicate based on {methodName}";
            }

        // Look for comparison operations
        var comparisons = node.DescendantNodes().OfType<BinaryExpressionSyntax>();
        foreach (var comp in comparisons)
            if (IsComparisonOperation(comp))
                return "value comparison predicate";

        return "validation predicate";
    }

    private static string ExtractGuardDescription(ReturnStatementSyntax returnStmt, SemanticModel semanticModel)
    {
        // Extract description for guard clause patterns
        var containingIf = returnStmt.FirstAncestorOrSelf<IfStatementSyntax>();
        if (containingIf != null) return ExtractValidationDescription(containingIf.Condition);

        return "validation predicate";
    }

    private static bool IsDirectGuardClause(ReturnStatementSyntax returnStmt, SyntaxList<StatementSyntax> statements)
    {
        // A direct guard clause is a failure return that's not inside a nested if statement
        // within the same success check block

        // If the return statement is inside a nested if, it's not a direct guard clause
        foreach (var statement in statements)
            if (statement is IfStatementSyntax nestedIf &&
                nestedIf.DescendantNodes().Contains(returnStmt))
                return false; // This return is inside a nested validation if

        // Also check if there are validation if statements in the same block
        // If there are validation ifs, then failure returns in the same block
        // are likely part of the validation flow, not guard clauses
        foreach (var statement in statements)
            if (statement is IfStatementSyntax ifStmt &&
                statement != returnStmt.FirstAncestorOrSelf<IfStatementSyntax>())
                // If there's a validation if in the same block, this return is likely
                // the else part of validation, not a guard clause
                return false;

        return true; // This is a direct return statement
    }

    private static bool IsNestedInsideResultSuccessCheck(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        // Check if this if statement is nested inside another if statement that checks result.IsSuccess
        var parentIf = ifStatement.Parent?.FirstAncestorOrSelf<IfStatementSyntax>();

        while (parentIf != null)
        {
            if (IsResultSuccessCheck(parentIf.Condition, semanticModel))
                return true;

            parentIf = parentIf.Parent?.FirstAncestorOrSelf<IfStatementSyntax>();
        }

        return false;
    }

    private static bool MethodAlreadyUsesEnsure(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        // Check if the method containing this if statement already uses Result.Ensure patterns
        var containingMethod = ifStatement.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null)
            return false;

        var invocations = containingMethod.DescendantNodes().OfType<InvocationExpressionSyntax>();

        return invocations.Any(invocation =>
            invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Ensure" &&
            IsResultType(semanticModel.GetTypeInfo(memberAccess.Expression).Type));
    }
}
