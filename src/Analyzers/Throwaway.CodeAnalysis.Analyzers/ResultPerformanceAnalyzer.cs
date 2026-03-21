using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultPerformanceAnalyzer : DiagnosticAnalyzer
{
    public const string UnnecessaryBoxingId = "THR010";
    public const string InefficientChainingId = "THR011";
    public const string LargeStructInResultId = "THR013";
    public const string RepeatedResultCreationId = "THR014";

    private static readonly DiagnosticDescriptor UnnecessaryBoxingRule = new(
        UnnecessaryBoxingId,
        "Unnecessary Result boxing detected",
        "Avoid boxing value types in Result<T> and consider using Result<{0}> directly instead of Result<object>",
        "Performance",
        DiagnosticSeverity.Warning,
        true,
        "Boxing value types in Result<object> creates unnecessary heap allocations. " +
        "Use the specific typed Result<T> for better performance and type safety.");

    private static readonly DiagnosticDescriptor InefficientChainingRule = new(
        InefficientChainingId,
        "Inefficient Result chaining with excessive intermediate allocations",
        "Result chain has {0} operations creating excessive intermediate allocations and you should consider combining operations or using more efficient patterns",
        "Performance",
        DiagnosticSeverity.Warning,
        true,
        "Long Result chains with many intermediate allocations can impact performance. " +
        "Consider batching operations, using SelectMany for multiple binds, or optimizing the chain structure.");


    private static readonly DiagnosticDescriptor LargeStructInResultRule = new(
        LargeStructInResultId,
        "Large struct in Result<T> may cause performance issues",
        "Struct '{0}' ({1} bytes) in Result<T> may cause excessive copying and you should consider using a reference type or smaller data structure",
        "Performance",
        DiagnosticSeverity.Warning,
        true,
        "Large value types in Result<T> are copied on every Result operation. " +
        "Consider using reference types for large data structures or optimize the struct size.");

    private static readonly DiagnosticDescriptor RepeatedResultCreationRule = new(
        RepeatedResultCreationId,
        "Repeated Result creation in loop may cause allocation waste",
        "Result creation inside loop detected; consider pre-computing or caching Results when possible",
        "Performance",
        DiagnosticSeverity.Warning,
        true,
        "Creating Result objects repeatedly in loops can cause excessive allocations. " +
        "Consider pre-computing Results, using caching, or restructuring the algorithm to reduce allocations.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            UnnecessaryBoxingRule,
            InefficientChainingRule,
            LargeStructInResultRule,
            RepeatedResultCreationRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeVariableDeclaration, SyntaxKind.VariableDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeForStatement, SyntaxKind.ForStatement);
        context.RegisterSyntaxNodeAction(AnalyzeForEachStatement, SyntaxKind.ForEachStatement);
        context.RegisterSyntaxNodeAction(AnalyzeWhileStatement, SyntaxKind.WhileStatement);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        AnalyzeUnnecessaryBoxing(context, invocation);
        AnalyzeInefficientChaining(context, invocation);
    }


    private static void AnalyzeVariableDeclaration(SyntaxNodeAnalysisContext context)
    {
        var declaration = (VariableDeclarationSyntax)context.Node;
        AnalyzeLargeStructInResult(context, declaration);
    }

    private static void AnalyzeForStatement(SyntaxNodeAnalysisContext context)
    {
        var forStatement = (ForStatementSyntax)context.Node;
        AnalyzeRepeatedResultCreation(context, forStatement.Statement);
    }

    private static void AnalyzeForEachStatement(SyntaxNodeAnalysisContext context)
    {
        var forEachStatement = (ForEachStatementSyntax)context.Node;
        AnalyzeRepeatedResultCreation(context, forEachStatement.Statement);
    }

    private static void AnalyzeWhileStatement(SyntaxNodeAnalysisContext context)
    {
        var whileStatement = (WhileStatementSyntax)context.Node;
        AnalyzeRepeatedResultCreation(context, whileStatement.Statement);
    }

    private static void AnalyzeUnnecessaryBoxing(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation);
        if (symbolInfo.Symbol is not IMethodSymbol method) return;

        // Check for Result<object>.Success(valueTypeValue)
        if (IsResultSuccessMethod(method) && method.ReturnType is INamedTypeSymbol returnType)
        {
            var typeArg = returnType.TypeArguments.FirstOrDefault();
            if (typeArg?.SpecialType == SpecialType.System_Object && invocation.ArgumentList.Arguments.Count > 0)
            {
                var argumentType = context.SemanticModel.GetTypeInfo(invocation.ArgumentList.Arguments[0].Expression).Type;
                if (argumentType?.IsValueType == true && argumentType.SpecialType != SpecialType.System_Object)
                {
                    var diagnostic = Diagnostic.Create(
                        UnnecessaryBoxingRule,
                        invocation.GetLocation(),
                        argumentType.Name);

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private static void AnalyzeInefficientChaining(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        // Look for long Result chains
        var chainCount = CountResultChainOperations(invocation, context.SemanticModel);

        if (chainCount >= 5) // Threshold for "many" operations
        {
            var diagnostic = Diagnostic.Create(
                InefficientChainingRule,
                invocation.GetLocation(),
                chainCount);

            context.ReportDiagnostic(diagnostic);
        }
    }


    private static void AnalyzeLargeStructInResult(SyntaxNodeAnalysisContext context, VariableDeclarationSyntax declaration)
    {
        var typeInfo = context.SemanticModel.GetTypeInfo(declaration.Type);
        if (typeInfo.Type is INamedTypeSymbol namedType && IsResultType(namedType))
        {
            var typeArg = namedType.TypeArguments.FirstOrDefault();
            if (typeArg?.IsValueType == true && typeArg.TypeKind == TypeKind.Struct)
            {
                var sizeEstimate = EstimateStructSize(typeArg);
                if (sizeEstimate > 64) // Threshold for "large" structs
                {
                    var diagnostic = Diagnostic.Create(
                        LargeStructInResultRule,
                        declaration.GetLocation(),
                        typeArg.Name,
                        sizeEstimate);

                    context.ReportDiagnostic(diagnostic);
                }
            }
        }
    }

    private static void AnalyzeRepeatedResultCreation(SyntaxNodeAnalysisContext context, StatementSyntax? loopBody)
    {
        if (loopBody == null) return;

        var resultCreations = loopBody.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(inv => IsResultCreationMethod(inv, context.SemanticModel))
            .ToList();

        if (resultCreations.Count > 0)
            foreach (var creation in resultCreations)
            {
                var diagnostic = Diagnostic.Create(
                    RepeatedResultCreationRule,
                    creation.GetLocation());

                context.ReportDiagnostic(diagnostic);
            }
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static bool IsResultSuccessMethod(IMethodSymbol method) => method.Name == "Success" &&
                                                                       method.ContainingType.ToString().StartsWith("Throwaway.Core.Result");


    private static bool IsResultCreationMethod(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        var symbolInfo = semanticModel.GetSymbolInfo(invocation);
        if (symbolInfo.Symbol is IMethodSymbol method)
            return IsResultSuccessMethod(method) ||
                   (method.Name == "Failure" && method.ContainingType.ToString().StartsWith("Throwaway.Core.Result"));
        return false;
    }

    private static int CountResultChainOperations(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        var count = 0;
        var current = invocation;

        while (current != null)
        {
            var symbolInfo = semanticModel.GetSymbolInfo(current);
            if (symbolInfo.Symbol is IMethodSymbol method && IsResultChainMethod(method)) count++;

            // Move to the next method in the chain
            if (current.Expression is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Expression is InvocationExpressionSyntax nextInvocation) current = nextInvocation;
            else break;
        }

        return count;
    }

    private static bool IsResultChainMethod(IMethodSymbol method)
    {
        var chainMethods = new[] { "Bind", "Map", "Tap", "Ensure", "Match", "BindAsync", "MapAsync", "TapAsync" };
        return chainMethods.Contains(method.Name) &&
               method.ContainingType.ToString().StartsWith("Throwaway.Core.Result");
    }

    private static int EstimateStructSize(ITypeSymbol structType)
    {
        // Simple heuristic for struct size estimation
        var members = structType.GetMembers().OfType<IFieldSymbol>().ToList();
        var size = 0;

        foreach (var field in members) size += GetTypeSize(field.Type);

        return size == 0 ? 32 : size; // Default estimate if we can't determine
    }

    private static int GetTypeSize(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_Boolean => 1,
        SpecialType.System_Byte => 1,
        SpecialType.System_SByte => 1,
        SpecialType.System_Int16 => 2,
        SpecialType.System_UInt16 => 2,
        SpecialType.System_Int32 => 4,
        SpecialType.System_UInt32 => 4,
        SpecialType.System_Int64 => 8,
        SpecialType.System_UInt64 => 8,
        SpecialType.System_Single => 4,
        SpecialType.System_Double => 8,
        SpecialType.System_Decimal => 16,
        SpecialType.System_DateTime => 8,
        SpecialType.System_String => 8, // Reference type
        _ => type.IsValueType ? 32 : 8 // Default estimates
    };
}
