using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AdvancedResultUsageAnalyzer : DiagnosticAnalyzer
{
    private const string CategoryFunctional = "Functional";
    private const string CategorySafety = "Safety";
    private const string CategoryStyle = "Style";
    private const string CategoryUsage = "Usage";

    public const string MissingFailureBranchId = "THR300";
    public const string SilentFailureContinuationId = "THR301";
    public const string RawValueReturnId = "THR302";
    public const string RawErrorEscapeId = "THR303";
    public const string BooleanAlgebraOnStatusId = "THR304";
    public const string ManualPipelineReassignmentId = "THR305";
    public const string MatchFailureIgnoresErrorId = "THR306";
    public const string MatchSuccessReturnsNullId = "THR307";
    public const string TryGetValueIgnoredId = "THR308";
    public const string AsyncResultFireAndForgetId = "THR309";
    public const string AwaitedButUnusedResultId = "THR310";
    public const string ManualEnsureInsteadOfHelperId = "THR311";
    public const string EnumerableValueSelectWithoutGuardId = "THR312";
    public const string ManualCombineLoopId = "THR313";
    public const string ErrorLiteralWithoutCodeId = "THR314";
    public const string ErrorTemplateArgumentMismatchId = "THR315";
    public const string ResultMethodThrowsGeneralExceptionId = "THR316";
    public const string TapErrorNoOpId = "THR317";
    public const string ErrorConvertedToExceptionId = "THR318";
    public const string SwitchExpressionMissingFailureArmId = "THR319";
    public const string ResultStatusLossyReturnId = "THR320";
    public const string ResultStatusConditionalId = "THR321";
    public const string AwaitedResultStoredButUnusedId = "THR322";
    public const string SequentialTaskAwaitId = "THR341";
    public const string GuardSeedId = "THR342";
    public const string BooleanResultConditionalId = "THR343";
    public const string NullableGuardId = "THR344";
    public const string ResultFailureGuardId = "THR345";
    public const string ResultValueNullGuardId = "THR346";
    public const string ResultTestAssertionId = "THR347";

    private static readonly DiagnosticDescriptor MissingFailureBranchRule = new(
        MissingFailureBranchId,
        "Result status check lacks failure handling",
        "if statement checking Result.{0} is missing an explicit failure branch",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Every Result status check must provide a failure branch so that error propagation remains explicit and future refactors cannot silently drop failures.");

    private static readonly DiagnosticDescriptor SilentFailureContinuationRule = new(
        SilentFailureContinuationId,
        "Failure branch swallows Result error",
        "Result failure branch must return or propagate the Error",
        CategorySafety,
        DiagnosticSeverity.Error,
        true,
        "Failing to return or propagate the Error from a Result leaves the caller unaware of the failure and causes latent data corruption.");

    private static readonly DiagnosticDescriptor RawValueReturnRule = new(
        RawValueReturnId,
        "Result.Value returned directly",
        "Return Result.Value via Map/Match (or call .ToResult() when only status matters) instead of exposing the raw value",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Returning Result.Value directly bypasses the functional helpers that guarantee safe transformations; prefer Map/Match for projections or Result.ToResult() when you just need to surface success/failure!");

    private static readonly DiagnosticDescriptor RawErrorEscapeRule = new(
        RawErrorEscapeId,
        "Result.Error returned directly",
        "Return Result.Failure(result.Error!) instead of exposing the raw Error",
        CategorySafety,
        DiagnosticSeverity.Warning,
        true,
        "Returning Result.Error exposes low-level error payloads instead of converting them into Result.Failure, which breaks uniform error handling.");

    private static readonly DiagnosticDescriptor BooleanAlgebraOnStatusRule = new(
        BooleanAlgebraOnStatusId,
        "Combine predicates with Ensure",
        "Result.{0} combined with additional predicates; prefer Result.Ensure()",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Combining Result.IsSuccess with arbitrary predicates leads to leaky branching; Ensure/EnsureAsync keeps the extra predicate inside the Result pipeline.");

    private static readonly DiagnosticDescriptor ManualPipelineReassignmentRule = new(
        ManualPipelineReassignmentId,
        "Result reassigned instead of fluent chaining",
        "Chaining Result operations via reassignment obscures intent; use fluent Bind/Map",
        CategoryStyle,
        DiagnosticSeverity.Warning,
        true,
        "Reassigning the same Result variable after Bind/Map calls obscures sequencing and makes debugging harder compared to fluent chaining.");

    private static readonly DiagnosticDescriptor MatchFailureIgnoresErrorRule = new(
        MatchFailureIgnoresErrorId,
        "Match failure branch ignores error payload",
        "The Match failure lambda discards the Error; surface it or log it",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Match failure lambdas should surface the Error payload (log, throw, or wrap) so troubleshooting retains the original context.");

    private static readonly DiagnosticDescriptor MatchSuccessReturnsNullRule = new(
        MatchSuccessReturnsNullId,
        "Match success branch returns null",
        "Success branch must produce a value; avoid returning null",
        CategoryStyle,
        DiagnosticSeverity.Warning,
        true,
        "Returning null from a Match success branch undermines the point of using Result and usually hides missing Success mapping logic.");

    private static readonly DiagnosticDescriptor TryGetValueIgnoredRule = new(
        TryGetValueIgnoredId,
        "TryGetValue result ignored",
        "Prefer Match/Bind pipelines; if you must call TryGetValue/TryGetError capture the bool result",
        CategoryUsage,
        DiagnosticSeverity.Warning,
        true,
        "TryGetValue/TryGetError breaks fluent composition and must inspect the boolean return; use Match/Bind/Map for fluent handling and only fall back to TryGetValue when integrating with legacy surfaces!");

    private static readonly DiagnosticDescriptor AsyncResultFireAndForgetRule = new(
        AsyncResultFireAndForgetId,
        "Task<Result> is never awaited",
        "Task<Result> call is not awaited or returned, which can hide errors",
        CategorySafety,
        DiagnosticSeverity.Error,
        true,
        "Firing a Task<Result> without awaiting it loses asynchronous failures and can deadlock callers that rely on the result.");

    private static readonly DiagnosticDescriptor AwaitedButUnusedResultRule = new(
        AwaitedButUnusedResultId,
        "Awaited Result is ignored",
        "Awaited Result is discarded; propagate or inspect it",
        CategoryUsage,
        DiagnosticSeverity.Warning,
        true,
        "Awaiting a Result and discarding it fails to surface either the success value or failure state, leaving the pipeline incomplete.");

    private static readonly DiagnosticDescriptor AwaitedResultStoredButUnusedRule = new(
        AwaitedResultStoredButUnusedId,
        "Awaited Result stored but never inspected",
        "Awaited Result assigned to '{0}' is never read; propagate or inspect it",
        CategoryUsage,
        DiagnosticSeverity.Warning,
        true,
        "Capturing the outcome of a Task<Result> without ever reading it swallows failures silently. Inspect the Result, propagate it, or remove the assignment.");

    private static readonly DiagnosticDescriptor SequentialTaskAwaitRule = new(
        SequentialTaskAwaitId,
        "Sequential Task<Result> awaiting detected",
        "Tasks of Result are awaited sequentially inside loops; use ResultExtensions.WhenAll/WhenAny to preserve concurrency",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Awaiting Task<Result> instances one-by-one inside loops defeats pipeline concurrency and scatters error propagation. Prefer ResultExtensions.WhenAll, Race, or batching helpers.");

    private static readonly DiagnosticDescriptor ManualEnsureInsteadOfHelperRule = new(
        ManualEnsureInsteadOfHelperId,
        "Manual guard should use Ensure",
        "Replace manual predicate guard with Result.Ensure/EnsureAsync",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Manual predicate guards that throw Result.Failure can be replaced with Ensure/EnsureAsync to keep rule enforcement declarative.");

    private static readonly DiagnosticDescriptor GuardSeedRule = new(
        GuardSeedId,
        "Guard predicates should use Result.Ensure(Func<bool>, Error)",
        "Replace Result.Success() + {0} guard with Result.Ensure(predicate, error)",
        CategoryFunctional,
        DiagnosticSeverity.Info,
        true,
        "Seeded Result.Success() chains used purely for guard predicates can be simplified with Result.Ensure(Func<bool>, Error) or Result.Ensure(Func<bool>, Func<Error>)!");

    private static readonly DiagnosticDescriptor BooleanResultConditionalRule = new(
        BooleanResultConditionalId,
        "Boolean guards should use ResultExtensions.FromCondition",
        "Replace conditional Result.Success/Failure with ResultExtensions.FromCondition",
        CategoryFunctional,
        DiagnosticSeverity.Info,
        true,
        "Boolean guards that call Result.Success()/Result.Failure() can be simplified via ResultExtensions.FromCondition (sync/async) for clearer intent.");

    private static readonly DiagnosticDescriptor NullableGuardRule = new(
        NullableGuardId,
        "Null guards should use ResultExtensions.FromNullable",
        "Replace null-check Result.Success/Failure with ResultExtensions.FromNullable",
        CategoryFunctional,
        DiagnosticSeverity.Info,
        true,
        "Null guards that return Result.Success(value) or Result.Failure(error) can be simplified using ResultExtensions.FromNullable / FromNullableAsync.");

    private static readonly DiagnosticDescriptor ResultFailureGuardRule = new(
        ResultFailureGuardId,
        "Prefer Match/Tap over Result.IsFailure guard",
        "Result.IsFailure guard should be replaced with Match(), Bind(), Tap(), or logging helpers that keep the Result pipeline",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Result.IsFailure guards reintroduce imperative branching and often duplicate Match/Tap logic. Use Result.Match/Bind/Tap/TapError so failures flow through the Result pipeline while still logging or throwing as needed.");

    private static readonly DiagnosticDescriptor ResultValueNullGuardRule = new(
        ResultValueNullGuardId,
        "Prefer ResultExtensions.FromNullable over manual null check",
        "Result.Value should not be assigned then null-checked; use ResultExtensions.FromNullable/Ensure to keep the pipeline fluent",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Unwrapping Result.Value and then guarding for null breaks the railway. Replace the pattern with ResultExtensions.FromNullable or Ensure so the failure stays inside the Result pipeline.");

    private static readonly DiagnosticDescriptor ResultTestAssertionRule = new(
        ResultTestAssertionId,
        "Use Throwaway test helpers for Result assertions",
        "Use Throwaway.TestHelpers.ResultTestExtensions or ResultAssertions instead of asserting on Result.{0}",
        CategoryUsage,
        DiagnosticSeverity.Warning,
        true,
        "Test projects should rely on Throwaway.TestHelpers (GetValueOrThrow/EnsureSuccess) or Throwaway.TestHelpers.FluentAssertions (ResultAssertions) instead of asserting directly on Result.IsSuccess/IsFailure.");

    private static readonly DiagnosticDescriptor EnumerableValueSelectWithoutGuardRule = new(
        EnumerableValueSelectWithoutGuardId,
        "Selecting Result.Value without guard",
        "Filter successful results or call ResultExtensions.Combine before accessing Value",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Selecting Result.Value inside LINQ requires filtering successes first; otherwise invalid values flow downstream unnoticed.");

    private static readonly DiagnosticDescriptor ManualCombineLoopRule = new(
        ManualCombineLoopId,
        "Manual Result aggregation detected",
        "Use ResultExtensions.Combine/CombineAsync instead of manual loops",
        CategoryStyle,
        DiagnosticSeverity.Warning,
        true,
        "Manual foreach loops that accumulate Result values duplicate the Combine helpers and make failure short-circuiting harder to audit.");

    private static readonly DiagnosticDescriptor ErrorLiteralWithoutCodeRule = new(
        ErrorLiteralWithoutCodeId,
        "Result.Failure called with literal",
        "Provide a typed Error (enum code) instead of string literal",
        CategoryUsage,
        DiagnosticSeverity.Warning,
        true,
        "Result.Failure should receive typed Error instances so error catalogs stay centralized and localizable.");

    private static readonly DiagnosticDescriptor ErrorTemplateArgumentMismatchRule = new(
        ErrorTemplateArgumentMismatchId,
        "Error.Create arguments do not satisfy template",
        "Template for error code '{0}' requires {1} arguments but {2} provided",
        CategorySafety,
        DiagnosticSeverity.Error,
        true,
        "When an Error template defines placeholders every invocation must supply matching arguments, otherwise runtime formatting explodes.");

    private static readonly DiagnosticDescriptor ResultMethodThrowsGeneralExceptionRule = new(
        ResultMethodThrowsGeneralExceptionId,
        "Method returning Result throws general exception",
        "Return Result.Failure(Error.FromException(ex)) instead of throwing {0}",
        CategorySafety,
        DiagnosticSeverity.Warning,
        true,
        "Methods that claim to return Result should convert thrown exceptions into Result.Failure so callers stay in the functional flow.");

    private static readonly DiagnosticDescriptor TapErrorNoOpRule = new(
        TapErrorNoOpId,
        "TapError lambda is empty",
        "TapError callback does nothing; remove it or add side effects",
        CategoryStyle,
        DiagnosticSeverity.Warning,
        true,
        "TapError callbacks exist purely for side effects; supplying an empty lambda adds noise without value.");

    private static readonly DiagnosticDescriptor ErrorConvertedToExceptionRule = new(
        ErrorConvertedToExceptionId,
        "Error converted into Exception",
        "Wrap Result errors using Result.Failure or typed exceptions instead of throwing raw Error",
        CategorySafety,
        DiagnosticSeverity.Warning,
        true,
        "Throwing Result.Error or wrapping it in Exception bypasses the Result abstraction and loses typed context.");

    private static readonly DiagnosticDescriptor SwitchExpressionMissingFailureArmRule = new(
        SwitchExpressionMissingFailureArmId,
        "Result switch expression lacks failure arm",
        "Provide a failure arm that inspects Error or IsFailure",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Switch expressions over Result must include an explicit failure arm to keep error mapping consistent and safe.");

    private static readonly DiagnosticDescriptor ResultStatusLossyReturnRule = new(
        ResultStatusLossyReturnId,
        "Result status returned instead of propagating failure",
        "Method returns Result.{0} and drops the Error payload; return the Result (or call .ToResult()) or map it with Match/Bind",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Returning Result.IsSuccess/IsFailure hides the Error context from callers; keep the Result surface, convert via Match/Bind, or rely on Result.ToResult() so downstream code sees failures!");

    private static readonly DiagnosticDescriptor ResultStatusConditionalRule = new(
        ResultStatusConditionalId,
        "Result status handled via ternary instead of Match",
        "Conditional expression based on Result status should be rewritten as Result.Match/Bind to surface errors",
        CategoryFunctional,
        DiagnosticSeverity.Warning,
        true,
        "Ternary operators driven by Result.IsSuccess typically recreate Match logic and frequently discard Error details. Prefer Result.Match/Bind so both branches stay explicit and error-first.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            MissingFailureBranchRule,
            SilentFailureContinuationRule,
            RawValueReturnRule,
            RawErrorEscapeRule,
            BooleanAlgebraOnStatusRule,
            ManualPipelineReassignmentRule,
            MatchFailureIgnoresErrorRule,
            MatchSuccessReturnsNullRule,
            TryGetValueIgnoredRule,
            AsyncResultFireAndForgetRule,
            AwaitedButUnusedResultRule,
            ManualEnsureInsteadOfHelperRule,
            EnumerableValueSelectWithoutGuardRule,
            ManualCombineLoopRule,
            ErrorLiteralWithoutCodeRule,
            ErrorTemplateArgumentMismatchRule,
            ResultMethodThrowsGeneralExceptionRule,
            TapErrorNoOpRule,
            ErrorConvertedToExceptionRule,
            SwitchExpressionMissingFailureArmRule,
            ResultStatusLossyReturnRule,
            ResultStatusConditionalRule,
            AwaitedResultStoredButUnusedRule,
            SequentialTaskAwaitRule,
            GuardSeedRule,
            BooleanResultConditionalRule,
            NullableGuardRule,
            ResultFailureGuardRule,
            ResultValueNullGuardRule,
            ResultTestAssertionRule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);

        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeReturnStatement, SyntaxKind.ReturnStatement);
        context.RegisterSyntaxNodeAction(AnalyzeArrowExpressionClause, SyntaxKind.ArrowExpressionClause);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeExpressionStatement, SyntaxKind.ExpressionStatement);
        context.RegisterSyntaxNodeAction(AnalyzeAssignment, SyntaxKind.SimpleAssignmentExpression);
        context.RegisterSyntaxNodeAction(AnalyzeLocalDeclarationStatement, SyntaxKind.LocalDeclarationStatement);
        context.RegisterSyntaxNodeAction(AnalyzeForEach, SyntaxKind.ForEachStatement);
        context.RegisterSyntaxNodeAction(AnalyzeAwaitExpression, SyntaxKind.AwaitExpression);
        context.RegisterSyntaxNodeAction(AnalyzeThrowStatement, SyntaxKind.ThrowStatement);
        context.RegisterSyntaxNodeAction(AnalyzeSwitchExpression, SyntaxKind.SwitchExpression);
    }

    private static void ReportStoredAwaitedResultIfUnused(SyntaxNodeAnalysisContext context, AwaitExpressionSyntax awaitExpression)
    {
        if (!IsResultAwaited(context, awaitExpression))
            return;

        if (awaitExpression.Parent is EqualsValueClauseSyntax equals && equals.Parent is VariableDeclaratorSyntax declarator)
        {
            if (context.SemanticModel.GetDeclaredSymbol(declarator) is ILocalSymbol local && !SymbolReadAfterLocation(context, local, awaitExpression.Span.End))
            {
                context.ReportDiagnostic(Diagnostic.Create(AwaitedResultStoredButUnusedRule, declarator.Identifier.GetLocation(), declarator.Identifier.ValueText));
            }

            return;
        }

        if (awaitExpression.Parent is AssignmentExpressionSyntax assignment)
        {
            var symbol = context.SemanticModel.GetSymbolInfo(assignment.Left).Symbol;
            if (symbol is ILocalSymbol local && !SymbolReadAfterLocation(context, local, awaitExpression.Span.End))
            {
                context.ReportDiagnostic(Diagnostic.Create(AwaitedResultStoredButUnusedRule, assignment.Left.GetLocation(), local.Name));
            }
        }
    }

    private static bool IsResultAwaited(SyntaxNodeAnalysisContext context, AwaitExpressionSyntax awaitExpression)
    {
        var awaitedType = context.SemanticModel.GetTypeInfo(awaitExpression).Type;
        var awaitedExpressionType = context.SemanticModel.GetTypeInfo(awaitExpression.Expression).Type;
        var awaitedSymbol = context.SemanticModel.GetSymbolInfo(awaitExpression.Expression).Symbol as IMethodSymbol;
        var awaitedReturnType = awaitedSymbol?.ReturnType;

        if (IsKnownResultType(awaitedType) ||
            IsKnownResultType(awaitedExpressionType) ||
            IsTaskOfResult(awaitedExpressionType) ||
            IsTaskOfResult(awaitedReturnType))
        {
            return true;
        }

        if (ShouldFallbackToSyntaxHeuristic(awaitedType) &&
            ShouldFallbackToSyntaxHeuristic(awaitedExpressionType) &&
            ShouldFallbackToSyntaxHeuristic(awaitedReturnType))
        {
            return ContainsToken(awaitExpression.Expression.ToString(), "Result");
        }

        return false;
    }

    private static bool SymbolReadAfterLocation(SyntaxNodeAnalysisContext context, ILocalSymbol symbol, int spanEnd)
    {
        var root = symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax().FirstAncestorOrSelf<SyntaxNode>(n => n is MethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax);
        if (root == null)
            return true;

        foreach (var identifier in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (identifier.SpanStart <= spanEnd)
                continue;

            var referencedSymbol = context.SemanticModel.GetSymbolInfo(identifier).Symbol;
            if (SymbolEqualityComparer.Default.Equals(referencedSymbol, symbol))
                return true;
        }

        return false;
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;
        if (TryGetStatusCheck(ifStatement.Condition, context.SemanticModel, out var receiver, out var statusMember, out var isNegated))
        {
            if (statusMember == "IsSuccess" && !isNegated && ifStatement.Else == null)
            {
                context.ReportDiagnostic(Diagnostic.Create(MissingFailureBranchRule, ifStatement.IfKeyword.GetLocation(), statusMember));
            }

            if ((statusMember == "IsFailure" && !isNegated) || (statusMember == "IsSuccess" && isNegated))
            {
                if (!ContainsReturnOrThrow(ifStatement.Statement))
                {
                    context.ReportDiagnostic(Diagnostic.Create(SilentFailureContinuationRule, ifStatement.IfKeyword.GetLocation()));
                }
            }

            if (!context.IsTestProject() && ShouldReportIsFailureGuard(statusMember, isNegated))
            {
                context.ReportDiagnostic(Diagnostic.Create(ResultFailureGuardRule, ifStatement.IfKeyword.GetLocation()));
            }
        }

        if (!context.IsTestProject() && TryGetResultValueNullCheck(ifStatement.Condition, context.SemanticModel))
        {
            context.ReportDiagnostic(Diagnostic.Create(ResultValueNullGuardRule, ifStatement.IfKeyword.GetLocation()));
        }

        if (IsBooleanAlgebraCondition(ifStatement.Condition, context.SemanticModel, out var combinedMember))
            context.ReportDiagnostic(Diagnostic.Create(BooleanAlgebraOnStatusRule, ifStatement.IfKeyword.GetLocation(), combinedMember));

        if (IsManualEnsurePattern(ifStatement, context.SemanticModel))
            context.ReportDiagnostic(Diagnostic.Create(ManualEnsureInsteadOfHelperRule, ifStatement.IfKeyword.GetLocation()));

        TryReportBooleanGuardIf(context, ifStatement);
        TryReportNullableGuardIf(context, ifStatement);
    }

    private static void AnalyzeReturnStatement(SyntaxNodeAnalysisContext context)
    {
        var returnStatement = (ReturnStatementSyntax)context.Node;
        if (returnStatement.Expression is null)
            return;

        var enclosingMethod = context.ContainingSymbol switch
        {
            IMethodSymbol methodSymbol => methodSymbol,
            IPropertySymbol propertySymbol => propertySymbol.GetMethod,
            _ => null
        };

        if (enclosingMethod == null)
            return;

        AnalyzeReturnExpression(context, returnStatement.Expression, enclosingMethod.ReturnType);
    }

    private static void AnalyzeReturnExpression(SyntaxNodeAnalysisContext context, ExpressionSyntax? expression, ITypeSymbol? returnType)
    {
        if (expression is null)
            return;

        if (expression is MemberAccessExpressionSyntax memberAccess)
        {
            var memberName = memberAccess.Name.Identifier.ValueText;
            if (memberName == "Value" && !IsKnownResultType(returnType))
            {
                var receiverType = context.SemanticModel.GetTypeInfo(memberAccess.Expression).Type;
                var receiverLooksLikeResult =
                    IsKnownResultType(receiverType) ||
                    (ShouldFallbackToSyntaxHeuristic(receiverType) && ContainsToken(memberAccess.Expression.ToString(), "Result"));

                if (receiverLooksLikeResult)
                {
                    context.ReportDiagnostic(Diagnostic.Create(RawValueReturnRule, memberAccess.Name.GetLocation()));
                }
            }

            if (memberName == "Error")
            {
                context.ReportDiagnostic(Diagnostic.Create(RawErrorEscapeRule, memberAccess.Name.GetLocation()));
            }
        }

        if (returnType?.SpecialType == SpecialType.System_Boolean)
        {
            var statusAccess = FindResultStatusAccess(expression, context.SemanticModel);
            if (statusAccess != null)
            {
                var statusName = statusAccess.Name.Identifier.ValueText;
                context.ReportDiagnostic(Diagnostic.Create(ResultStatusLossyReturnRule, statusAccess.Name.GetLocation(), statusName));
            }
        }

        TryReportBooleanGuardReturn(context, expression);
        TryReportNullableGuardReturn(context, expression);

        if (!IsKnownResultType(returnType) && expression is ConditionalExpressionSyntax conditional)
        {
            var statusAccess = FindResultStatusAccess(conditional.Condition, context.SemanticModel);
            if (statusAccess != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(ResultStatusConditionalRule, statusAccess.Name.GetLocation()));
            }
        }
    }

    private static void AnalyzeArrowExpressionClause(SyntaxNodeAnalysisContext context)
    {
        var arrow = (ArrowExpressionClauseSyntax)context.Node;
        switch (arrow.Parent)
        {
            case MethodDeclarationSyntax method:
                var methodSymbol = context.SemanticModel.GetDeclaredSymbol(method);
                AnalyzeReturnExpression(context, arrow.Expression, methodSymbol?.ReturnType);
                break;
            case PropertyDeclarationSyntax property:
                var propertySymbol = context.SemanticModel.GetDeclaredSymbol(property);
                AnalyzeReturnExpression(context, arrow.Expression, propertySymbol?.Type);
                break;
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var symbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        var methodName = symbol?.Name ?? GetInvokedMethodName(invocation);
        if (methodName == null)
            return;

        if (methodName == "Match")
        {
            AnalyzeMatchInvocation(context, invocation);
        }

        if (methodName is "TryGetValue" or "TryGetError" && invocation.Parent is ExpressionStatementSyntax)
        {
            context.ReportDiagnostic(Diagnostic.Create(TryGetValueIgnoredRule, invocation.GetLocation()));
        }

        if (IsSeededGuardEnsure(invocation, context.SemanticModel))
        {
            context.ReportDiagnostic(Diagnostic.Create(GuardSeedRule, invocation.GetLocation(), "Ensure"));
        }
        else if (IsSeededGuardBind(invocation, context.SemanticModel))
        {
            context.ReportDiagnostic(Diagnostic.Create(GuardSeedRule, invocation.GetLocation(), "Bind"));
        }

        if (methodName is "Bind" or "BindAsync" or "Map" && invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Expression is IdentifierNameSyntax identifier &&
            invocation.Parent is AssignmentExpressionSyntax assignment &&
            assignment.Left is IdentifierNameSyntax leftIdentifier &&
            leftIdentifier.Identifier.ValueText == identifier.Identifier.ValueText)
        {
            context.ReportDiagnostic(Diagnostic.Create(ManualPipelineReassignmentRule, assignment.GetLocation()));
        }

        if (methodName == "Select" && invocation.ArgumentList.Arguments.Count >= 1)
        {
            AnalyzeEnumerableSelect(context, invocation, symbol);
        }

        if (methodName == "Failure" && invocation.ArgumentList.Arguments.Count > 0)
        {
            var arg = invocation.ArgumentList.Arguments.First();
            if (arg.Expression is LiteralExpressionSyntax or InterpolatedStringExpressionSyntax)
                context.ReportDiagnostic(Diagnostic.Create(ErrorLiteralWithoutCodeRule, arg.GetLocation()));
        }

        var containingTypeName = symbol?.ContainingType?.Name ?? GetInvokedTypeName(invocation);
        if (methodName == "Create" && string.Equals(containingTypeName, "Error", StringComparison.Ordinal))
        {
            AnalyzeErrorCreateInvocation(context, invocation);
        }

        if (methodName == "TapError")
        {
            AnalyzeTapErrorInvocation(context, invocation);
        }

        if (context.IsTestProject() && TryReportTestAssertion(context, invocation, symbol))
            return;
    }

    private static void AnalyzeExpressionStatement(SyntaxNodeAnalysisContext context)
    {
        var expressionStatement = (ExpressionStatementSyntax)context.Node;
        if (expressionStatement.Expression is InvocationExpressionSyntax invocation)
        {
            var methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            var typeInfo = context.SemanticModel.GetTypeInfo(invocation);
            var invocationType = methodSymbol?.ReturnType ?? typeInfo.Type ?? typeInfo.ConvertedType;
            if (IsTaskOfResult(invocationType) || (ShouldFallbackToSyntaxHeuristic(invocationType) && LooksLikeTaskResultSyntax(invocation)))
                context.ReportDiagnostic(Diagnostic.Create(AsyncResultFireAndForgetRule, invocation.GetLocation()));
        }
    }

    private static void AnalyzeAssignment(SyntaxNodeAnalysisContext context)
    {
        var assignment = (AssignmentExpressionSyntax)context.Node;
        if (assignment.Left is IdentifierNameSyntax { Identifier.ValueText: "_" } &&
            assignment.Right is InvocationExpressionSyntax invocation)
        {
            var methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            var typeInfo = context.SemanticModel.GetTypeInfo(invocation);
            var invokedType = methodSymbol?.ReturnType ?? typeInfo.Type ?? typeInfo.ConvertedType;
            if (IsTaskOfResult(invokedType) || (ShouldFallbackToSyntaxHeuristic(invokedType) && LooksLikeTaskResultSyntax(invocation)))
                context.ReportDiagnostic(Diagnostic.Create(AsyncResultFireAndForgetRule, assignment.GetLocation()));
        }
    }

    private static void AnalyzeLocalDeclarationStatement(SyntaxNodeAnalysisContext context)
    {
        if (context.IsTestProject())
            return;

        var localDeclaration = (LocalDeclarationStatementSyntax)context.Node;
        var declaration = localDeclaration.Declaration;
        if (declaration == null)
            return;

        foreach (var variable in declaration.Variables)
        {
            if (variable.Initializer?.Value is not { } initializer)
                continue;

            if (!IsResultValueAccess(initializer, context.SemanticModel))
                continue;

            if (IsFollowedByNullGuard(localDeclaration, variable.Identifier.ValueText, context.SemanticModel))
            {
                context.ReportDiagnostic(Diagnostic.Create(ResultValueNullGuardRule, initializer.GetLocation()));
            }
        }
    }

    private static void AnalyzeForEach(SyntaxNodeAnalysisContext context)
    {
        var forEach = (ForEachStatementSyntax)context.Node;
        var identifier = forEach.Identifier.ValueText;
        var hasFailureReturn = forEach.Statement.DescendantNodes()
            .OfType<IfStatementSyntax>()
            .Any(ifStmt => TryGetStatusCheck(ifStmt.Condition, context.SemanticModel, out var receiver, out var member, out var isNegated)
                           && receiver is IdentifierNameSyntax id && id.Identifier.ValueText == identifier
                           && ((member == "IsSuccess" && isNegated) || member == "IsFailure")
                           && ifStmt.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any());

        var hasValueUsage = forEach.Statement.DescendantNodes()
            .OfType<MemberAccessExpressionSyntax>()
            .Any(memberAccess => memberAccess.Expression is IdentifierNameSyntax id &&
                                 id.Identifier.ValueText == identifier &&
                                 memberAccess.Name.Identifier.ValueText == "Value");

        if (hasFailureReturn && hasValueUsage)
            context.ReportDiagnostic(Diagnostic.Create(ManualCombineLoopRule, forEach.ForEachKeyword.GetLocation()));

        if (ContainsSequentialAwait(forEach, identifier, context.SemanticModel))
            context.ReportDiagnostic(Diagnostic.Create(SequentialTaskAwaitRule, forEach.ForEachKeyword.GetLocation()));
    }

    private static void AnalyzeAwaitExpression(SyntaxNodeAnalysisContext context)
    {
        var awaitExpression = (AwaitExpressionSyntax)context.Node;
        if (awaitExpression.Parent is not ExpressionStatementSyntax)
        {
            ReportStoredAwaitedResultIfUnused(context, awaitExpression);
            return;
        }

        if (IsResultAwaited(context, awaitExpression))
            context.ReportDiagnostic(Diagnostic.Create(AwaitedButUnusedResultRule, awaitExpression.GetLocation()));
    }

    private static void AnalyzeThrowStatement(SyntaxNodeAnalysisContext context)
    {
        var throwStatement = (ThrowStatementSyntax)context.Node;
        if (throwStatement.Expression == null)
            return;

        var method = context.ContainingSymbol as IMethodSymbol;
        if (method != null)
        {
            var methodReturnType = method.ReturnType;
            var methodLooksResultLike = IsKnownResultType(methodReturnType) || IsTaskOfResult(methodReturnType);
            var methodFallback = ShouldFallbackToSyntaxHeuristic(methodReturnType) && ContainsToken(methodReturnType.ToDisplayString(), "Result");

            if (methodLooksResultLike || methodFallback)
            {
                var thrownType = context.SemanticModel.GetTypeInfo(throwStatement.Expression).Type;
                var throwsGeneralException = thrownType switch
                {
                    null => ContainsToken(throwStatement.Expression.ToString(), "Exception"),
                    _ => thrownType.Name != "ResultFailureException" && thrownType.Name != "Error"
                };

                if (throwsGeneralException)
                {
                    var typeName = thrownType?.Name ?? "exception";
                    context.ReportDiagnostic(Diagnostic.Create(ResultMethodThrowsGeneralExceptionRule, throwStatement.ThrowKeyword.GetLocation(), typeName));
                }
            }
        }

        var errorExpression = RemoveNullForgiving(throwStatement.Expression);
        if (errorExpression is MemberAccessExpressionSyntax memberAccess && memberAccess.Name.Identifier.ValueText == "Error")
        {
            context.ReportDiagnostic(Diagnostic.Create(ErrorConvertedToExceptionRule, memberAccess.Name.GetLocation()));
        }

        if (throwStatement.Expression is ObjectCreationExpressionSyntax creation &&
            creation.ArgumentList?.Arguments.Any(arg => ContainsResultErrorReference(arg.Expression, context.SemanticModel)) == true)
        {
            context.ReportDiagnostic(Diagnostic.Create(ErrorConvertedToExceptionRule, throwStatement.ThrowKeyword.GetLocation()));
        }
    }

    private static void AnalyzeSwitchExpression(SyntaxNodeAnalysisContext context)
    {
        var switchExpression = (SwitchExpressionSyntax)context.Node;
        var type = context.SemanticModel.GetTypeInfo(switchExpression.GoverningExpression).Type;
        var shouldFallback = ShouldFallbackToSyntaxHeuristic(type);
        var typeLooksLikeResult = !shouldFallback && type != null && IsResultLike(type);
        var looksLikeResult = typeLooksLikeResult || (shouldFallback && ContainsToken(switchExpression.GoverningExpression.ToString(), "result"));
        if (!looksLikeResult)
            return;

        var hasFailureArm = switchExpression.Arms.Any(ArmMentionsFailure);
        if (!hasFailureArm)
            context.ReportDiagnostic(Diagnostic.Create(SwitchExpressionMissingFailureArmRule, switchExpression.SwitchKeyword.GetLocation()));
    }

    private static bool ArmMentionsFailure(SwitchExpressionArmSyntax arm)
    {
        return PatternMentionsFailure(arm.Pattern) ||
               arm.WhenClause is { } whenClause && ExpressionMentionsFailure(whenClause.Condition) ||
               ExpressionMentionsFailure(arm.Expression);
    }

    private static bool PatternMentionsFailure(PatternSyntax pattern)
    {
        switch (pattern)
        {
            case RecursivePatternSyntax recursive when recursive.PropertyPatternClause is { } clause:
                foreach (var subPattern in clause.Subpatterns)
                {
                    var name = subPattern.NameColon?.Name.Identifier.ValueText;
                    if (name is "IsFailure" && IsTrueLiteral(subPattern.Pattern))
                        return true;

                    if (name is "IsSuccess" && IsFalseLiteral(subPattern.Pattern))
                        return true;
                }

                return false;
            case DeclarationPatternSyntax declaration when declaration.Designation is SingleVariableDesignationSyntax designation:
                return designation.Identifier.ValueText is "failure" or "error";
            case VarPatternSyntax varPattern when varPattern.Designation is SingleVariableDesignationSyntax single &&
                                                 single.Identifier.ValueText is "failure" or "error":
                return true;
            default:
                return false;
        }
    }

    private static bool IsTrueLiteral(PatternSyntax pattern) =>
        pattern is ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal } && literal.IsKind(SyntaxKind.TrueLiteralExpression);

    private static bool IsFalseLiteral(PatternSyntax pattern) =>
        pattern is ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal } && literal.IsKind(SyntaxKind.FalseLiteralExpression);

    private static bool ExpressionMentionsFailure(SyntaxNode node)
    {
        return node.DescendantNodesAndSelf().Any(n =>
            n is MemberAccessExpressionSyntax member && (member.Name.Identifier.ValueText is "IsFailure" or "Error"));
    }

    private static bool ContainsReturnOrThrow(StatementSyntax statement)
    {
        return statement.DescendantNodesAndSelf().Any(n => n is ReturnStatementSyntax or ThrowStatementSyntax);
    }

    private static bool ShouldReportIsFailureGuard(string statusMember, bool isNegated)
    {
        return statusMember == "IsFailure" && !isNegated;
    }

    private static bool TryReportTestAssertion(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, IMethodSymbol? symbol)
    {
        if (symbol == null)
            return false;

        if (IsAssertResultStatusCall(symbol, invocation.ArgumentList.Arguments, context.SemanticModel, out var statusMember))
        {
            context.ReportDiagnostic(Diagnostic.Create(ResultTestAssertionRule, invocation.GetLocation(), statusMember));
            return true;
        }

        if (IsFluentResultStatusAssertion(invocation, symbol, context.SemanticModel, out statusMember))
        {
            context.ReportDiagnostic(Diagnostic.Create(ResultTestAssertionRule, invocation.GetLocation(), statusMember));
            return true;
        }

        return false;
    }

    private static bool IsAssertResultStatusCall(IMethodSymbol symbol, SeparatedSyntaxList<ArgumentSyntax> arguments, SemanticModel semanticModel,
        out string? statusMember)
    {
        statusMember = null;

        if (symbol.ContainingType?.Name != "Assert")
            return false;

        foreach (var argument in arguments)
        {
            var access = argument.Expression.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>()
                .FirstOrDefault(member => IsResultStatusAccess(member, semanticModel));

            if (access != null)
            {
                statusMember = access.Name.Identifier.ValueText;
                return true;
            }
        }

        return false;
    }

    private static bool IsFluentResultStatusAssertion(InvocationExpressionSyntax invocation, IMethodSymbol symbol, SemanticModel semanticModel,
        out string? statusMember)
    {
        statusMember = null;
        if (symbol.Name is not ("BeTrue" or "BeFalse"))
            return false;

        if (invocation.Expression is not MemberAccessExpressionSyntax beMember ||
            beMember.Expression is not InvocationExpressionSyntax shouldInvocation)
            return false;

        if (shouldInvocation.Expression is not MemberAccessExpressionSyntax shouldMember ||
            shouldMember.Name.Identifier.ValueText != "Should")
            return false;

        var target = shouldMember.Expression;
        var access = target.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>()
            .FirstOrDefault(member => IsResultStatusAccess(member, semanticModel));

        if (access == null)
            return false;

        statusMember = access.Name.Identifier.ValueText;
        return true;
    }

    private static bool ContainsSequentialAwait(ForEachStatementSyntax forEach, string identifier, SemanticModel semanticModel)
    {
        return forEach.Statement.DescendantNodes()
            .OfType<AwaitExpressionSyntax>()
            .Any(awaitExpression =>
            {
                if (awaitExpression.Expression is not IdentifierNameSyntax awaitedIdentifier)
                    return false;

                if (awaitedIdentifier.Identifier.ValueText != identifier)
                    return false;

                var awaitedType = semanticModel.GetTypeInfo(awaitExpression).Type;
                var awaitedExpressionType = semanticModel.GetTypeInfo(awaitExpression.Expression).Type;
                var awaitedSymbol = semanticModel.GetSymbolInfo(awaitExpression.Expression).Symbol as IMethodSymbol;

                return IsKnownResultType(awaitedType) ||
                       IsKnownResultType(awaitedExpressionType) ||
                       IsTaskOfResult(awaitedExpressionType) ||
                       IsTaskOfResult(awaitedSymbol?.ReturnType);
            });
    }

    private static bool IsSeededGuardEnsure(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return false;

        if (memberAccess.Name.Identifier.ValueText != "Ensure")
            return false;

        return StartsFromSeededSuccess(memberAccess.Expression, semanticModel);
    }

    private static bool IsSeededGuardBind(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return false;

        if (memberAccess.Name.Identifier.ValueText != "Bind")
            return false;

        if (!StartsFromSeededSuccess(memberAccess.Expression, semanticModel))
            return false;

        if (invocation.ArgumentList.Arguments.Count == 0)
            return false;

        if (invocation.ArgumentList.Arguments[0].Expression is not SimpleLambdaExpressionSyntax lambda)
            return false;

        return ReturnsGuardConditional(lambda.Body, semanticModel);
    }

    private static bool StartsFromSeededSuccess(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        var current = expression;
        while (current is InvocationExpressionSyntax invocation && invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            var name = memberAccess.Name.Identifier.ValueText;
            if (name is "Ensure" or "EnsureAsync" or "Bind" or "BindAsync")
            {
                current = memberAccess.Expression;
                continue;
            }

            break;
        }

        return IsResultSuccessInvocation(current, semanticModel);
    }

    private static bool ReturnsGuardConditional(CSharpSyntaxNode body, SemanticModel semanticModel)
    {
        ConditionalExpressionSyntax? conditional = body switch
        {
            ConditionalExpressionSyntax cond => cond,
            BlockSyntax block => block.Statements.OfType<ReturnStatementSyntax>().LastOrDefault()?.Expression as ConditionalExpressionSyntax,
            _ => null
        };

        if (conditional is null)
            return false;

        return IsResultSuccessInvocation(conditional.WhenTrue, semanticModel) &&
               IsResultFailureInvocation(conditional.WhenFalse, semanticModel);
    }

    private static bool IsResultSuccessInvocation(SyntaxNode? node, SemanticModel semanticModel)
    {
        if (node is InvocationExpressionSyntax invocation && invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            if (memberAccess.Name.Identifier.ValueText != "Success")
                return false;

            if (semanticModel.GetSymbolInfo(memberAccess).Symbol is IMethodSymbol method &&
                method.ContainingType is { Name: "Result" })
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsResultFailureInvocation(SyntaxNode? node, SemanticModel semanticModel)
    {
        if (node is InvocationExpressionSyntax invocation && invocation.Expression is MemberAccessExpressionSyntax memberAccess)
        {
            if (memberAccess.Name.Identifier.ValueText != "Failure")
                return false;

            if (semanticModel.GetSymbolInfo(memberAccess).Symbol is IMethodSymbol method &&
                method.ContainingType is { Name: "Result" })
            {
                return true;
            }
        }

        return false;
    }

    private static void TryReportBooleanGuardReturn(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        if (expression is not ConditionalExpressionSyntax conditional)
            return;

        if ((IsNonGenericResultSuccess(conditional.WhenTrue, context.SemanticModel) &&
             IsNonGenericResultFailure(conditional.WhenFalse, context.SemanticModel)) ||
            (IsNonGenericResultFailure(conditional.WhenTrue, context.SemanticModel) &&
             IsNonGenericResultSuccess(conditional.WhenFalse, context.SemanticModel)))
        {
            context.ReportDiagnostic(Diagnostic.Create(BooleanResultConditionalRule, conditional.GetLocation()));
        }
    }

    private static void TryReportBooleanGuardIf(SyntaxNodeAnalysisContext context, IfStatementSyntax ifStatement)
    {
        var (thenReturn, elseReturn) = ExtractReturnPair(ifStatement);
        if (thenReturn is null || elseReturn is null)
            return;

        var thenExpr = thenReturn.Expression;
        var elseExpr = elseReturn.Expression;
        if (thenExpr is null || elseExpr is null)
            return;

        if ((IsNonGenericResultSuccess(thenExpr, context.SemanticModel) && IsNonGenericResultFailure(elseExpr, context.SemanticModel)) ||
            (IsNonGenericResultFailure(thenExpr, context.SemanticModel) && IsNonGenericResultSuccess(elseExpr, context.SemanticModel)))
        {
            context.ReportDiagnostic(Diagnostic.Create(BooleanResultConditionalRule, ifStatement.IfKeyword.GetLocation()));
        }
    }

    private static void TryReportNullableGuardReturn(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        if (expression is not ConditionalExpressionSyntax conditional)
            return;

        if (!TryGetNullGuardIdentifier(conditional.Condition, context.SemanticModel, out var identifier, out var nullWhenTrue))
            return;

        var successBranch = nullWhenTrue ? conditional.WhenFalse : conditional.WhenTrue;
        var failureBranch = nullWhenTrue ? conditional.WhenTrue : conditional.WhenFalse;

        if (TryGetGenericResultSuccessArgument(successBranch, context.SemanticModel, out var successValue) &&
            successValue is IdentifierNameSyntax id && id.Identifier.ValueText == identifier &&
            IsGenericResultFailure(failureBranch, context.SemanticModel))
        {
            context.ReportDiagnostic(Diagnostic.Create(NullableGuardRule, conditional.GetLocation()));
        }
    }

    private static void TryReportNullableGuardIf(SyntaxNodeAnalysisContext context, IfStatementSyntax ifStatement)
    {
        var (thenReturn, elseReturn) = ExtractReturnPair(ifStatement);
        if (thenReturn is null || elseReturn is null)
            return;

        if (!TryGetNullGuardIdentifier(ifStatement.Condition, context.SemanticModel, out var identifier, out var nullWhenTrue))
            return;

        var nullBranch = nullWhenTrue ? thenReturn : elseReturn;
        var valueBranch = nullWhenTrue ? elseReturn : thenReturn;

        if (nullBranch.Expression is null || valueBranch.Expression is null)
            return;

        if (IsGenericResultFailure(nullBranch.Expression, context.SemanticModel) &&
            TryGetGenericResultSuccessArgument(valueBranch.Expression, context.SemanticModel, out var successValue) &&
            successValue is IdentifierNameSyntax id && id.Identifier.ValueText == identifier)
        {
            context.ReportDiagnostic(Diagnostic.Create(NullableGuardRule, ifStatement.IfKeyword.GetLocation()));
        }
    }

    private static (ReturnStatementSyntax? thenReturn, ReturnStatementSyntax? elseReturn) ExtractReturnPair(IfStatementSyntax ifStatement)
    {
        static ReturnStatementSyntax? UnwrapReturn(StatementSyntax statement) => statement switch
        {
            ReturnStatementSyntax ret => ret,
            BlockSyntax block when block.Statements.Count == 1 && block.Statements[0] is ReturnStatementSyntax ret => ret,
            _ => null
        };

        var thenReturn = UnwrapReturn(ifStatement.Statement);
        var elseReturn = ifStatement.Else is null ? null : UnwrapReturn(ifStatement.Else.Statement);

        if (elseReturn is null && ifStatement.Else is null && ifStatement.Parent is BlockSyntax block)
        {
            var index = block.Statements.IndexOf(ifStatement);
            if (index >= 0 && index + 1 < block.Statements.Count && block.Statements[index + 1] is ReturnStatementSyntax trailingReturn)
            {
                elseReturn = trailingReturn;
            }
        }

        return (thenReturn, elseReturn);
    }

    private static bool TryGetNullGuardIdentifier(ExpressionSyntax condition, SemanticModel semanticModel, out string identifier, out bool nullWhenTrue)
    {
        identifier = string.Empty;
        nullWhenTrue = false;

        switch (condition)
        {
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
                if (IsNullLiteral(binary.Left) && binary.Right is IdentifierNameSyntax idRight)
                {
                    identifier = idRight.Identifier.ValueText;
                    nullWhenTrue = binary.IsKind(SyntaxKind.EqualsExpression);
                    return true;
                }

                if (IsNullLiteral(binary.Right) && binary.Left is IdentifierNameSyntax idLeft)
                {
                    identifier = idLeft.Identifier.ValueText;
                    nullWhenTrue = binary.IsKind(SyntaxKind.EqualsExpression);
                    return true;
                }

                break;
            case IsPatternExpressionSyntax isPattern when isPattern.Expression is IdentifierNameSyntax id:
                if (isPattern.Pattern is ConstantPatternSyntax constant && IsNullLiteral(constant.Expression))
                {
                    identifier = id.Identifier.ValueText;
                    nullWhenTrue = true;
                    return true;
                }

                if (isPattern.Pattern is UnaryPatternSyntax unary &&
                    unary.Pattern is ConstantPatternSyntax notConstant &&
                    IsNullLiteral(notConstant.Expression))
                {
                    identifier = id.Identifier.ValueText;
                    nullWhenTrue = false;
                    return true;
                }

                break;
        }

        return false;
    }

    private static bool IsNullLiteral(ExpressionSyntax expression) =>
        expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression);

    private static bool IsNonGenericResultSuccess(SyntaxNode? node, SemanticModel semanticModel) =>
        TryGetResultInvocation(node, semanticModel, "Success", out var method) && method?.ContainingType is { Name: "Result", Arity: 0 };

    private static bool IsNonGenericResultFailure(SyntaxNode? node, SemanticModel semanticModel) =>
        TryGetResultInvocation(node, semanticModel, "Failure", out var method) && method?.ContainingType is { Name: "Result", Arity: 0 };

    private static bool IsGenericResultFailure(SyntaxNode? node, SemanticModel semanticModel) =>
        TryGetResultInvocation(node, semanticModel, "Failure", out var method) && method?.ContainingType is { Name: "Result", Arity: 1 };

    private static bool TryGetGenericResultSuccessArgument(SyntaxNode? node, SemanticModel semanticModel, out ExpressionSyntax? argument)
    {
        argument = null;
        if (!TryGetResultInvocation(node, semanticModel, "Success", out var method))
            return false;

        if (method?.ContainingType is not { Name: "Result", Arity: 1 })
            return false;

        if (node is InvocationExpressionSyntax invocation && invocation.ArgumentList.Arguments.Count == 1)
        {
            argument = invocation.ArgumentList.Arguments[0].Expression;
            return true;
        }

        return false;
    }

    private static bool TryGetResultInvocation(SyntaxNode? node, SemanticModel semanticModel, string methodName, out IMethodSymbol? method)
    {
        method = null;
        if (node is not InvocationExpressionSyntax invocation)
            return false;

        if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol symbol)
            return false;

        if (symbol.Name != methodName)
            return false;

        if (symbol.ContainingType is not { Name: "Result" })
            return false;

        method = symbol;
        return true;
    }

    private static MemberAccessExpressionSyntax? FindResultStatusAccess(SyntaxNode node, SemanticModel semanticModel)
    {
        return node
            .DescendantNodesAndSelf()
            .OfType<MemberAccessExpressionSyntax>()
            .FirstOrDefault(member => IsResultStatusAccess(member, semanticModel));
    }

    private static bool IsResultStatusAccess(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel)
    {
        var memberName = memberAccess.Name.Identifier.ValueText;
        if (memberName is not ("IsSuccess" or "IsFailure"))
            return false;

        var targetType = semanticModel.GetTypeInfo(memberAccess.Expression).Type;
        if (IsKnownResultType(targetType))
            return true;

        if (ShouldFallbackToSyntaxHeuristic(targetType))
            return ContainsToken(memberAccess.Expression.ToString(), "result");

        return false;
    }

    private static bool TryGetStatusCheck(ExpressionSyntax expression, SemanticModel semanticModel, out ExpressionSyntax? receiver, out string memberName, out bool isNegated)
    {
        receiver = null;
        memberName = string.Empty;
        isNegated = false;
        var target = expression;
        if (expression is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.LogicalNotExpression))
        {
            isNegated = true;
            target = prefix.Operand;
        }

        if (target is MemberAccessExpressionSyntax memberAccess)
        {
            var name = memberAccess.Name.Identifier.ValueText;
            if (name is "IsSuccess" or "IsFailure")
            {
                receiver = memberAccess.Expression;
                memberName = name;
                return true;
            }
        }

        return false;
    }

    private static bool IsBooleanAlgebraCondition(ExpressionSyntax expression, SemanticModel semanticModel, out string member)
    {
        member = string.Empty;
        if (expression is BinaryExpressionSyntax binary &&
            (binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression)))
        {
            if (TryGetStatusCheck(binary.Left, semanticModel, out _, out var memberNameLeft, out _) &&
                !TryGetStatusCheck(binary.Right, semanticModel, out _, out _, out _))
            {
                member = memberNameLeft;
                return true;
            }

            if (TryGetStatusCheck(binary.Right, semanticModel, out _, out var memberNameRight, out _) &&
                !TryGetStatusCheck(binary.Left, semanticModel, out _, out _, out _))
            {
                member = memberNameRight;
                return true;
            }
        }

        return false;
    }

    private static bool IsManualEnsurePattern(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        if (ifStatement.Statement is not StatementSyntax statement)
            return false;

        if (ifStatement.Condition is not PrefixUnaryExpressionSyntax prefix ||
            !prefix.IsKind(SyntaxKind.LogicalNotExpression))
            return false;

        var returnStatement = statement is BlockSyntax block
            ? block.Statements.OfType<ReturnStatementSyntax>().FirstOrDefault()
            : statement as ReturnStatementSyntax;

        if (returnStatement?.Expression is InvocationExpressionSyntax invocation)
        {
            var symbol = semanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            if (symbol != null && symbol.Name == "Failure" && symbol.ContainingType != null && symbol.ContainingType.Name.StartsWith("Result", StringComparison.Ordinal))
                return true;

            if (symbol == null && ContainsToken(invocation.Expression.ToString(), "Failure"))
                return true;
        }

        return false;
    }

    private static void AnalyzeMatchInvocation(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (invocation.ArgumentList.Arguments.Count < 2)
            return;

        var successArg = invocation.ArgumentList.Arguments[0].Expression;
        var failureArg = invocation.ArgumentList.Arguments[1].Expression;

        if (IsNullReturningLambda(successArg))
        {
            context.ReportDiagnostic(Diagnostic.Create(MatchSuccessReturnsNullRule, successArg.GetLocation()));
        }

        if (failureArg is LambdaExpressionSyntax lambda && FailureLambdaIgnoresParameter(lambda))
        {
            if (!ShouldSuppressMatchFailureDiagnostic(context, lambda))
            {
                context.ReportDiagnostic(Diagnostic.Create(MatchFailureIgnoresErrorRule, failureArg.GetLocation()));
            }
        }
    }

    private static bool IsNullReturningLambda(ExpressionSyntax expression)
    {
        return expression switch
        {
            SimpleLambdaExpressionSyntax simpleLambda => simpleLambda.Body is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression),
            ParenthesizedLambdaExpressionSyntax parenthesizedLambda => parenthesizedLambda.Body switch
            {
                LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.NullLiteralExpression),
                BlockSyntax block => block.Statements.OfType<ReturnStatementSyntax>().Any(r => r.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression)),
                _ => false
            },
            _ => false
        };
    }

    private static bool FailureLambdaIgnoresParameter(LambdaExpressionSyntax lambda)
    {
        var parameter = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax parenthesized when parenthesized.ParameterList.Parameters.Count > 0
                => parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(parameter) || parameter == "_" || parameter == "__")
            return true;

        return !lambda.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => id.Identifier.ValueText == parameter);
    }

    private static bool ShouldSuppressMatchFailureDiagnostic(SyntaxNodeAnalysisContext context, LambdaExpressionSyntax lambda)
    {
        if (!IsBooleanLiteralLambda(lambda, expected: false))
            return false;

        if (context.ContainingSymbol is not IMethodSymbol method)
            return false;

        if (method.ReturnType.SpecialType != SpecialType.System_Boolean)
            return false;

        return method.Name.StartsWith("Try", StringComparison.Ordinal);
    }

    private static bool IsBooleanLiteralLambda(LambdaExpressionSyntax lambda, bool expected)
    {
        var literalKind = expected ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression;

        return lambda.Body switch
        {
            LiteralExpressionSyntax literal => literal.IsKind(literalKind),
            BlockSyntax block => block.Statements.OfType<ReturnStatementSyntax>().Any(r => r.Expression is LiteralExpressionSyntax literal && literal.IsKind(literalKind)),
            _ => false
        };
    }

    private static void AnalyzeEnumerableSelect(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, IMethodSymbol? symbol)
    {
        var lambdaArgument = invocation.ArgumentList.Arguments.Count > 0
            ? invocation.ArgumentList.Arguments[invocation.ArgumentList.Arguments.Count - 1].Expression
            : null;

        if (lambdaArgument is not LambdaExpressionSyntax lambda || !LambdaAccessesValue(lambda))
            return;

        if (HasResultGuard(invocation, lambda))
            return;

        context.ReportDiagnostic(Diagnostic.Create(EnumerableValueSelectWithoutGuardRule, invocation.GetLocation()));
    }

    private static bool HasResultGuard(InvocationExpressionSyntax selectInvocation, LambdaExpressionSyntax selectLambda)
    {
        if (selectInvocation.Expression is not MemberAccessExpressionSyntax { Expression: ExpressionSyntax chainRoot })
            return false;

        // Traverse chained invocation expressions to look for guard methods.
        var current = chainRoot;
        while (current is InvocationExpressionSyntax invocation)
        {
            var name = GetInvokedMethodName(invocation);
            if (name is "Where" or "WhereSuccess" or "WhereFailure")
            {
                var guardLambda = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression as LambdaExpressionSyntax;
                if (guardLambda != null && LambdaChecksResultStatus(guardLambda, selectLambda))
                    return true;
            }

            if (invocation.Expression is MemberAccessExpressionSyntax preceding)
            {
                current = preceding.Expression;
                continue;
            }

            break;
        }

        return false;
    }

    private static bool LambdaChecksResultStatus(LambdaExpressionSyntax guardLambda, LambdaExpressionSyntax selectLambda)
    {
        var guardParameter = guardLambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax parenthesized when parenthesized.ParameterList.Parameters.Count > 0
                => parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => string.Empty
        };

        var selectParameter = selectLambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax parenthesized when parenthesized.ParameterList.Parameters.Count > 0
                => parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(guardParameter) || guardParameter != selectParameter)
            return false;

        return guardLambda.Body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(member =>
            member.Expression is IdentifierNameSyntax identifier &&
            identifier.Identifier.ValueText == guardParameter &&
            member.Name.Identifier.ValueText is "IsSuccess" or "IsFailure");
    }

    private static bool LambdaAccessesValue(LambdaExpressionSyntax lambda)
    {
        var parameter = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax parenthesized when parenthesized.ParameterList.Parameters.Count > 0
                => parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(parameter))
            return false;

        return lambda.Body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(memberAccess =>
            memberAccess.Expression is IdentifierNameSyntax id &&
            id.Identifier.ValueText == parameter &&
            memberAccess.Name.Identifier.ValueText == "Value");
    }

    private static void AnalyzeErrorCreateInvocation(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (invocation.ArgumentList.Arguments.Count == 0)
            return;

        var codeArgument = invocation.ArgumentList.Arguments[0].Expression;
        var codeSymbol = context.SemanticModel.GetSymbolInfo(codeArgument).Symbol;
        if (codeSymbol is not IFieldSymbol fieldSymbol)
            return;

        var attributes = fieldSymbol.GetAttributes();
        var templateAttribute = attributes.FirstOrDefault(attr => attr.AttributeClass?.Name == "ErrorTemplateAttribute");

        if (templateAttribute == null)
            return;

        var template = templateAttribute.ConstructorArguments.FirstOrDefault().Value as string;
        if (template == null)
            return;

        var placeholderMatches = Regex.Matches(template, "\\{(\\d+)\\}");
        var requiredCount = 0;
        foreach (Match match in placeholderMatches)
        {
            if (int.TryParse(match.Groups[1].Value, out var index))
                requiredCount = Math.Max(requiredCount, index + 1);
        }

        var provided = invocation.ArgumentList.Arguments.Count - 1;
        if (requiredCount > provided)
        {
            context.ReportDiagnostic(Diagnostic.Create(ErrorTemplateArgumentMismatchRule, invocation.GetLocation(), fieldSymbol.Name, requiredCount, provided));
        }
    }

    private static bool IsTapErrorInvocation(IMethodSymbol? symbol)
    {
        return symbol?.Name == "TapError";
    }

    private static void AnalyzeTapErrorInvocation(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (invocation.ArgumentList.Arguments.Count == 0)
            return;

        var arg = invocation.ArgumentList.Arguments[0].Expression;
        if (arg is LambdaExpressionSyntax lambda && LambdaBodyIsEmpty(lambda))
        {
            context.ReportDiagnostic(Diagnostic.Create(TapErrorNoOpRule, arg.GetLocation()));
        }
    }

    private static bool LambdaBodyIsEmpty(LambdaExpressionSyntax lambda)
    {
        return lambda.Body switch
        {
            BlockSyntax block => !block.Statements.Any(),
            ExpressionSyntax expression => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.NullLiteralExpression),
            _ => false
        };
    }

    private static bool ContainsResultErrorReference(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        return expression.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(member =>
        {
            if (member.Name.Identifier.ValueText != "Error")
                return false;

            var typeInfo = semanticModel.GetTypeInfo(member.Expression).Type;
            if (IsKnownResultType(typeInfo))
                return true;

            if (ShouldFallbackToSyntaxHeuristic(typeInfo))
                return ContainsToken(member.Expression.ToString(), "Result");

            return false;
        });
    }

    private static ExpressionSyntax RemoveNullForgiving(ExpressionSyntax expression)
    {
        if (expression is PostfixUnaryExpressionSyntax postfix && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression))
            return postfix.Operand;

        return expression;
    }

    private static bool IsResultLike(ITypeSymbol? type)
    {
        if (type == null)
            return true;

        switch (type)
        {
            case IErrorTypeSymbol errorType:
                return IsResultDisplay(NormalizeTypeDisplay(errorType.ToDisplayString()));
            case INamedTypeSymbol named:
                if (named.IsGenericType)
                {
                    var constructedFrom = NormalizeTypeDisplay(named.ConstructedFrom.ToDisplayString());
                    if (IsResultDisplay(constructedFrom))
                        return true;
                }

                return IsResultDisplay(NormalizeTypeDisplay(named.ToDisplayString()));
            default:
                return IsResultDisplay(NormalizeTypeDisplay(type.ToDisplayString()));
        }
    }

    private static bool IsTaskOfResult(ITypeSymbol? type)
    {
        if (type is null)
            return false;

        if (type is INamedTypeSymbol named)
        {
            if (named.IsGenericType && named.TypeArguments.Length == 1 && named.Name is "Task" or "ValueTask")
            {
                var namespaceName = NormalizeTypeDisplay(named.ContainingNamespace?.ToDisplayString() ?? string.Empty);
                if (namespaceName == "System.Threading.Tasks" && IsResultLike(named.TypeArguments[0]))
                    return true;
            }

            var display = NormalizeTypeDisplay(named.ToDisplayString());
            if (display.IndexOf("System.Threading.Tasks.Task<", StringComparison.Ordinal) >= 0)
                return display.IndexOf("Result<", StringComparison.Ordinal) >= 0;
        }

        var fallback = NormalizeTypeDisplay(type.ToDisplayString());
        return fallback.IndexOf("System.Threading.Tasks.Task<", StringComparison.Ordinal) >= 0 &&
               fallback.IndexOf("Result", StringComparison.Ordinal) >= 0;
    }

    private static string? GetInvokedMethodName(InvocationExpressionSyntax invocation)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            return memberAccess.Name.Identifier.ValueText;

        if (invocation.Expression is IdentifierNameSyntax identifier)
            return identifier.Identifier.ValueText;

        return null;
    }

    private static string? GetInvokedTypeName(InvocationExpressionSyntax invocation)
    {
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess when memberAccess.Expression is IdentifierNameSyntax identifier
                => identifier.Identifier.ValueText,
            _ => null
        };
    }

    private static bool LooksLikeTaskResultSyntax(InvocationExpressionSyntax invocation)
    {
        var text = invocation.ToString();
        return ContainsToken(text, "Result<") || ContainsToken(text, "Result(");
    }

    private static bool ShouldFallbackToSyntaxHeuristic(ITypeSymbol? type)
    {
        return type is null or IErrorTypeSymbol;
    }

    private static bool IsKnownResultType(ITypeSymbol? type)
    {
        return type != null && !ShouldFallbackToSyntaxHeuristic(type) && IsResultLike(type);
    }

    private static bool IsResultValueAccess(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        var target = RemoveNullForgiving(expression);
        if (target is MemberAccessExpressionSyntax memberAccess && memberAccess.Name.Identifier.ValueText == "Value")
        {
            var receiverType = semanticModel.GetTypeInfo(memberAccess.Expression).Type;
            return IsKnownResultType(receiverType);
        }

        return false;
    }

    private static bool IsFollowedByNullGuard(LocalDeclarationStatementSyntax declaration, string variableName, SemanticModel semanticModel)
    {
        if (declaration.Parent is not BlockSyntax block)
            return false;

        var index = block.Statements.IndexOf(declaration);
        if (index < 0 || index + 1 >= block.Statements.Count)
            return false;

        if (block.Statements[index + 1] is not IfStatementSyntax ifStatement)
            return false;

        return IsNullCheckCondition(ifStatement.Condition, variableName, semanticModel);
    }

    private static bool TryGetResultValueNullCheck(ExpressionSyntax condition, SemanticModel semanticModel)
    {
        if (TryGetNullCheckExpression(condition, out var targetExpression))
        {
            return targetExpression != null && IsResultValueAccess(targetExpression, semanticModel);
        }

        return false;
    }

    private static bool TryGetNullCheckExpression(ExpressionSyntax condition, out ExpressionSyntax? target)
    {
        target = null;

        switch (condition)
        {
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression):
                if (IsNullLiteral(binary.Left))
                {
                    target = binary.Right;
                    return true;
                }

                if (IsNullLiteral(binary.Right))
                {
                    target = binary.Left;
                    return true;
                }

                break;
            case BinaryExpressionSyntax isExpression when isExpression.IsKind(SyntaxKind.IsExpression):
                if (IsNullLiteral(isExpression.Right))
                {
                    target = isExpression.Left;
                    return true;
                }

                break;
            case IsPatternExpressionSyntax patternExpression when patternExpression.Pattern is ConstantPatternSyntax constantPattern &&
                                                                     IsNullLiteral(constantPattern.Expression):
                target = patternExpression.Expression;
                return true;
        }

        return false;
    }

    private static bool IsNullCheckCondition(ExpressionSyntax condition, string variableName, SemanticModel semanticModel)
    {
        if (TryGetNullCheckExpression(condition, out var target) && target != null)
        {
            target = RemoveNullForgiving(target);
            return target is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == variableName;
        }

        return false;
    }


    private static bool ContainsToken(string? text, string token)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        var candidate = text!;
        return candidate.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string NormalizeTypeDisplay(string display)
    {
        return display.Replace("global::", string.Empty)
            .TrimEnd('?', '!');
    }

    private static bool IsResultDisplay(string display) =>
        display == "Throwaway.Core.Result" ||
        display == "Throwaway.Core.Result<T>" ||
        display.StartsWith("Throwaway.Core.Result<", StringComparison.Ordinal);
}
