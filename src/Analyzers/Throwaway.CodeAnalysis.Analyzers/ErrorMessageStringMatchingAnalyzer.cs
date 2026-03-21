using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

/// <summary>
///     Detects string matching on Result.Error.Message for control flow decisions.
///     This is an anti-pattern that couples business logic to error message text.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ErrorMessageStringMatchingAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR050";
    public const string StringContainsDiagnosticId = "THR0501";
    public const string StringStartsWithDiagnosticId = "THR0502";
    public const string StringEndsWithDiagnosticId = "THR0503";
    public const string StringIndexOfDiagnosticId = "THR0504";
    public const string ErrorMessageInConditionalDiagnosticId = "THR0505";

    private static readonly DiagnosticDescriptor StringMatchingRule = new(
        DiagnosticId,
        "Avoid string matching on Error.Message for control flow",
        "Avoid string matching on Result.Error.Message for control flow decisions - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Warning,
        true,
        "String matching on error messages couples business logic to message text. Use typed error codes, pattern matching on Error.Code, or Result.Match() for safer error handling.");

    private static readonly DiagnosticDescriptor StringContainsRule = new(
        StringContainsDiagnosticId,
        "Avoid using .Contains() on Error.Message for control flow",
        "Avoid using .Contains() on Result.Error.Message - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Warning,
        true,
        "Using .Contains() on error messages for control flow is fragile. Use typed error codes or Match() pattern for safer error handling.");

    private static readonly DiagnosticDescriptor StringStartsWithRule = new(
        StringStartsWithDiagnosticId,
        "Avoid using .StartsWith() on Error.Message for control flow",
        "Avoid using .StartsWith() on Result.Error.Message - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Warning,
        true,
        "Using .StartsWith() on error messages for control flow is fragile. Use typed error codes or Match() pattern for safer error handling.");

    private static readonly DiagnosticDescriptor StringEndsWithRule = new(
        StringEndsWithDiagnosticId,
        "Avoid using .EndsWith() on Error.Message for control flow",
        "Avoid using .EndsWith() on Result.Error.Message - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Warning,
        true,
        "Using .EndsWith() on error messages for control flow is fragile. Use typed error codes or Match() pattern for safer error handling.");

    private static readonly DiagnosticDescriptor StringIndexOfRule = new(
        StringIndexOfDiagnosticId,
        "Avoid using .IndexOf() on Error.Message for control flow",
        "Avoid using .IndexOf() on Result.Error.Message - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Warning,
        true,
        "Using .IndexOf() on error messages for control flow is fragile. Use typed error codes or Match() pattern for safer error handling.");

    private static readonly DiagnosticDescriptor ErrorMessageInConditionalRule = new(
        ErrorMessageInConditionalDiagnosticId,
        "Error.Message used in conditional expression",
        "Result.Error.Message used in conditional - use typed error codes or Match() instead",
        "Result",
        DiagnosticSeverity.Info,
        true,
        "Using Error.Message in conditional expressions indicates string-based error handling. Consider using typed error codes or Match() pattern.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            StringMatchingRule,
            StringContainsRule,
            StringStartsWithRule,
            StringEndsWithRule,
            StringIndexOfRule,
            ErrorMessageInConditionalRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);

        // Register for invocation expressions (Contains, StartsWith, EndsWith, IndexOf)
        context.RegisterSyntaxNodeAction(AnalyzeStringMethodInvocation, SyntaxKind.InvocationExpression);

        // Register for conditional access expressions (?.Message?.Contains())
        context.RegisterSyntaxNodeAction(AnalyzeConditionalAccess, SyntaxKind.ConditionalAccessExpression);

        // Register for member binding expressions in conditional access (?.Contains, ?.Message)
        context.RegisterSyntaxNodeAction(AnalyzeMemberBinding, SyntaxKind.MemberBindingExpression);

        // Register for specific binary expression kinds (comparing Error.Message)
        context.RegisterSyntaxNodeAction(AnalyzeBinaryExpression, SyntaxKind.EqualsExpression);
        context.RegisterSyntaxNodeAction(AnalyzeBinaryExpression, SyntaxKind.NotEqualsExpression);

        // Register for member access in conditional contexts
        context.RegisterSyntaxNodeAction(AnalyzeMemberAccessInConditionals, SyntaxKind.SimpleMemberAccessExpression);
    }

    private static void AnalyzeMemberBinding(SyntaxNodeAnalysisContext context)
    {
        var memberBinding = (MemberBindingExpressionSyntax)context.Node;

        var methodName = memberBinding.Name.Identifier.ValueText;

        // Check for string methods: ?.Contains(...), ?.StartsWith(...), etc.
        if (methodName is not ("Contains" or "StartsWith" or "EndsWith" or "IndexOf"))
            return;

        // Check if there's an invocation attached to this binding
        if (memberBinding.Parent is not InvocationExpressionSyntax)
            return;

        // Walk up the conditional access chain to see if we're accessing Error.Message
        var current = context.Node.Parent;
        while (current != null)
        {
            if (current is ConditionalAccessExpressionSyntax conditionalAccess)
            {
                // Check if this conditional access is on Error.Message
                if (IsErrorMessageConditionalAccess(conditionalAccess.Expression, context))
                {
                    if (IsInTestFile(context) || IsInLoggingContext(context))
                        return;

                    DiagnosticDescriptor rule = methodName switch
                    {
                        "Contains" => StringContainsRule,
                        "StartsWith" => StringStartsWithRule,
                        "EndsWith" => StringEndsWithRule,
                        "IndexOf" => StringIndexOfRule,
                        _ => StringMatchingRule
                    };

                    context.ReportDiagnostic(Diagnostic.Create(
                        rule,
                        memberBinding.Name.GetLocation()));
                    return;
                }
            }

            // Stop if we hit a non-conditional boundary
            if (current is MemberAccessExpressionSyntax or ExpressionStatementSyntax or AssignmentExpressionSyntax)
                break;

            current = current.Parent;
        }
    }

    private static void AnalyzeStringMethodInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return;

        var methodName = memberAccess.Name.Identifier.ValueText;

        // Check if this is a string method we care about
        if (methodName is not ("Contains" or "StartsWith" or "EndsWith" or "IndexOf"))
            return;

        // Check if this is operating on Error.Message
        if (!IsErrorMessageAccess(memberAccess.Expression, context, out _))
            return;

        // Don't report in test files
        if (IsInTestFile(context))
            return;

        // Check if this is in a logging context (allowed)
        if (IsInLoggingContext(context))
            return;

        DiagnosticDescriptor rule = methodName switch
        {
            "Contains" => StringContainsRule,
            "StartsWith" => StringStartsWithRule,
            "EndsWith" => StringEndsWithRule,
            "IndexOf" => StringIndexOfRule,
            _ => StringMatchingRule
        };

        context.ReportDiagnostic(Diagnostic.Create(
            rule,
            memberAccess.Name.GetLocation()));
    }

    private static void AnalyzeConditionalAccess(SyntaxNodeAnalysisContext context)
    {
        var conditionalAccess = (ConditionalAccessExpressionSyntax)context.Node;

        // Check for patterns like: result.Error?.Message?.Contains("...")
        // WhenNotNull can be:
        // 1. MemberBindingExpressionSyntax with invocation (nested conditional access)
        // 2. Direct InvocationExpressionSyntax (simple conditional access)

        string? methodName = null;
        SyntaxNode? targetNode = null;

        if (conditionalAccess.WhenNotNull is MemberBindingExpressionSyntax memberBinding)
        {
            // Check if this is a method call like ?.Contains(...)
            if (memberBinding.Name.Identifier.ValueText is "Contains" or "StartsWith" or "EndsWith" or "IndexOf")
            {
                methodName = memberBinding.Name.Identifier.ValueText;
                targetNode = memberBinding.Name;
            }
            // Check if there's an invocation attached to the member binding
            else if (memberBinding.Parent is InvocationExpressionSyntax invocation &&
                     invocation.Expression == memberBinding)
            {
                // The invocation is on this binding, get method name from the binding
                methodName = memberBinding.Name.Identifier.ValueText;
                targetNode = memberBinding.Name;
            }
        }
        else if (conditionalAccess.WhenNotNull is InvocationExpressionSyntax invocation)
        {
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                methodName = memberAccess.Name.Identifier.ValueText;
                targetNode = memberAccess.Name;
            }
        }

        if (methodName == null || targetNode == null)
            return;

        if (methodName is not ("Contains" or "StartsWith" or "EndsWith" or "IndexOf"))
            return;

        // Check if the left side is Error.Message
        // For nested conditional access like result.Error?.Message?.Contains(...):
        // - conditionalAccess.Expression is the first conditional access (result.Error?.Message)
        // - We need to drill into it to check if it ends with .Message
        if (!IsErrorMessageConditionalAccess(conditionalAccess.Expression, context))
            return;

        if (IsInTestFile(context) || IsInLoggingContext(context))
            return;

        DiagnosticDescriptor rule = methodName switch
        {
            "Contains" => StringContainsRule,
            "StartsWith" => StringStartsWithRule,
            "EndsWith" => StringEndsWithRule,
            "IndexOf" => StringIndexOfRule,
            _ => StringMatchingRule
        };

        context.ReportDiagnostic(Diagnostic.Create(
            rule,
            targetNode.GetLocation()));
    }

    private static bool IsErrorMessageConditionalAccess(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        // Handle nested conditional access: result.Error?.Message
        if (expression is ConditionalAccessExpressionSyntax innerConditional)
        {
            // Check if inner.WhenNotNull is accessing Message property
            if (innerConditional.WhenNotNull is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Name.Identifier.ValueText == "Message")
            {
                // Check if inner.Expression is Error access on a Result
                return IsErrorAccessOnResult(innerConditional.Expression, context);
            }
        }

        // Handle simple case (not conditional access)
        return IsErrorMessageAccess(expression, context, out _);
    }

    private static bool IsErrorAccessOnResult(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        // Check for result.Error pattern
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Error")
        {
            return IsResultType(context, memberAccess.Expression);
        }

        // Check for conditional access: result?.Error
        if (expression is ConditionalAccessExpressionSyntax conditional)
        {
            if (conditional.WhenNotNull is MemberAccessExpressionSyntax errorMember &&
                errorMember.Name.Identifier.ValueText == "Error")
            {
                return IsResultType(context, conditional.Expression);
            }
        }

        return false;
    }

    private static void AnalyzeBinaryExpression(SyntaxNodeAnalysisContext context)
    {
        var binaryExpression = (BinaryExpressionSyntax)context.Node;

        // Only check for equality operators
        if (!binaryExpression.OperatorToken.IsKind(SyntaxKind.EqualsEqualsToken) &&
            !binaryExpression.OperatorToken.IsKind(SyntaxKind.ExclamationEqualsToken))
            return;

        // Check if either side accesses Error.Message
        CheckSideForErrorMessageAccess(context, binaryExpression.Left);
        CheckSideForErrorMessageAccess(context, binaryExpression.Right);
    }

    private static void CheckSideForErrorMessageAccess(SyntaxNodeAnalysisContext context, ExpressionSyntax side)
    {
        if (side is not MemberAccessExpressionSyntax memberAccess)
            return;

        if (memberAccess.Name.Identifier.ValueText != "Message")
            return;

        // Check if this is Error.Message on a Result
        if (memberAccess.Expression is not MemberAccessExpressionSyntax errorMember)
            return;

        if (errorMember.Name.Identifier.ValueText != "Error")
            return;

        if (!IsResultType(context, errorMember.Expression))
            return;

        if (IsInTestFile(context) || IsInLoggingContext(context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            ErrorMessageInConditionalRule,
            memberAccess.GetLocation()));
    }

    private static void AnalyzeMemberAccessInConditionals(SyntaxNodeAnalysisContext context)
    {
        var memberAccess = (MemberAccessExpressionSyntax)context.Node;

        // Only care about Message property access
        if (memberAccess.Name.Identifier.ValueText != "Message")
            return;

        // Check if this is Error.Message
        if (memberAccess.Expression is not MemberAccessExpressionSyntax errorMember)
            return;

        if (errorMember.Name.Identifier.ValueText != "Error")
            return;

        if (!IsResultType(context, errorMember.Expression))
            return;

        // Check if we're in a conditional context (if statement, ternary, etc.)
        if (!IsInConditionalContext(memberAccess))
            return;

        if (IsInTestFile(context) || IsInLoggingContext(context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            ErrorMessageInConditionalRule,
            memberAccess.Name.GetLocation()));
    }

    private static bool IsInConditionalContext(SyntaxNode node)
    {
        var current = node.Parent;
        while (current != null)
        {
            switch (current)
            {
                case ConditionalExpressionSyntax:
                case SwitchExpressionSyntax:
                    // These are actual conditional contexts
                    return true;

                case IfStatementSyntax ifStatement:
                    // Only report if we're in the condition, not the body
                    return ifStatement.Condition == node ||
                           (ifStatement.Condition != null && ifStatement.Condition.Span.Contains(node.Span));

                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression or (int)SyntaxKind.LogicalOrExpression }:
                    return true;

                // Stop at certain boundaries
                case MethodDeclarationSyntax:
                case LocalFunctionStatementSyntax:
                case LambdaExpressionSyntax:
                case InvocationExpressionSyntax:
                    // If we reach a method invocation, we're not in a conditional context anymore
                    return false;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsErrorMessageAccess(ExpressionSyntax expression, SyntaxNodeAnalysisContext context, out ExpressionSyntax? resultExpression)
    {
        resultExpression = null;

        // Check for direct Message access: result.Error.Message
        if (expression is MemberAccessExpressionSyntax memberAccess)
        {
            if (memberAccess.Name.Identifier.ValueText == "Message")
            {
                if (memberAccess.Expression is MemberAccessExpressionSyntax errorMember &&
                    errorMember.Name.Identifier.ValueText == "Error")
                {
                    if (IsResultType(context, errorMember.Expression))
                    {
                        resultExpression = errorMember.Expression;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsResultType(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        var typeInfo = context.SemanticModel.GetTypeInfo(expression);
        return ResultTypeFacts.IsResult(typeInfo.Type);
    }

    private static bool IsInTestFile(SyntaxNodeAnalysisContext context)
    {
        return context.IsTestProject();
    }

    private static bool IsInLoggingContext(SyntaxNodeAnalysisContext context)
    {
        // Walk up the tree to see if we're inside a logging method call
        var current = context.Node.Parent;
        while (current != null)
        {
            switch (current)
            {
                case InvocationExpressionSyntax invocation:
                    string? methodName = null;
                    if (invocation.Expression is MemberAccessExpressionSyntax logMember)
                    {
                        methodName = logMember.Name.Identifier.ValueText;
                    }
                    else if (invocation.Expression is IdentifierNameSyntax identifier)
                    {
                        methodName = identifier.Identifier.ValueText;
                    }

                    if (methodName != null)
                    {
                        // Check for common logging method names
                        if (IsLoggingMethodName(methodName))
                            return true;

                        // Check if the method name contains "Log"
                        if (methodName.Contains("Log", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    break;

                case MethodDeclarationSyntax:
                case LocalFunctionStatementSyntax:
                case LambdaExpressionSyntax:
                    // Stop at method boundaries
                    return false;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsLoggingMethodName(string methodName) => methodName switch
    {
        "LogInformation" or "LogDebug" or "LogTrace" or "LogWarning" or "LogError" or "LogCritical" => true,
        "Info" or "Debug" or "Warn" or "Error" or "Fatal" => true,
        "WriteLine" => true,
        _ => false
    };
}
