using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class PreferTrySelectOverLoopAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "THR0069";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Prefer TrySelect over manual foreach+Result loop",
        "foreach loop with Result checking pattern detected. Use .TrySelect() instead of manual loop with error checking.",
        "Functional",
        DiagnosticSeverity.Info,
        true,
        "Manual foreach loops that create a Result, check for failure, and add to a list can be replaced with .TrySelect() for concise, functional iteration.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.ForEachStatement);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject()) return;

        var forEach = (ForEachStatementSyntax)context.Node;

        // Body must be a block with exactly 3 statements
        if (forEach.Statement is not BlockSyntax block)
            return;

        if (block.Statements.Count != 3)
            return;

        var stmt1 = block.Statements[0];
        var stmt2 = block.Statements[1];
        var stmt3 = block.Statements[2];

        // Statement 1: variable declaration that creates a Result
        if (!IsResultVariableDeclaration(stmt1, context.SemanticModel, out var resultVariableName))
            return;

        // Statement 2: if (result.IsFailure) return ...
        if (!IsFailureGuardReturn(stmt2, resultVariableName, context.SemanticModel))
            return;

        // Statement 3: collection.Add(result.Value) or similar
        if (!IsCollectionAddOfResultValue(stmt3, resultVariableName))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, forEach.ForEachKeyword.GetLocation()));
    }

    private static bool IsResultVariableDeclaration(StatementSyntax statement, SemanticModel semanticModel, out string? variableName)
    {
        variableName = null;

        if (statement is not LocalDeclarationStatementSyntax localDecl)
            return false;

        if (localDecl.Declaration.Variables.Count != 1)
            return false;

        var variable = localDecl.Declaration.Variables[0];
        if (variable.Initializer?.Value == null)
            return false;

        // Check if the initializer returns a Result type
        var typeInfo = semanticModel.GetTypeInfo(variable.Initializer.Value);
        if (!ResultTypeFacts.IsResult(typeInfo.Type))
            return false;

        variableName = variable.Identifier.ValueText;
        return true;
    }

    private static bool IsFailureGuardReturn(StatementSyntax statement, string? resultVariableName, SemanticModel semanticModel)
    {
        if (statement is not IfStatementSyntax ifStatement)
            return false;

        // No else clause
        if (ifStatement.Else != null)
            return false;

        // Condition: result.IsFailure
        if (ifStatement.Condition is not MemberAccessExpressionSyntax memberAccess)
            return false;

        if (memberAccess.Name.Identifier.ValueText != "IsFailure")
            return false;

        // Check the receiver is the result variable
        if (resultVariableName != null &&
            memberAccess.Expression is IdentifierNameSyntax identifier &&
            identifier.Identifier.ValueText != resultVariableName)
            return false;

        // Verify it's a Result type
        var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
        if (!ResultTypeFacts.IsResult(typeInfo.Type))
            return false;

        // Body must be a single return statement
        if (ifStatement.Statement is ReturnStatementSyntax)
            return true;

        if (ifStatement.Statement is BlockSyntax block &&
            block.Statements.Count == 1 &&
            block.Statements[0] is ReturnStatementSyntax)
            return true;

        return false;
    }

    private static bool IsCollectionAddOfResultValue(StatementSyntax statement, string? resultVariableName)
    {
        if (statement is not ExpressionStatementSyntax expressionStatement)
            return false;

        if (expressionStatement.Expression is not InvocationExpressionSyntax invocation)
            return false;

        // Check for collection.Add(...) pattern
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return false;

        if (memberAccess.Name.Identifier.ValueText != "Add")
            return false;

        // Check the argument references result.Value
        if (invocation.ArgumentList.Arguments.Count != 1)
            return false;

        var argument = invocation.ArgumentList.Arguments[0].Expression;

        // Check for result.Value
        if (argument is MemberAccessExpressionSyntax valueAccess &&
            valueAccess.Name.Identifier.ValueText == "Value" &&
            resultVariableName != null &&
            valueAccess.Expression is IdentifierNameSyntax valueIdentifier &&
            valueIdentifier.Identifier.ValueText == resultVariableName)
            return true;

        return false;
    }
}
