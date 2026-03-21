using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class UnsafeResultAccessAnalyzer : DiagnosticAnalyzer
{
    public const string NullForgivingResultAccessId = "THR004";
    public const string NullForgivingMemberAccessId = "THR005";
    public const string UncheckedResultValueAccessId = "THR006";
    public const string ManualErrorPropagationId = "THR333";

    public static readonly DiagnosticDescriptor NullForgivingResultAccessRule = new(
        NullForgivingResultAccessId,
        "Unsafe access to Result using null-forgiving operator",
        "Unsafe access to Result.{0} using null-forgiving operator '!' and use proper Result patterns like Bind(), Map(), or early returns with IsSuccess/IsFailure checks",
        "Safety",
        DiagnosticSeverity.Error,
        true,
        "Using the null-forgiving operator (!) to access Result properties bypasses the type's safety mechanisms and can lead to runtime exceptions. Use proper Result patterns like Bind(), Map(), or explicit IsSuccess/IsFailure checks with early returns instead.");

    public static readonly DiagnosticDescriptor NullForgivingMemberAccessRule = new(
        NullForgivingMemberAccessId,
        "Unsafe null-forgiving operator on Result member access",
        "Null-forgiving operator '!' used on Result member access; use proper Result patterns like Bind(), Map(), or explicit IsSuccess/IsFailure checks instead",
        "Safety",
        DiagnosticSeverity.Error,
        true,
        "Using the null-forgiving operator (!) on Result member access bypasses safety checks. Use proper Result patterns like Bind(), Map(), or explicit IsSuccess/IsFailure checks with early returns instead.");

    public static readonly DiagnosticDescriptor UncheckedResultValueAccessRule = new(
        UncheckedResultValueAccessId,
        "Unchecked access to Result property",
        "Unchecked access to Result.{0}; use proper Result patterns like Bind(), Map(), or check IsSuccess/IsFailure first",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Accessing Result.Value or Result.Error without first checking IsSuccess/IsFailure can lead to runtime exceptions. Use proper Result patterns like Bind(), Map(), early returns with explicit checks, or match patterns instead.");

    private static readonly DiagnosticDescriptor ManualErrorPropagationRule = new(
        ManualErrorPropagationId,
        "Convert failure without re-wrapping",
        "Use ConvertFailure() to propagate errors instead of Result.Failure(other.Error)",
        "Usage",
        DiagnosticSeverity.Warning,
        true,
        "When you already have a Result failure, call ConvertFailure() to project it into the target Result shape instead of recreating Result.Failure(result.Error!).");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            NullForgivingResultAccessRule,
            NullForgivingMemberAccessRule,
            UncheckedResultValueAccessRule,
            ManualErrorPropagationRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzePostfixUnaryExpression, SyntaxKind.SuppressNullableWarningExpression);
        context.RegisterSyntaxNodeAction(AnalyzeMemberAccess, SyntaxKind.SimpleMemberAccessExpression);
        context.RegisterSyntaxNodeAction(AnalyzeResultFailureInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzePostfixUnaryExpression(SyntaxNodeAnalysisContext context)
    {
        var postfixExpression = (PostfixUnaryExpressionSyntax)context.Node;

        if (postfixExpression.OperatorToken.IsKind(SyntaxKind.ExclamationToken))
        {
            // Check for result!.Value or result!.Error patterns
            if (postfixExpression.Operand is MemberAccessExpressionSyntax memberAccess)
            {
                var memberName = memberAccess.Name.Identifier.ValueText;
                if ((memberName == "Value" || memberName == "Error") && IsResultType(context, memberAccess.Expression))
                {
                    if (IsGuardedResultAccess(memberAccess, context))
                        return;

                    var diagnostic = Diagnostic.Create(
                        NullForgivingResultAccessRule,
                        postfixExpression.GetLocation(),
                        memberName);

                    context.ReportDiagnostic(diagnostic);
                }
            }
            // Check for (result.Value)! patterns
            else if (postfixExpression.Operand is ParenthesizedExpressionSyntax parenthesized &&
                     parenthesized.Expression is MemberAccessExpressionSyntax parenthesizedMemberAccess)
            {
                var memberName = parenthesizedMemberAccess.Name.Identifier.ValueText;
                if ((memberName == "Value" || memberName == "Error") && IsResultType(context, parenthesizedMemberAccess.Expression))
                {
                    if (IsGuardedResultAccess(parenthesizedMemberAccess, context))
                        return;

                    var diagnostic = Diagnostic.Create(
                        NullForgivingMemberAccessRule,
                        postfixExpression.GetLocation());

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context)
    {
        var memberAccess = (MemberAccessExpressionSyntax)context.Node;
        var memberName = memberAccess.Name.Identifier.ValueText;

        // Only analyze Value and Error property access
        if (memberName != "Value" && memberName != "Error")
            return;

        // Check if this is a Result type
        if (!IsResultType(context, memberAccess.Expression))
            return;

        // Skip if this is a method call (potential proper Result pattern usage)
        if (IsMethodAccess(memberAccess))
            return;

        // Check if this member access is part of a null-forgiving expression pattern: result!.Value
        if (IsPartOfNullForgivingExpression(memberAccess))
        {
            // For the pattern result!.Value, we should report the null-forgiving diagnostic
            // The expression part is the PostfixUnaryExpression (result!), so we need to get its operand (result)
            var postfixExpression = (PostfixUnaryExpressionSyntax)memberAccess.Expression;
            if (IsResultType(context, postfixExpression.Operand))
            {
                var diagnostic = Diagnostic.Create(
                    NullForgivingResultAccessRule,
                    memberAccess.GetLocation(),
                    memberName);

                context.ReportDiagnostic(diagnostic);
            }

            return;
        }

        // Skip if this access is in a safe context (within IsSuccess/IsFailure check)
        if (IsGuardedResultAccess(memberAccess, context))
            return;

        var uncheckedDiagnostic = Diagnostic.Create(
            UncheckedResultValueAccessRule,
            memberAccess.GetLocation(),
            memberName);

        context.ReportDiagnostic(uncheckedDiagnostic);
    }

    private static bool IsResultType(SyntaxNodeAnalysisContext context, SyntaxNode expression)
    {
        var typeInfo = context.SemanticModel.GetTypeInfo(expression);
        return ResultTypeFacts.IsResult(typeInfo.Type);
    }

    private static bool IsGuardedResultAccess(MemberAccessExpressionSyntax memberAccess, SyntaxNodeAnalysisContext context)
    {
        return IsInSafeContext(memberAccess, context.SemanticModel) ||
               IsGuardedByPatternExit(memberAccess, context.SemanticModel);
    }

    private static bool IsMethodAccess(MemberAccessExpressionSyntax memberAccess)
    {
        // Check if this member access is part of a method call (could be proper Result pattern usage)
        var parent = memberAccess.Parent;

        // If this is part of a method invocation, allow it (proper Result patterns use methods like Bind, Map)
        if (parent is InvocationExpressionSyntax) return true;

        return false;
    }

    private static void AnalyzeResultFailureInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return;

        if (method.Name != "Failure")
            return;

        if (!ResultTypeFacts.IsResult(method.ContainingType))
            return;

        if (invocation.ArgumentList.Arguments.Count == 0)
            return;

        var argumentExpression = invocation.ArgumentList.Arguments[0].Expression;
        if (!TryGetErrorAccess(argumentExpression, out var referencedExpression))
            return;

        if (!IsResultType(context, referencedExpression))
            return;

        context.ReportDiagnostic(Diagnostic.Create(ManualErrorPropagationRule, argumentExpression.GetLocation()));
    }

    private static bool TryGetErrorAccess(ExpressionSyntax expression, out ExpressionSyntax receiver)
    {
        receiver = null!;
        var unwrapped = RemoveNullForgiving(expression);
        if (unwrapped is MemberAccessExpressionSyntax member && member.Name.Identifier.ValueText == "Error")
        {
            receiver = member.Expression;
            return true;
        }

        return false;
    }

    private static ExpressionSyntax RemoveNullForgiving(ExpressionSyntax expression) =>
        expression is PostfixUnaryExpressionSyntax postfix && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression)
            ? postfix.Operand
            : expression;

    private static bool IsInSafeContext(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        // Walk up the syntax tree to find if we're in a safe context
        var current = memberAccess.Parent;

        while (current != null)
        {
            switch (current)
            {
                // Check if we're in an if statement that checks IsSuccess/IsFailure
                case IfStatementSyntax ifStatement:
                    if (IsResultSafetyCheck(ifStatement.Condition, memberAccess, semanticModel))
                        return true;
                    break;

                // Check if we're in a conditional expression (ternary operator)
                case ConditionalExpressionSyntax conditional:
                    if (IsResultSafetyCheck(conditional.Condition, memberAccess, semanticModel))
                        return true;
                    break;

                // Check if we're in a logical AND expression where the left side checks safety
                case BinaryExpressionSyntax { OperatorToken.ValueText: "&&" } binary:
                    if (IsResultSafetyCheck(binary.Left, memberAccess, semanticModel))
                        return true;
                    break;

                // If we hit a method boundary, stop looking
                case MethodDeclarationSyntax:
                case LocalFunctionStatementSyntax:
                case AnonymousFunctionExpressionSyntax:
                    return false;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsResultSafetyCheck(SyntaxNode condition, MemberAccessExpressionSyntax targetMemberAccess, SemanticModel semanticModel)
    {
        // Get the variable being accessed in the target member access
        var targetVariable = GetVariableName(targetMemberAccess.Expression);
        if (targetVariable == null) return false;

        return CheckConditionForSafety(condition, targetVariable, targetMemberAccess.Name.Identifier.ValueText, semanticModel);
    }

    private static bool IsGuardedByPatternExit(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        var identifier = GetVariableName(memberAccess.Expression);
        if (identifier == null)
            return false;

        if (memberAccess.FirstAncestorOrSelf<StatementSyntax>() is not { } statement)
        {
            return false;
        }

        foreach (var preceding in EnumeratePrecedingStatements(statement))
        {
            if (preceding is IfStatementSyntax ifStatement && StatementGuaranteesExit(ifStatement.Statement))
            {
                var guardResult = AnalyzeGuardCondition(ifStatement.Condition, identifier);
                if (guardResult == PatternGuardResult.Failure && memberAccess.Name.Identifier.ValueText == "Value")
                    return true;

                if (guardResult == PatternGuardResult.Success && memberAccess.Name.Identifier.ValueText == "Error")
                    return true;
            }
        }

        return false;
    }

    private static IEnumerable<StatementSyntax> EnumeratePrecedingStatements(StatementSyntax startingStatement)
    {
        var current = startingStatement;
        while (current != null)
        {
            if (current.Parent is not BlockSyntax block)
                yield break;

            var index = block.Statements.IndexOf(current);
            for (var i = index - 1; i >= 0; i--)
                yield return block.Statements[i];

            current = block.Parent as StatementSyntax;
        }
    }

    private static PatternGuardResult AnalyzeGuardCondition(SyntaxNode condition, string targetVariable)
    {
        switch (condition)
        {
            case MemberAccessExpressionSyntax memberAccess when GetVariableName(memberAccess.Expression) == targetVariable:
                return memberAccess.Name.Identifier.ValueText switch
                {
                    "IsFailure" => PatternGuardResult.Failure,
                    "IsSuccess" => PatternGuardResult.Success,
                    _ => PatternGuardResult.None
                };
            case PrefixUnaryExpressionSyntax { OperatorToken.ValueText: "!" } unary
                when unary.Operand is MemberAccessExpressionSyntax negatedMember &&
                     GetVariableName(negatedMember.Expression) == targetVariable:
                return negatedMember.Name.Identifier.ValueText switch
                {
                    "IsFailure" => PatternGuardResult.Success,
                    "IsSuccess" => PatternGuardResult.Failure,
                    _ => PatternGuardResult.None
                };
            case IsPatternExpressionSyntax pattern when GetVariableName(pattern.Expression) == targetVariable:
                return AnalyzePattern(pattern.Pattern);
            case ParenthesizedExpressionSyntax parenthesized:
                return AnalyzeGuardCondition(parenthesized.Expression, targetVariable);
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalOrExpression):
                {
                    var left = AnalyzeGuardCondition(binary.Left, targetVariable);
                    if (left != PatternGuardResult.None)
                        return left;

                    return AnalyzeGuardCondition(binary.Right, targetVariable);
                }
            default:
                return PatternGuardResult.None;
        }
    }

    private static PatternGuardResult AnalyzePattern(PatternSyntax pattern)
    {
        if (pattern is RecursivePatternSyntax { PropertyPatternClause: { } clause })
        {
            foreach (var subPattern in clause.Subpatterns)
            {
                var name = subPattern.NameColon?.Name.Identifier.ValueText;
                if (name is null)
                    continue;

                if (name == "IsFailure")
                {
                    if (IsBooleanPattern(subPattern.Pattern, true))
                        return PatternGuardResult.Failure;

                    if (IsBooleanPattern(subPattern.Pattern, false))
                        return PatternGuardResult.Success;
                }

                if (name == "IsSuccess")
                {
                    if (IsBooleanPattern(subPattern.Pattern, true))
                        return PatternGuardResult.Success;

                    if (IsBooleanPattern(subPattern.Pattern, false))
                        return PatternGuardResult.Failure;
                }
            }
        }

        return PatternGuardResult.None;
    }

    private static bool IsBooleanPattern(PatternSyntax pattern, bool expectedValue)
    {
        return pattern switch
        {
            ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal } =>
                expectedValue ? literal.IsKind(SyntaxKind.TrueLiteralExpression) : literal.IsKind(SyntaxKind.FalseLiteralExpression),
            _ => false
        };
    }

    private static bool StatementGuaranteesExit(StatementSyntax statement) => statement switch
    {
        ReturnStatementSyntax => true,
        ThrowStatementSyntax => true,
        BlockSyntax block when block.Statements.Count > 0 =>
            StatementGuaranteesExit(block.Statements[block.Statements.Count - 1]),
        _ => false
    };

    private static bool CheckConditionForSafety(SyntaxNode condition, string targetVariable, string targetMember, SemanticModel semanticModel)
    {
        switch (condition)
        {
            case MemberAccessExpressionSyntax memberAccess:
                var conditionVariable = GetVariableName(memberAccess.Expression);
                var memberName = memberAccess.Name.Identifier.ValueText;

                // Check if the condition is checking the same variable
                if (conditionVariable == targetVariable)
                {
                    // For Value access, we need IsSuccess check
                    if (targetMember == "Value" && memberName == "IsSuccess")
                        return true;

                    // For Error access, we need IsFailure check
                    if (targetMember == "Error" && memberName == "IsFailure")
                        return true;
                }

                break;

            case BinaryExpressionSyntax binary:
                // Check both sides of binary expressions (&&, ||, etc.)
                return CheckConditionForSafety(binary.Left, targetVariable, targetMember, semanticModel) ||
                       CheckConditionForSafety(binary.Right, targetVariable, targetMember, semanticModel);

            case PrefixUnaryExpressionSyntax { OperatorToken.ValueText: "!" } unary:
                // Handle negated conditions like !result.IsFailure
                if (unary.Operand is MemberAccessExpressionSyntax negatedMember)
                {
                    var negatedVariable = GetVariableName(negatedMember.Expression);
                    var negatedMemberName = negatedMember.Name.Identifier.ValueText;

                    if (negatedVariable == targetVariable)
                    {
                        // !result.IsFailure is equivalent to result.IsSuccess
                        if (targetMember == "Value" && negatedMemberName == "IsFailure")
                            return true;

                        // !result.IsSuccess is equivalent to result.IsFailure
                        if (targetMember == "Error" && negatedMemberName == "IsSuccess")
                            return true;
                    }
                }

                break;
        }

        return false;
    }

    private static string? GetVariableName(SyntaxNode expression) => expression switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax memberAccess => GetVariableName(memberAccess.Expression),
        _ => null
    };

    private static bool IsPartOfNullForgivingExpression(MemberAccessExpressionSyntax memberAccess) =>
        // Check if the expression part of this member access is a null-forgiving operator
        // Pattern: result!.Value (where result! is the expression part)
        memberAccess.Expression is PostfixUnaryExpressionSyntax { OperatorToken.ValueText: "!" };

    private enum PatternGuardResult
    {
        None,
        Failure,
        Success
    }
}
