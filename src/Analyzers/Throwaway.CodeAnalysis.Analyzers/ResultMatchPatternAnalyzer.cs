using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ResultMatchPatternAnalyzer : DiagnosticAnalyzer
{
    public const string ImperativeResultHandlingId = "THR0020";
    public const string ControllerActionMappingId = "THR0047";
    public const string NestedResultHandlingId = "THR0048";

    public static readonly DiagnosticDescriptor ImperativeResultHandlingRule = new(
        ImperativeResultHandlingId,
        "Consider using Match() for cleaner Result handling",
        "Imperative if/else Result handling can be simplified using Match(onSuccess: () => {0}, onFailure: error => {1})",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Functional pattern: Replace imperative if (result.IsSuccess) {{ return DoSomething(result.Value); }} else {{ return HandleError(result.Error); }} with result.Match(onSuccess: () => DoSomething(result.Value), onFailure: error => HandleError(error)). This improves readability and encourages functional composition.");

    public static readonly DiagnosticDescriptor ControllerActionMappingRule = new(
        ControllerActionMappingId,
        "Controller action should use Match() for Result to ActionResult mapping",
        "Controller action Result mapping can be simplified: result.Match(onSuccess: () => Ok({0}), onFailure: error => BadRequest(error.Message))",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Web API pattern: Replace manual Result to ActionResult mapping with Match() for cleaner controller actions. Example: result.Match(onSuccess: () => Ok(value), onFailure: error => BadRequest(error.Message)).");

    public static readonly DiagnosticDescriptor NestedResultHandlingRule = new(
        NestedResultHandlingId,
        "Nested Result handling can be flattened with Bind() and Match()",
        "Nested Result checks can be simplified using functional composition with Bind() chains followed by Match()",
        "Style",
        DiagnosticSeverity.Info,
        true,
        "Functional composition: Replace nested if statements checking multiple Results with Bind() chains and a final Match(). This reduces nesting and improves readability.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(ImperativeResultHandlingRule, ControllerActionMappingRule, NestedResultHandlingRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;

        // Check for imperative Result handling patterns
        if (IsImperativeResultHandling(ifStatement, context.SemanticModel)) AnalyzeImperativeResultHandling(context, ifStatement);

        // Check for nested Result handling
        if (IsNestedResultHandling(ifStatement, context.SemanticModel)) AnalyzeNestedResultHandling(context, ifStatement);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        var method = (MethodDeclarationSyntax)context.Node;

        // Check if this is a controller action method
        if (IsControllerActionMethod(method, context.SemanticModel)) AnalyzeControllerActionMapping(context, method);
    }

    private static void AnalyzeImperativeResultHandling(SyntaxNodeAnalysisContext context, IfStatementSyntax ifStatement)
    {
        var pattern = ExtractImperativePattern(ifStatement, context.SemanticModel);
        if (pattern != null)
        {
            var diagnostic = Diagnostic.Create(
                ImperativeResultHandlingRule,
                ifStatement.GetLocation(),
                pattern.SuccessAction,
                pattern.FailureAction);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeControllerActionMapping(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax method)
    {
        var resultMappingPattern = FindControllerResultMapping(method, context.SemanticModel);
        if (resultMappingPattern != null)
        {
            var diagnostic = Diagnostic.Create(
                ControllerActionMappingRule,
                resultMappingPattern.Location,
                resultMappingPattern.ValueExpression);

            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeNestedResultHandling(SyntaxNodeAnalysisContext context, IfStatementSyntax ifStatement)
    {
        var diagnostic = Diagnostic.Create(
            NestedResultHandlingRule,
            ifStatement.GetLocation());

        context.ReportDiagnostic(diagnostic);
    }

    private static bool IsImperativeResultHandling(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        // Check if condition is result.IsSuccess or result.IsFailure
        if (!IsResultCondition(ifStatement.Condition, semanticModel))
            return false;

        // Must have both if and else blocks
        if (ifStatement.Else?.Statement == null)
            return false;

        // Both blocks should contain return statements or assignments
        var ifBlock = GetBlockStatements(ifStatement.Statement);
        var elseBlock = GetBlockStatements(ifStatement.Else.Statement);

        return ifBlock.Any(IsReturnOrAssignment) && elseBlock.Any(IsReturnOrAssignment);
    }

    private static bool IsNestedResultHandling(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        if (!IsResultCondition(ifStatement.Condition, semanticModel))
            return false;

        // Look for nested if statements that also check Results
        var nestedIfs = ifStatement.DescendantNodes().OfType<IfStatementSyntax>()
            .Where(nested => nested != ifStatement && IsResultCondition(nested.Condition, semanticModel));

        return nestedIfs.Count() >= 2; // At least 2 levels of nesting with Result checks
    }

    private static bool IsControllerActionMethod(MethodDeclarationSyntax method, SemanticModel semanticModel)
    {
        // Check if method is in a controller class
        var containingClass = method.FirstAncestorOrSelf<ClassDeclarationSyntax>();
        if (containingClass == null)
            return false;

        var classSymbol = semanticModel.GetDeclaredSymbol(containingClass);
        if (classSymbol == null)
            return false;

        // Check if class inherits from ControllerBase or has Controller suffix
        var isController = classSymbol.BaseType?.Name == "ControllerBase" ||
                           classSymbol.BaseType?.Name == "Controller" ||
                           classSymbol.Name.EndsWith("Controller");

        if (!isController)
            return false;

        // Check if method returns ActionResult or similar
        var returnType = semanticModel.GetTypeInfo(method.ReturnType).Type;
        if (returnType == null)
            return false;

        var returnTypeName = returnType.Name;
        return returnTypeName.Contains("ActionResult") || returnTypeName == "IActionResult";
    }

    private static bool IsResultCondition(ExpressionSyntax condition, SemanticModel semanticModel)
    {
        // Check for member access like result.IsSuccess or result.IsFailure
        if (condition is MemberAccessExpressionSyntax memberAccess)
        {
            var memberName = memberAccess.Name.Identifier.ValueText;
            if (memberName is "IsSuccess" or "IsFailure")
            {
                var expressionType = semanticModel.GetTypeInfo(memberAccess.Expression).Type;
                return IsResultType(expressionType);
            }
        }

        // Check for negation like !result.IsSuccess
        if (condition is PrefixUnaryExpressionSyntax { OperatorToken.ValueText: "!" } prefixUnary)
            return IsResultCondition(prefixUnary.Operand, semanticModel);

        return false;
    }

    private static bool IsResultType(ITypeSymbol? type) => ResultTypeFacts.IsResult(type);

    private static ImperativePattern? ExtractImperativePattern(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        var ifBlock = GetBlockStatements(ifStatement.Statement);
        var elseBlock = GetBlockStatements(ifStatement.Else?.Statement);

        if (!ifBlock.Any() || !elseBlock.Any())
            return null;

        // Extract the main action from each block
        var successAction = ExtractActionDescription(ifBlock, "success case");
        var failureAction = ExtractActionDescription(elseBlock, "error case");

        return new ImperativePattern(successAction, failureAction);
    }

    private static ControllerMappingPattern? FindControllerResultMapping(MethodDeclarationSyntax method, SemanticModel semanticModel)
    {
        // Look for patterns like:
        // if (result.IsSuccess) return Ok(result.Value); else return BadRequest(result.Error.Message);
        var ifStatements = method.DescendantNodes().OfType<IfStatementSyntax>()
            .Where(ifStmt => IsResultCondition(ifStmt.Condition, semanticModel) &&
                             ifStmt.Else?.Statement != null);

        foreach (var ifStatement in ifStatements)
        {
            var ifBlock = GetBlockStatements(ifStatement.Statement);
            var elseBlock = GetBlockStatements(ifStatement.Else!.Statement);

            // Look for Ok/BadRequest patterns
            var okCall = ifBlock.OfType<ReturnStatementSyntax>()
                .Select(ret => ret.Expression as InvocationExpressionSyntax)
                .FirstOrDefault(inv => inv?.Expression is IdentifierNameSyntax { Identifier.ValueText: "Ok" });

            if (okCall != null)
            {
                var valueExpression = okCall.ArgumentList.Arguments.FirstOrDefault()?.Expression?.ToString() ?? "result.Value";
                return new ControllerMappingPattern(ifStatement.GetLocation(), valueExpression);
            }
        }

        return null;
    }

    private static IEnumerable<StatementSyntax> GetBlockStatements(StatementSyntax? statement) => statement switch
    {
        BlockSyntax block => block.Statements,
        StatementSyntax single => new[] { single },
        null => Enumerable.Empty<StatementSyntax>()
    };

    private static bool IsReturnOrAssignment(StatementSyntax statement) => statement is ReturnStatementSyntax or
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax };

    private static string ExtractActionDescription(IEnumerable<StatementSyntax> statements, string defaultDescription)
    {
        var firstReturn = statements.OfType<ReturnStatementSyntax>().FirstOrDefault();
        if (firstReturn?.Expression != null)
        {
            var expression = firstReturn.Expression.ToString();
            return expression.Length > 50 ? expression.Substring(0, 47) + "..." : expression;
        }

        var firstAssignment = statements.OfType<ExpressionStatementSyntax>()
            .Select(expr => expr.Expression as AssignmentExpressionSyntax)
            .FirstOrDefault(assign => assign != null);

        if (firstAssignment != null)
        {
            var expression = firstAssignment.Right.ToString();
            return expression.Length > 50 ? expression.Substring(0, 47) + "..." : expression;
        }

        return defaultDescription;
    }

    private class ImperativePattern
    {
        public ImperativePattern(string successAction, string failureAction)
        {
            SuccessAction = successAction;
            FailureAction = failureAction;
        }

        public string SuccessAction { get; }
        public string FailureAction { get; }
    }

    private class ControllerMappingPattern
    {
        public ControllerMappingPattern(Location location, string valueExpression)
        {
            Location = location;
            ValueExpression = valueExpression;
        }

        public Location Location { get; }
        public string ValueExpression { get; }
    }
}
