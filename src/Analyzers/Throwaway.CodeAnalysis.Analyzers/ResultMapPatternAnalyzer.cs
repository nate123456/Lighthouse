using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultMapPatternAnalyzer : DiagnosticAnalyzer
{
    public const string ManualTransformationId = "THR0049";

    public static readonly DiagnosticDescriptor ManualTransformationRule = new(
        ManualTransformationId,
        "Consider using Result.Map() for value transformations",
        "Manual Result transformation can be simplified using Map() method: {0}",
        "Usage",
        DiagnosticSeverity.Info,
        true,
        "Result value transformations that don't fail should use Map() for cleaner functional composition. " +
        "Use Map() for pure transformations (value -> value), and Bind() for operations that can fail (value -> Result<T>).");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(ManualTransformationRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeConditionalExpression, SyntaxKind.ConditionalExpression);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;

        // Look for pattern: if (result.IsSuccess) { return Result.Success(Transform(result.Value)); }
        if (!IsResultSuccessCheck(ifStatement.Condition, context.SemanticModel, out var resultIdentifier))
            return;

        // Check if the if body contains a return statement with Result.Success(transformation)
        var transformation = ExtractTransformationFromIfBody(ifStatement.Statement, resultIdentifier, context.SemanticModel);
        if (transformation != null)
        {
            var suggestion = GenerateMapSuggestion(resultIdentifier, transformation);
            var diagnostic = Diagnostic.Create(
                ManualTransformationRule,
                ifStatement.GetLocation(),
                suggestion);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeConditionalExpression(SyntaxNodeAnalysisContext context)
    {
        var conditional = (ConditionalExpressionSyntax)context.Node;

        // Look for pattern: result.IsSuccess ? Result.Success(Transform(result.Value)) : Result.Failure(result.Error)
        if (!IsResultSuccessCheck(conditional.Condition, context.SemanticModel, out var resultIdentifier))
            return;

        var whenTrueTransformation = ExtractTransformationFromExpression(conditional.WhenTrue, resultIdentifier, context.SemanticModel);
        var whenFalseFailure = ExtractFailureFromExpression(conditional.WhenFalse, resultIdentifier, context.SemanticModel);

        if (whenTrueTransformation != null && whenFalseFailure)
        {
            var suggestion = GenerateMapSuggestion(resultIdentifier, whenTrueTransformation);
            var diagnostic = Diagnostic.Create(
                ManualTransformationRule,
                conditional.GetLocation(),
                suggestion);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsResultSuccessCheck(ExpressionSyntax condition, SemanticModel semanticModel, out string resultIdentifier)
    {
        resultIdentifier = string.Empty;

        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess" &&
            memberAccess.Expression is IdentifierNameSyntax identifier)
        {
            var typeInfo = semanticModel.GetTypeInfo(identifier);
            if (IsResultType(typeInfo.Type))
            {
                resultIdentifier = identifier.Identifier.ValueText;
                return true;
            }
        }

        return false;
    }

    private static string? ExtractTransformationFromIfBody(StatementSyntax statement, string resultIdentifier, SemanticModel semanticModel)
    {
        // Handle both single statement and block statement
        var statements = statement is BlockSyntax block
            ? block.Statements
            : SyntaxFactory.SingletonList(statement);

        foreach (var stmt in statements)
            if (stmt is ReturnStatementSyntax returnStmt && returnStmt.Expression != null)
                return ExtractTransformationFromExpression(returnStmt.Expression, resultIdentifier, semanticModel);

        return null;
    }

    private static string? ExtractTransformationFromExpression(ExpressionSyntax expression, string resultIdentifier, SemanticModel semanticModel)
    {
        // Look for Result.Success(transformation) or Result<T>.Success(transformation)
        if (expression is InvocationExpressionSyntax invocation)
        {
            var memberAccess = invocation.Expression as MemberAccessExpressionSyntax;
            if (memberAccess?.Name.Identifier.ValueText == "Success" &&
                invocation.ArgumentList.Arguments.Count == 1)
            {
                var argument = invocation.ArgumentList.Arguments[0].Expression;

                // Check if this is a Result.Success call
                if (IsResultSuccessCall(memberAccess, semanticModel)) return ExtractTransformationLogic(argument, resultIdentifier);
            }
        }

        return null;
    }

    private static bool ExtractFailureFromExpression(ExpressionSyntax expression, string resultIdentifier, SemanticModel semanticModel)
    {
        // Look for Result.Failure(result.Error) or Result<T>.Failure(result.Error)
        if (expression is InvocationExpressionSyntax invocation)
        {
            var memberAccess = invocation.Expression as MemberAccessExpressionSyntax;
            if (memberAccess?.Name.Identifier.ValueText == "Failure" &&
                invocation.ArgumentList.Arguments.Count == 1)
            {
                var argument = invocation.ArgumentList.Arguments[0].Expression;

                // Check if argument is result.Error
                if (argument is MemberAccessExpressionSyntax errorAccess &&
                    errorAccess.Name.Identifier.ValueText == "Error" &&
                    errorAccess.Expression is IdentifierNameSyntax identifier &&
                    identifier.Identifier.ValueText == resultIdentifier) return IsResultFailureCall(memberAccess, semanticModel);
            }
        }

        return false;
    }

    private static bool IsResultSuccessCall(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        var symbolInfo = semanticModel.GetSymbolInfo(memberAccess);
        if (symbolInfo.Symbol is IMethodSymbol method)
        {
            var containingType = method.ContainingType;
            return IsResultType(containingType);
        }

        return false;
    }

    private static bool IsResultFailureCall(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        var symbolInfo = semanticModel.GetSymbolInfo(memberAccess);
        if (symbolInfo.Symbol is IMethodSymbol method)
        {
            var containingType = method.ContainingType;
            return IsResultType(containingType);
        }

        return false;
    }

    private static string? ExtractTransformationLogic(ExpressionSyntax expression, string resultIdentifier)
    {
        // Simple case: direct property/method call on result.Value
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Expression is MemberAccessExpressionSyntax valueAccess &&
            valueAccess.Name.Identifier.ValueText == "Value" &&
            valueAccess.Expression is IdentifierNameSyntax identifier &&
            identifier.Identifier.ValueText == resultIdentifier) return memberAccess.Name.Identifier.ValueText;

        // Method call with result.Value as argument
        if (expression is InvocationExpressionSyntax invocation)
        {
            var containsResultValue = invocation.DescendantNodes()
                .OfType<MemberAccessExpressionSyntax>()
                .Any(ma => ma.Name.Identifier.ValueText == "Value" &&
                           ma.Expression is IdentifierNameSyntax id &&
                           id.Identifier.ValueText == resultIdentifier);

            if (containsResultValue)
            {
                // Extract method name for suggestion
                if (invocation.Expression is IdentifierNameSyntax methodName) return methodName.Identifier.ValueText + "(...)";

                if (invocation.Expression is MemberAccessExpressionSyntax methodAccess) return methodAccess.Name.Identifier.ValueText + "(...)";
                return "transformation";
            }
        }

        // Constructor call
        if (expression is ObjectCreationExpressionSyntax objectCreation)
        {
            var containsResultValue = objectCreation.DescendantNodes()
                .OfType<MemberAccessExpressionSyntax>()
                .Any(ma => ma.Name.Identifier.ValueText == "Value" &&
                           ma.Expression is IdentifierNameSyntax id &&
                           id.Identifier.ValueText == resultIdentifier);

            if (containsResultValue)
            {
                var typeName = objectCreation.Type?.ToString() ?? "object";
                return $"new {typeName}(...)";
            }
        }

        // Binary operations, property access, etc.
        var hasResultValue = expression.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Any(ma => ma.Name.Identifier.ValueText == "Value" &&
                       ma.Expression is IdentifierNameSyntax id &&
                       id.Identifier.ValueText == resultIdentifier);

        return hasResultValue ? "transformation" : null;
    }

    private static string GenerateMapSuggestion(string resultIdentifier, string transformation) =>
        $"{resultIdentifier}.Map(value => {transformation})";

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);
}

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultMapPatternCodeFixProvider))]
[Shared]
public class ResultMapPatternCodeFixProvider : CodeFixProvider
{
    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(ResultMapPatternAnalyzer.ManualTransformationId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

        var diagnostic = context.Diagnostics.FirstOrDefault(d => d.Id == ResultMapPatternAnalyzer.ManualTransformationId);
        if (diagnostic == null) return;

        var diagnosticSpan = diagnostic.Location.SourceSpan;
        var node = root?.FindNode(diagnosticSpan);

        if (node is IfStatementSyntax ifStatement) RegisterIfStatementCodeFix(context, root!, ifStatement, diagnostic);
        else if (node is ConditionalExpressionSyntax conditionalExpression)
            RegisterConditionalExpressionCodeFix(context, root!, conditionalExpression, diagnostic);
    }

