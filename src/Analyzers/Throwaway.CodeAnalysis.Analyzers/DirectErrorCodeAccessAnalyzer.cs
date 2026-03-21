using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

/// <summary>
///     Detects direct access to Error.Code property for control flow without using Match().
///     Suggests using the Match() pattern for more functional error handling.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class DirectErrorCodeAccessAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR051";
    public const string ErrorCodeInConditionalDiagnosticId = "THR0511";
    public const string ErrorCodeComparisonDiagnosticId = "THR0512";
    public const string ErrorSwitchMissingDiagnosticId = "THR0513";

    private static readonly DiagnosticDescriptor DirectCodeAccessRule = new(
        DiagnosticId,
        "Prefer Match() over direct Error.Code access",
        "Consider using Result.Match() instead of direct Error.Code access for better functional composition",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Using Result.Match() provides a more functional approach to error handling and ensures both success and failure cases are explicitly handled.");

    private static readonly DiagnosticDescriptor ErrorCodeInConditionalRule = new(
        ErrorCodeInConditionalDiagnosticId,
        "Error.Code used in conditional expression",
        "Result.Error.Code used in conditional - consider using Match() for safer error handling",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Direct Error.Code access in conditionals can be error-prone. Match() ensures both cases are handled explicitly.");

    private static readonly DiagnosticDescriptor ErrorCodeComparisonRule = new(
        ErrorCodeComparisonDiagnosticId,
        "Error.Code comparison without Match()",
        "Comparing Error.Code without Match() - consider pattern matching for safer error handling",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Pattern matching on Error.Code within Match() is more explicit about intent than direct comparisons.");

    private static readonly DiagnosticDescriptor ErrorSwitchMissingRule = new(
        ErrorSwitchMissingDiagnosticId,
        "Consider switch expression on Error.Code",
        "Consider using switch expression on Error.Code instead of if-else chain",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Switch expressions on error codes provide exhaustive handling and better readability.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            DirectCodeAccessRule,
            ErrorCodeInConditionalRule,
            ErrorCodeComparisonRule,
            ErrorSwitchMissingRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);

        // Register for member access expressions (Error.Code)
        context.RegisterSyntaxNodeAction(AnalyzeErrorCodeAccess, SyntaxKind.SimpleMemberAccessExpression);

        // Register for specific binary expression kinds (comparing Error.Code)
        context.RegisterSyntaxNodeAction(AnalyzeErrorCodeComparison, SyntaxKind.EqualsExpression);
        context.RegisterSyntaxNodeAction(AnalyzeErrorCodeComparison, SyntaxKind.NotEqualsExpression);
    }

    private static void AnalyzeErrorCodeAccess(SyntaxNodeAnalysisContext context)
    {
        var memberAccess = (MemberAccessExpressionSyntax)context.Node;

        // Only care about Code property access
        if (memberAccess.Name.Identifier.ValueText != "Code")
            return;

        // Check if this is Error.Code
        if (memberAccess.Expression is not MemberAccessExpressionSyntax errorMember)
            return;

        if (errorMember.Name.Identifier.ValueText != "Error")
            return;

        if (!IsResultType(context, errorMember.Expression))
            return;

        // Don't report in test files (assertions are expected there)
        if (IsInTestFile(context))
            return;

        // Check if we're in a Match expression (allowed - that's the proper pattern)
        if (IsInMatchContext(memberAccess))
            return;

        // Check if we're in a switch expression on Error (allowed - that's also proper)
        if (IsInSwitchExpressionOnError(memberAccess))
            return;

        // Report diagnostic
        context.ReportDiagnostic(Diagnostic.Create(
            DirectCodeAccessRule,
            memberAccess.Name.GetLocation()));
    }

    private static void AnalyzeErrorCodeComparison(SyntaxNodeAnalysisContext context)
    {
        var binaryExpression = (BinaryExpressionSyntax)context.Node;

        // Only check for equality operators
        if (!binaryExpression.OperatorToken.IsKind(SyntaxKind.EqualsEqualsToken) &&
            !binaryExpression.OperatorToken.IsKind(SyntaxKind.ExclamationEqualsToken))
            return;

        // Check if either side is Error.Code
        bool leftIsErrorCode = IsErrorCodeAccess(binaryExpression.Left, context);
        bool rightIsErrorCode = IsErrorCodeAccess(binaryExpression.Right, context);

        if (!leftIsErrorCode && !rightIsErrorCode)
            return;

        // Get the Result expression from the Error.Code access
        var resultExpression = leftIsErrorCode
            ? GetResultExpressionFromErrorCode(binaryExpression.Left)
            : GetResultExpressionFromErrorCode(binaryExpression.Right);

        if (resultExpression == null || !IsResultType(context, resultExpression))
            return;

        if (IsInTestFile(context))
            return;

        // Check if we're in a Match or proper pattern context
        if (IsInMatchContext(binaryExpression))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            ErrorCodeComparisonRule,
            binaryExpression.OperatorToken.GetLocation()));
    }

    private static bool IsErrorCodeAccess(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        // Handle direct member access: result.Error.Code
        if (expression is MemberAccessExpressionSyntax memberAccess)
        {
            if (memberAccess.Name.Identifier.ValueText != "Code")
                return false;

            if (memberAccess.Expression is MemberAccessExpressionSyntax errorMember &&
                errorMember.Name.Identifier.ValueText == "Error")
            {
                return IsResultType(context, errorMember.Expression);
            }
        }

        return false;
    }

    private static ExpressionSyntax? GetResultExpressionFromErrorCode(ExpressionSyntax expression)
    {
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Code" &&
            memberAccess.Expression is MemberAccessExpressionSyntax errorMember &&
            errorMember.Name.Identifier.ValueText == "Error")
        {
            return errorMember.Expression;
        }

        return null;
    }

    private static bool IsResultType(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        var typeInfo = context.SemanticModel.GetTypeInfo(expression);
        return ResultTypeFacts.IsResult(typeInfo.Type);
    }

    private static bool IsInMatchContext(SyntaxNode node)
    {
        var current = node.Parent;
        while (current != null)
        {
            // Check if we're inside a Match method call
            if (current is InvocationExpressionSyntax invocation)
            {
                if (invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                    memberAccess.Name.Identifier.ValueText == "Match")
                {
                    return true;
                }
            }

            // Check if we're inside a lambda that's a Match argument
            if (current is LambdaExpressionSyntax)
            {
                // Check if this lambda is passed to Match
                if (current.Parent is ArgumentSyntax argument &&
                    argument.Parent is ArgumentListSyntax argumentList &&
                    argumentList.Parent is InvocationExpressionSyntax parentInvocation)
                {
                    if (parentInvocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Name.Identifier.ValueText == "Match")
                    {
                        return true;
                    }
                }
            }

            // Stop at method boundaries
            if (current is MethodDeclarationSyntax or LocalFunctionStatementSyntax)
                return false;

            current = current.Parent;
        }

        return false;
    }

    private static bool IsInSwitchExpressionOnError(SyntaxNode node)
    {
        var current = node.Parent;
        while (current != null)
        {
            // Check if we're in a switch expression
            if (current is SwitchExpressionSyntax switchExpression)
            {
                // Check if the switch expression is on result.Error
                var switchExpressionText = switchExpression.GoverningExpression?.ToString() ?? "";
                if (switchExpressionText.Contains("Error"))
                {
                    return true;
                }
            }

            if (current is MethodDeclarationSyntax or LocalFunctionStatementSyntax)
                return false;

            current = current.Parent;
        }

        return false;
    }

    private static bool IsInTestFile(SyntaxNodeAnalysisContext context)
    {
        return context.IsTestProject();
    }
}
