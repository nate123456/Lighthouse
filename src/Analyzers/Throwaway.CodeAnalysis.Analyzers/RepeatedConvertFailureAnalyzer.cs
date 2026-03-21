using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class RepeatedConvertFailureAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0065";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Repeated ConvertFailure calls",
        "Method '{0}' contains {1} ConvertFailure calls. Consider using a shared error-mapping helper to reduce repetition.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Multiple ConvertFailure calls in the same method suggest a shared error-mapping helper could reduce repetition.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.MethodDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var method = (MethodDeclarationSyntax)context.Node;

        if (method.Body == null && method.ExpressionBody == null)
            return;

        var convertFailureCount = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Count(invocation =>
                invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Name.Identifier.ValueText == "ConvertFailure");

        if (convertFailureCount >= 3)
        {
            var methodName = method.Identifier.ValueText;
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                method.Identifier.GetLocation(),
                methodName,
                convertFailureCount));
        }
    }
}
