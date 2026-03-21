using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultTapPatternAnalyzer : DiagnosticAnalyzer
{
    public const string SideEffectInResultChainId = "THR0027";

    public static readonly DiagnosticDescriptor SideEffectInResultChainRule = new(
        SideEffectInResultChainId,
        "Consider using Tap() for side effects in Result handling",
        "Side effect operation '{0}' should use Tap() to maintain functional purity in Result chain",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Side effects like logging, event publishing, metrics collection, or debugging should be isolated using Tap() or TapAsync() to maintain clean separation of concerns in Result processing chains.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SideEffectInResultChainRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;
        if (method.Body == null) return;

        var resultVariables = FindResultVariables(context, method.Body);

        var statements = method.Body.Statements;
        for (var i = 0; i < statements.Count; i++)
        {
            var statement = statements[i];
            AnalyzeStatementForSideEffects(context, statement, resultVariables, i, statements);
        }
    }

    private static void AnalyzeStatementForSideEffects(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        ImmutableArray<string> resultVariables,
        int statementIndex,
        SyntaxList<StatementSyntax> allStatements)
    {
        // Look for side effect patterns between Result operations
        if (IsSideEffectStatement(context, statement))
        {
            var sideEffectType = GetSideEffectType(context, statement);
            if (sideEffectType != null)
            {
                // Check if this side effect is sandwiched between Result operations
                var hasResultOperationBefore = HasResultOperationBefore(context, allStatements, statementIndex, resultVariables);
                var hasResultOperationAfter = HasResultOperationAfter(context, allStatements, statementIndex, resultVariables);

                if (hasResultOperationBefore && hasResultOperationAfter)
                {
                    var diagnostic = Diagnostic.Create(
                        SideEffectInResultChainRule,
                        statement.GetLocation(),
                        sideEffectType);

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }

        // Analyze for side effects in Result method chains (but not in Tap methods)
        AnalyzeResultMethodChains(context, statement);
    }

    private static void AnalyzeResultMethodChains(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();

        foreach (var invocation in invocations)
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation);
            var method = symbolInfo.Symbol as IMethodSymbol ?? symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
            if (method == null) continue;

            var receiverType = method.ReceiverType;
            if (receiverType == null && method.ReducedFrom != null && method.ReducedFrom.Parameters.Length > 0)
            {
                receiverType = method.ReducedFrom.Parameters[0].Type;
            }

            if (receiverType == null && invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                receiverType = context.SemanticModel.GetTypeInfo(memberAccess.Expression).Type;
            }
            if (!IsResultType(receiverType)) continue;

            // Skip if this is a Tap method - those are allowed to have side effects
            if (IsTapMethod(method.Name)) continue;

            // Check for side effects in lambda arguments
            var arguments = invocation.ArgumentList?.Arguments;
            if (arguments == null) continue;

            foreach (var argument in arguments)
                if (argument.Expression is LambdaExpressionSyntax lambda)
                    if (ContainsSideEffects(context, lambda))
                    {
                        var sideEffectType = GetSideEffectTypeFromLambda(context, lambda);
                        if (sideEffectType != null)
                        {
                            var sideEffectLocation = GetSideEffectLocation(lambda);
                            var diagnostic = Diagnostic.Create(
                                SideEffectInResultChainRule,
                                sideEffectLocation,
                                sideEffectType);

                            context.ReportDiagnostic(diagnostic);
                        }
                    }
        }
    }

    private static ImmutableArray<string> FindResultVariables(SyntaxNodeAnalysisContext context, BlockSyntax block)
    {
        var resultVariables = ImmutableArray.CreateBuilder<string>();

        // Find explicit Result type declarations
        var variableDeclarations = block.DescendantNodes().OfType<VariableDeclarationSyntax>();
        foreach (var declaration in variableDeclarations)
        {
            var typeInfo = context.SemanticModel.GetTypeInfo(declaration.Type);
            if (IsResultType(typeInfo.Type))
                foreach (var variable in declaration.Variables)
                    resultVariables.Add(variable.Identifier.ValueText);
        }

        // Find implicit var declarations that assign Result types
        var variableDeclarators = block.DescendantNodes().OfType<VariableDeclaratorSyntax>();
        foreach (var declarator in variableDeclarators)
            if (declarator.Initializer?.Value != null)
            {
                var typeInfo = context.SemanticModel.GetTypeInfo(declarator.Initializer.Value);
                if (IsResultType(typeInfo.Type))
                    resultVariables.Add(declarator.Identifier.ValueText);
            }

        return resultVariables.ToImmutable();
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static bool IsSideEffectStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement) =>
        IsLoggingStatement(context, statement) ||
        IsEventPublishingStatement(context, statement) ||
        IsMetricsStatement(context, statement) ||
        IsDebuggingStatement(context, statement) ||
        IsNotificationStatement(context, statement) ||
        IsAuditStatement(context, statement) ||
        IsProgressTrackingStatement(context, statement) ||
        IsResourceTrackingStatement(context, statement) ||
        IsCachingStatement(context, statement);

    private static bool IsLoggingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var typeName = method.ContainingType.ToString();
                var methodName = method.Name;

                return (typeName.Contains("ILogger") || typeName.Contains("Logger")) &&
                       (methodName.StartsWith("Log") || methodName == "Debug" || methodName == "Info" ||
                        methodName == "Warn" || methodName == "Error" || methodName == "Trace");
            }

            return false;
        });
    }

    private static bool IsEventPublishingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("Publish") || methodName.Contains("Emit") ||
                       methodName.Contains("Send") || methodName.Contains("Raise") ||
                       typeName.Contains("EventBus") || typeName.Contains("Mediator") ||
                       typeName.Contains("Publisher");
            }

            return false;
        });
    }

    private static bool IsMetricsStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("Increment") || methodName.Contains("Counter") ||
                       methodName.Contains("Gauge") || methodName.Contains("Histogram") ||
                       methodName.Contains("Timer") || methodName.Contains("Meter") ||
                       methodName == "Add" ||
                       typeName.Contains("Metrics") || typeName.Contains("Telemetry") ||
                       typeName.Contains("Counter") || typeName.Contains("Gauge") ||
                       typeName.Contains("Histogram") || typeName.Contains("Timer");
            }

            return false;
        });
    }

    private static bool IsDebuggingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return (typeName.Contains("Debug") || typeName.Contains("Trace") ||
                        typeName.Contains("Console")) &&
                       (methodName.Contains("Write") || methodName.Contains("Print"));
            }

            return false;
        });
    }

    private static bool IsNotificationStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("Notify") || methodName.Contains("Alert") ||
                       typeName.Contains("Notification") || typeName.Contains("Alert");
            }

            return false;
        });
    }

    private static bool IsAuditStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("Audit") || methodName.Contains("RecordAudit") ||
                       typeName.Contains("Audit");
            }

            return false;
        });
    }

    private static bool IsProgressTrackingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("Progress") || methodName.Contains("UpdateProgress") ||
                       methodName.Contains("SetProgress") || typeName.Contains("Progress") ||
                       typeName.Contains("ProgressTracker");
            }

            return false;
        });
    }

    private static bool IsResourceTrackingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var invocations = statement.DescendantNodes().OfType<InvocationExpressionSyntax>();
        return invocations.Any(inv =>
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var methodName = method.Name;
                var typeName = method.ContainingType.ToString();

                return methodName.Contains("TrackConnection") || methodName.Contains("TrackResource") ||
                       methodName.Contains("MonitorConnection") || typeName.Contains("ConnectionMonitor") ||
                       typeName.Contains("ResourceTracker") || typeName.Contains("Monitor");
            }

            return false;
        });
    }

    private static bool IsCachingStatement(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        var assignments = statement.DescendantNodes().OfType<AssignmentExpressionSyntax>();
        return assignments.Any(assignment =>
        {
            if (assignment.Left is ElementAccessExpressionSyntax elementAccess)
            {
                var typeInfo = context.SemanticModel.GetTypeInfo(elementAccess.Expression);
                var typeName = typeInfo.Type?.ToString();
                return typeName != null && (typeName.Contains("Dictionary") ||
                                            typeName.Contains("Cache") ||
                                            typeName.Contains("Lookup"));
            }

            return false;
        });
    }

    private static string? GetSideEffectType(SyntaxNodeAnalysisContext context, StatementSyntax statement)
    {
        if (IsLoggingStatement(context, statement)) return "logging";
        if (IsEventPublishingStatement(context, statement)) return "event publishing";
        if (IsMetricsStatement(context, statement)) return "metrics collection";
        if (IsDebuggingStatement(context, statement)) return "debugging/tracing";
        if (IsNotificationStatement(context, statement)) return "notification";
        if (IsAuditStatement(context, statement)) return "audit trail";
        if (IsProgressTrackingStatement(context, statement)) return "progress tracking";
        if (IsResourceTrackingStatement(context, statement)) return "resource tracking";
        if (IsCachingStatement(context, statement)) return "caching/memoization";
        return null;
    }

    private static bool HasResultOperationBefore(
        SyntaxNodeAnalysisContext context,
        SyntaxList<StatementSyntax> statements,
        int currentIndex,
        ImmutableArray<string> resultVariables)
    {
        for (var i = currentIndex - 1; i >= 0; i--)
            if (IsResultOperation(context, statements[i], resultVariables))
                return true;
        return false;
    }

    private static bool HasResultOperationAfter(
        SyntaxNodeAnalysisContext context,
        SyntaxList<StatementSyntax> statements,
        int currentIndex,
        ImmutableArray<string> resultVariables)
    {
        for (var i = currentIndex + 1; i < statements.Count; i++)
            if (IsResultOperation(context, statements[i], resultVariables))
                return true;
        return false;
    }

    private static bool IsResultOperation(
        SyntaxNodeAnalysisContext context,
        StatementSyntax statement,
        ImmutableArray<string> resultVariables)
    {
        switch (statement)
        {
            case LocalDeclarationStatementSyntax localDeclaration:
                {
                    foreach (var variable in localDeclaration.Declaration.Variables)
                        if (variable.Initializer?.Value is { } value && IsResultExpression(context, value))
                            return true;
                    break;
                }
            case ExpressionStatementSyntax expressionStatement when IsResultExpression(context, expressionStatement.Expression):
                return true;
            case ReturnStatementSyntax returnStatement when returnStatement.Expression is { } expression:
                if (expression is IdentifierNameSyntax)
                    break;
                if (IsResultExpression(context, expression))
                    return true;
                break;
        }

        // Check for Result method calls on known variables (excluding Tap methods)
        var memberAccesses = statement.DescendantNodes().OfType<MemberAccessExpressionSyntax>();
        foreach (var memberAccess in memberAccesses)
            if (memberAccess.Expression is IdentifierNameSyntax identifier &&
                resultVariables.Contains(identifier.Identifier.ValueText))
            {
                var memberName = memberAccess.Name.Identifier.ValueText;
                if (IsResultMethod(memberName) && !IsTapMethod(memberName))
                    return true;
            }

        // Check for Result assignment (but be more specific)
        var assignments = statement.DescendantNodes().OfType<AssignmentExpressionSyntax>();
        foreach (var assignment in assignments)
            if (assignment.Left is IdentifierNameSyntax leftIdentifier &&
                resultVariables.Contains(leftIdentifier.Identifier.ValueText))
            {
                var typeInfo = context.SemanticModel.GetTypeInfo(assignment.Right);
                if (IsResultType(typeInfo.Type))
                    return true;
            }

        return false;
    }

    private static bool IsResultMethod(string methodName) => methodName is "Bind" or "BindAsync" or "Map" or "MapAsync" or
        "Match" or "MatchAsync" or "Ensure" or "EnsureAsync" or
        "Tap" or "TapAsync" or "TapResult" or "TapResultAsync";

    private static bool IsTapMethod(string methodName) => methodName is "Tap" or "TapAsync" or "TapResult" or "TapResultAsync";

    private static bool IsResultExpression(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        if (IsTapInvocation(context, expression)) return false;

        var typeInfo = context.SemanticModel.GetTypeInfo(expression);
        return IsResultType(typeInfo.Type);
    }

    private static bool IsTapInvocation(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        if (expression is InvocationExpressionSyntax invocation)
        {
            var symbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            var name = symbol?.Name ?? (invocation.Expression as SimpleNameSyntax)?.Identifier.ValueText;
            if (name != null && IsTapMethod(name))
                return true;
        }

        return false;
    }

    private static bool ContainsSideEffects(SyntaxNodeAnalysisContext context, LambdaExpressionSyntax lambda)
    {
        if (lambda.Body is BlockSyntax block) return block.Statements.Any(stmt => IsSideEffectStatement(context, stmt));

        if (lambda.Body is ExpressionSyntax expr) return ContainsSideEffectExpression(context, expr);

        return false;
    }

    private static bool ContainsSideEffectExpression(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        var invocations = expression.DescendantNodes().OfType<InvocationExpressionSyntax>();
        foreach (var inv in invocations)
        {
            var symbolInfo = context.SemanticModel.GetSymbolInfo(inv);
            if (symbolInfo.Symbol is IMethodSymbol method)
            {
                var typeName = method.ContainingType.ToString();
                var methodName = method.Name;

                if (typeName.Contains("Logger") || typeName.Contains("Console") ||
                    typeName.Contains("Debug") || typeName.Contains("Trace") ||
                    methodName.Contains("Log") || methodName.Contains("Print") ||
                    methodName.Contains("Write"))
                    return true;
            }
        }

        return false;
    }

    private static string? GetSideEffectTypeFromLambda(SyntaxNodeAnalysisContext context, LambdaExpressionSyntax lambda)
    {
        if (lambda.Body is BlockSyntax block)
            foreach (var statement in block.Statements)
            {
                var sideEffectType = GetSideEffectType(context, statement);
                if (sideEffectType != null) return sideEffectType;
            }
        else if (lambda.Body is ExpressionSyntax expr)
            if (ContainsSideEffectExpression(context, expr))
                return "inline side effect";

        return null;
    }

    private static Location GetSideEffectLocation(LambdaExpressionSyntax lambda)
    {
        if (lambda.Body is BlockSyntax block)
        {
            var firstStatement = block.Statements.FirstOrDefault();
            return firstStatement?.GetLocation() ?? lambda.GetLocation();
        }

        return lambda.Body?.GetLocation() ?? lambda.GetLocation();
    }
}
