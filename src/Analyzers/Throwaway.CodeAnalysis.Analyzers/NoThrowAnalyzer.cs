using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class NoThrowAnalyzer : DiagnosticAnalyzer
{
    public const string ThrowStatementId = "THR007";
    public const string ThrowExpressionId = "THR008";

    public static readonly DiagnosticDescriptor ThrowStatementRule = new(
        ThrowStatementId,
        "Avoid throw statements in non-test projects",
        "Throw statement found in non-test project. Use Result pattern with explicit error handling instead.",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Throwaway follows the Result pattern philosophy where exceptions should not be thrown for business logic failures. Use Result<T> return types with explicit error handling instead of throwing exceptions.");

    public static readonly DiagnosticDescriptor ThrowExpressionRule = new(
        ThrowExpressionId,
        "Avoid throw expressions in non-test projects",
        "Throw expression found in non-test project. Use Result pattern with explicit error handling instead.",
        "Safety",
        DiagnosticSeverity.Warning,
        true,
        "Throwaway follows the Result pattern philosophy where exceptions should not be thrown for business logic failures. Use Result<T> return types with explicit error handling instead of throw expressions.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(ThrowStatementRule, ThrowExpressionRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeThrowStatement, SyntaxKind.ThrowStatement);
        context.RegisterSyntaxNodeAction(AnalyzeThrowExpression, SyntaxKind.ThrowExpression);
    }

    private static void AnalyzeThrowStatement(SyntaxNodeAnalysisContext context)
    {
        if (IsInTestProject(context))
            return;

        var throwStatement = (ThrowStatementSyntax)context.Node;

        // Allow rethrow statements (bare throw;) as they're typically for infrastructure
        if (throwStatement.Expression == null)
            return;

        // Allow certain framework exceptions that are unavoidable
        if (IsAllowedException(throwStatement.Expression, context.SemanticModel))
            return;

        var diagnostic = Diagnostic.Create(
            ThrowStatementRule,
            throwStatement.GetLocation());

        context.ReportDiagnostic(diagnostic);
    }

    private static void AnalyzeThrowExpression(SyntaxNodeAnalysisContext context)
    {
        if (IsInTestProject(context))
            return;

        var throwExpression = (ThrowExpressionSyntax)context.Node;

        // Allow certain framework exceptions that are unavoidable
        if (IsAllowedException(throwExpression.Expression, context.SemanticModel))
            return;

        var diagnostic = Diagnostic.Create(
            ThrowExpressionRule,
            throwExpression.GetLocation());

        context.ReportDiagnostic(diagnostic);
    }

    private static bool IsInTestProject(SyntaxNodeAnalysisContext context)
    {
        var assemblyName = context.Compilation.AssemblyName;

        // Check if this is a test project based on common naming patterns
        if (assemblyName != null && (
                assemblyName.Contains(".Tests") ||
                assemblyName.Contains(".Test") ||
                assemblyName.Contains(".Testing") ||
                assemblyName.EndsWith("Tests") ||
                assemblyName.EndsWith("Test") ||
                assemblyName == "TestAssembly")) // Used by analyzer test framework
            return true;

        // Also check for test-related references as backup detection
        var references = context.Compilation.ReferencedAssemblyNames;
        return references.Any(r =>
            r.Name?.Contains("xunit") == true ||
            r.Name?.Contains("nunit") == true ||
            r.Name?.Contains("mstest") == true ||
            r.Name?.Contains("Microsoft.TestPlatform") == true);
    }

    private static bool IsAllowedException(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        // Allow certain framework exceptions that are unavoidable in infrastructure code
        var allowedExceptions = new[]
        {
            "NotImplementedException", // For placeholder code
            "NotSupportedException", // For unsupported operations
            "ArgumentNullException", // For null validation in public APIs
            "ArgumentException", // For argument validation in public APIs
            "ArgumentOutOfRangeException", // For range validation in public APIs
            "InvalidOperationException", // For state validation in infrastructure
            "JsonException" // For JSON deserialization errors in System.Text.Json converters
        };

        if (expression is ObjectCreationExpressionSyntax objectCreation)
        {
            var typeInfo = semanticModel.GetTypeInfo(objectCreation.Type);
            var typeSymbol = typeInfo.Type;

            if (typeSymbol != null)
            {
                // Check the type name
                var typeName = typeSymbol.Name;
                if (allowedExceptions.Contains(typeName))
                    return true;

                // Also check the full name for more robust matching
                var fullName = typeSymbol.ToDisplayString();
                if (allowedExceptions.Any(allowed => fullName.EndsWith(allowed)))
                    return true;
            }
            else
            {
                // Fallback: try to match by syntax for types that can't be resolved
                var typeSyntax = objectCreation.Type.ToString();
                if (allowedExceptions.Any(allowed => typeSyntax == allowed))
                    return true;
            }
        }

        return false;
    }
}