    private static void RegisterIfStatementCodeFix(CodeFixContext context, SyntaxNode root, IfStatementSyntax ifStatement, Diagnostic diagnostic)
    {
        var codeAction = CodeAction.Create(
            "Use Result.Map() instead",
            c => ReplaceIfStatementWithMap(context.Document, root, ifStatement, c),
            "UseResultMap");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static void RegisterConditionalExpressionCodeFix(CodeFixContext context, SyntaxNode root,
        ConditionalExpressionSyntax conditionalExpression, Diagnostic diagnostic)
    {
        var codeAction = CodeAction.Create(
            "Use Result.Map() instead",
            c => ReplaceConditionalExpressionWithMap(context.Document, root, conditionalExpression, c),
            "UseResultMap");

        context.RegisterCodeFix(codeAction, diagnostic);
    }

    private static async Task<Document> ReplaceIfStatementWithMap(Document document, SyntaxNode root, IfStatementSyntax ifStatement,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        // Extract the result identifier and transformation
        if (!ExtractResultIdentifierFromCondition(ifStatement.Condition, out var resultIdentifier))
            return document;

        var transformation = ExtractTransformationFromIfBody(ifStatement.Statement, resultIdentifier);
        if (transformation == null)
            return document;

        // Create the Map call
        var mapCall = CreateMapInvocation(resultIdentifier, transformation);
        var returnStatement = SyntaxFactory.ReturnStatement(mapCall)
            .WithLeadingTrivia(ifStatement.GetLeadingTrivia())
            .WithTrailingTrivia(ifStatement.GetTrailingTrivia());

        var newRoot = root.ReplaceNode(ifStatement, returnStatement);
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ReplaceConditionalExpressionWithMap(Document document, SyntaxNode root,
        ConditionalExpressionSyntax conditionalExpression, CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken);
        if (semanticModel == null) return document;

        // Extract the result identifier and transformation
        if (!ExtractResultIdentifierFromCondition(conditionalExpression.Condition, out var resultIdentifier))
            return document;

        var transformation = ExtractTransformationFromExpression(conditionalExpression.WhenTrue, resultIdentifier);
        if (transformation == null)
            return document;

        // Create the Map call
        var mapCall = CreateMapInvocation(resultIdentifier, transformation);

        var newRoot = root.ReplaceNode(conditionalExpression, mapCall);
        return document.WithSyntaxRoot(newRoot);
    }

    private static bool ExtractResultIdentifierFromCondition(ExpressionSyntax condition, out string resultIdentifier)
    {
        resultIdentifier = string.Empty;

        if (condition is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "IsSuccess" &&
            memberAccess.Expression is IdentifierNameSyntax identifier)
        {
            resultIdentifier = identifier.Identifier.ValueText;
            return true;
        }

        return false;
    }

    private static string? ExtractTransformationFromIfBody(StatementSyntax statement, string resultIdentifier)
    {
        var statements = statement is BlockSyntax block
            ? block.Statements
            : SyntaxFactory.SingletonList(statement);

        foreach (var stmt in statements)
            if (stmt is ReturnStatementSyntax returnStmt && returnStmt.Expression != null)
                return ExtractTransformationFromExpression(returnStmt.Expression, resultIdentifier);

        return null;
    }

    private static string? ExtractTransformationFromExpression(ExpressionSyntax expression, string resultIdentifier)
    {
        // Look for Result.Success(transformation)
        if (expression is InvocationExpressionSyntax invocation &&
            invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "Success" &&
            invocation.ArgumentList.Arguments.Count == 1)
        {
            var argument = invocation.ArgumentList.Arguments[0].Expression;
            return ExtractTransformationExpression(argument, resultIdentifier);
        }

        return null;
    }

    private static string ExtractTransformationExpression(ExpressionSyntax expression, string resultIdentifier)
    {
        // Replace result.Value with lambda parameter 'value'
        var transformationText = expression.ToString();
        transformationText = transformationText.Replace($"{resultIdentifier}.Value", "value");
        return transformationText;
    }

    private static InvocationExpressionSyntax CreateMapInvocation(string resultIdentifier, string transformation)
    {
        var lambdaExpression = SyntaxFactory.SimpleLambdaExpression(
            SyntaxFactory.Parameter(SyntaxFactory.Identifier("value")),
            SyntaxFactory.ParseExpression(transformation));

        var mapCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(resultIdentifier),
                    SyntaxFactory.IdentifierName("Map")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.Argument(lambdaExpression))));

        return mapCall;
    }
}
