using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class UnhandledResultValueAnalyzer : DiagnosticAnalyzer
{
    public const string UnhandledResultInvocationId = "THR001";
    public const string UnhandledResultVariableId = "THR002";
    public const string UnhandledResultCreationId = "THR003";

    private static readonly DiagnosticDescriptor UnhandledResultInvocationRule = new(
        UnhandledResultInvocationId,
        "Result return value is not handled",
        "Method call returning Result<{0}> should be handled with Match(), Bind(), Map(), or another Result pipeline helper",
        "Usage",
        DiagnosticSeverity.Warning,
        true,
        "Route Result values through Match/Bind/Map/Tap (or return them directly) so failures propagate with their Error payload instead of being silently ignored.");

    private static readonly DiagnosticDescriptor UnhandledResultVariableRule = new(
        UnhandledResultVariableId,
        "Result variable is declared but never checked",
        "Result<{0}> variable '{1}' should be checked for IsSuccess/IsFailure or used with Match(), Bind(), Map()",
        "Usage",
        DiagnosticSeverity.Warning,
        true,
        "Result variables should be properly handled to ensure errors are not silently ignored. Check IsSuccess/IsFailure properties or use Result methods like Match(), Bind(), Map().");

    private static readonly DiagnosticDescriptor UnhandledResultCreationRule = new(
        UnhandledResultCreationId,
        "Result creation is not assigned or used",
        "Result<{0}> creation should be assigned to a variable or used directly",
        "Usage",
        DiagnosticSeverity.Warning,
        true,
        "Result creations should be assigned to variables or used immediately to prevent silent failures.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(UnhandledResultInvocationRule, UnhandledResultVariableRule, UnhandledResultCreationRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeInvocationExpression, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeVariableDeclaration, SyntaxKind.VariableDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeExpressionStatement, SyntaxKind.ExpressionStatement);
    }

    private static void AnalyzeInvocationExpression(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation);

        if (symbolInfo.Symbol is not IMethodSymbol method)
            return;

        // Check if method returns Result<T> or Result
        var returnType = method.ReturnType;
        if (!IsResultType(returnType))
            return;

        // Check if the result is being handled
        if (IsResultHandled(invocation))
            return;

        // Get the generic argument for Result<T>
        var typeArgument = GetResultTypeArgument(returnType);
        var typeArgumentName = typeArgument?.Name ?? "T";

        var diagnostic = Diagnostic.Create(
            UnhandledResultInvocationRule,
            invocation.GetLocation(),
            typeArgumentName);

        context.ReportDiagnostic(diagnostic);
    }

    private static void AnalyzeVariableDeclaration(SyntaxNodeAnalysisContext context)
    {
        var variableDeclaration = (VariableDeclarationSyntax)context.Node;
        var typeInfo = context.SemanticModel.GetTypeInfo(variableDeclaration.Type);

        if (!IsResultType(typeInfo.Type))
            return;

        foreach (var variable in variableDeclaration.Variables)
        {
            if (IsVariableHandled(variable, context.SemanticModel))
                continue;

            var typeArgument = GetResultTypeArgument(typeInfo.Type);
            var typeArgumentName = typeArgument?.Name ?? "T";

            var diagnostic = Diagnostic.Create(
                UnhandledResultVariableRule,
                variable.GetLocation(),
                typeArgumentName,
                variable.Identifier.ValueText);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeExpressionStatement(SyntaxNodeAnalysisContext context)
    {
        var expressionStatement = (ExpressionStatementSyntax)context.Node;

        // Check for Result creation expressions that are not assigned
        if (expressionStatement.Expression is InvocationExpressionSyntax invocation)
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var returnType = method.ReturnType;
                if (IsResultType(returnType))
                {
                    var typeArgument = GetResultTypeArgument(returnType);
                    var typeArgumentName = typeArgument?.Name ?? "T";

                    var diagnostic = Diagnostic.Create(
                        UnhandledResultCreationRule,
                        invocation.GetLocation(),
                        typeArgumentName);

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static ITypeSymbol? GetResultTypeArgument(ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol namedType && namedType.IsGenericType && namedType.TypeArguments.Length > 0) return namedType.TypeArguments[0];
        return null;
    }

    private static bool IsResultHandled(InvocationExpressionSyntax invocation)
    {
        for (SyntaxNode? current = invocation.Parent; current != null; current = current.Parent)
        {
            switch (current)
            {
                // Result used directly in flow-control/propagation constructs
                case ReturnStatementSyntax:
                case ArrowExpressionClauseSyntax:
                case IfStatementSyntax:
                case ConditionalExpressionSyntax:
                    return true;

                // Assignments/initializers delegate responsibility to variable analysis
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax }:
                case VariableDeclaratorSyntax:
                case AssignmentExpressionSyntax:
                    return true;

                // Method arguments, awaits, or property/method access mean the result is being consumed
                case ArgumentSyntax:
                case AwaitExpressionSyntax:
                    return true;
                case MemberAccessExpressionSyntax memberAccess when
                    IsResultMethodOrProperty(memberAccess.Name.Identifier.ValueText):
                    return true;

                // Skip transparent wrappers until we reach a meaningful parent
                case ParenthesizedExpressionSyntax:
                case CastExpressionSyntax:
                case CheckedExpressionSyntax:
                case SwitchExpressionArmSyntax:
                case SwitchExpressionSyntax:
                    continue;
            }

            if (current is StatementSyntax)
                break;
        }

        return false;
    }

    private static bool IsVariableHandled(VariableDeclaratorSyntax variable, SemanticModel semanticModel)
    {
        // Find all references to this variable in the containing method/block
        var containingMethod = variable.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (containingMethod == null)
            return true; // Conservative approach - assume handled if we can't determine scope

        var variableName = variable.Identifier.ValueText;
        var memberAccesses = containingMethod.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Where(ma => ma.Expression is IdentifierNameSyntax identifier &&
                         identifier.Identifier.ValueText == variableName);

        foreach (var memberAccess in memberAccesses)
        {
            var memberName = memberAccess.Name.Identifier.ValueText;
            if (IsResultMethodOrProperty(memberName))
                return true;
        }

        // Check for conditional usage of the variable
        var conditionals = containingMethod.DescendantNodes()
            .OfType<IfStatementSyntax>()
            .Where(ifStmt => ContainsIdentifier(ifStmt.Condition, variableName));

        if (conditionals.Any())
            return true;

        // Check for usage in method calls
        var invocations = containingMethod.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(inv => ContainsIdentifier(inv, variableName));

        return invocations.Any();
    }

    private static bool IsResultMethodOrProperty(string memberName) => memberName is "IsSuccess" or "IsFailure" or "Error" or "Value" or
        "Match" or "MatchAsync" or "Bind" or "BindAsync" or "Map" or "MapAsync" or
        "Tap" or "TapAsync" or "Ensure" or "EnsureAsync" or
        "GetValueOrDefault" or "TryGetValue" or "GetErrorOrDefault" or "TryGetError";

    private static bool ContainsIdentifier(SyntaxNode node, string identifierName) => node.DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(identifier => identifier.Identifier.ValueText == identifierName);
}
