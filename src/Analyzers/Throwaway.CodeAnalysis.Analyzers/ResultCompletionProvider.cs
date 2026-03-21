using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Throwaway.CodeAnalysis.Analyzers;

// Note: This completion provider is designed to work with IDE extensions
// For analyzer packages, completion providers are typically included in separate packages
public class ResultCompletionProvider : CompletionProvider
{
    private static readonly ImmutableArray<CompletionItem> ResultMethodCompletions = ImmutableArray.Create(
        CreateFunctionalMethodCompletion(
            "Bind",
            "Chain operations that can fail",
            "Bind(value => NextOperation(value))",
            "Transform successful results into new operations. Only executes if current result is successful, automatically propagating failures.",
            0), // Highest priority
        CreateFunctionalMethodCompletion(
            "Map",
            "Transform successful values",
            "Map(value => ProcessedValue)",
            "Transform the value inside a successful result. Preserves failure state and automatically propagates errors.",
            1),
        CreateFunctionalMethodCompletion(
            "Tap",
            "Perform side effects without changing result",
            "Tap(value => Logger.LogInfo(value))",
            "Execute side effects (logging, caching) on successful results without modifying the result value or flow.",
            2),
        CreateFunctionalMethodCompletion(
            "Ensure",
            "Add validation with custom errors",
            "Ensure(value => value.IsValid, CustomError)",
            "Add validation to successful results. Converts to failure with custom error if validation fails.",
            3),
        CreateFunctionalMethodCompletion(
            "Match",
            "Handle success and failure cases",
            "Match(() => SuccessValue, error => FailureValue)",
            "Execute different logic for success and failure cases. Essential for extracting values from Result monads.",
            4),
        CreateFunctionalMethodCompletion(
            "ToResult",
            "Drop unused success payloads",
            "ToResult()",
            "Convert Result<T> pipelines into Result without writing Bind(_ => Result.Success()); keeps failures intact while discarding the value",
            5),
        CreateFunctionalMethodCompletion(
            "EnsureAsync",
            "Await predicate guards",
            "await ResultExtensions.EnsureAsync(async () => await GuardAsync(), Error)",
            "Run asynchronous predicate guards without seeding Result.Success(); automatically returns Result.Success/Failure based on the awaited condition.",
            6),
        CreateFunctionalMethodCompletion(
            "FromCondition",
            "Convert booleans into Result",
            "ResultExtensions.FromCondition(isValid, Error)",
            "Convert boolean conditions (sync/async) directly into Result instead of writing ternary Result.Success/Failure blocks.",
            7),
        CreateFunctionalMethodCompletion(
            "FromNullable",
            "Convert nullable values",
            "ResultExtensions.FromNullable(value, Error)",
            "Turn nullable references/structs into Result<T> without manual null checks.",
            8)
    );

    public override async Task ProvideCompletionsAsync(CompletionContext context)
    {
        var document = context.Document;
        var position = context.Position;
        var cancellationToken = context.CancellationToken;

        var syntaxRoot = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (syntaxRoot == null) return;

        var token = syntaxRoot.FindToken(position);

        // Check if we're after a dot on a Result type
        if (!IsAfterResultTypeDot(token, position, document, cancellationToken))
            return;

        // Add our custom Result method completions
        foreach (var completion in ResultMethodCompletions) context.AddItem(completion);
    }

    private static bool IsAfterResultTypeDot(SyntaxToken token, int position, Document document, CancellationToken cancellationToken)
    {
        // Find the member access expression
        var memberAccess = token.Parent?.FirstAncestorOrSelf<MemberAccessExpressionSyntax>();
        if (memberAccess == null) return false;

        // Check if we're at the position right after the dot
        if (memberAccess.OperatorToken.Span.End != position) return false;

        // Get semantic model to check the type
        var semanticModel = document.GetSemanticModelAsync(cancellationToken).Result;
        if (semanticModel == null) return false;

        var symbolInfo = semanticModel.GetSymbolInfo(memberAccess.Expression);
        var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);

        var type = typeInfo.Type ?? symbolInfo.Symbol?.GetReturnType();
        if (type == null) return false;

        // Check if it's a Result<T> or Result type
        return ResultTypeFacts.IsResult(type);
    }

    private static CompletionItem CreateFunctionalMethodCompletion(
        string methodName,
        string description,
        string example,
        string detailedDescription,
        int priority) => CompletionItem.Create(
        methodName,
        sortText: $"{priority:D2}_{methodName}", // Ensure our methods appear first
        filterText: methodName,
        inlineDescription: description,
        properties: ImmutableDictionary<string, string>.Empty
            .Add("Example", example)
            .Add("DetailedDescription", detailedDescription)
            .Add("Category", "Result Functional Methods"),
        tags: ImmutableArray.Create("Method", "ResultPattern"),
        rules: CompletionItemRules.Default.WithMatchPriority(MatchPriority.Preselect)
    );

    public override Task<CompletionDescription?> GetDescriptionAsync(Document document, CompletionItem item, CancellationToken cancellationToken)
    {
        if (!item.Properties.TryGetValue("DetailedDescription", out var detailedDescription) ||
            !item.Properties.TryGetValue("Example", out var example))
            return Task.FromResult<CompletionDescription?>(CompletionDescription.Empty);

        var descriptionParts = ImmutableArray.Create(
            new TaggedText(TextTags.Text, detailedDescription),
            new TaggedText(TextTags.LineBreak, "\n\n"),
            new TaggedText(TextTags.Text, "Example: "),
            new TaggedText(TextTags.Text, example),
            new TaggedText(TextTags.LineBreak, "\n\n"),
            CreateBeforeAfterExample(item.DisplayText)
        ).ToBuilder();

        AddSnippetTemplate(descriptionParts, item.DisplayText);

        return Task.FromResult<CompletionDescription?>(CompletionDescription.Create(descriptionParts.ToImmutable()));
    }

    private static TaggedText CreateBeforeAfterExample(string methodName)
    {
        var beforeAfter = methodName switch
        {
            "Bind" => "Before: if (result.IsSuccess) { return NextStep(result.Value); } return result.Error;\nAfter: return result.Bind(NextStep);",
            "Map" =>
                "Before: if (result.IsSuccess) { return Result.Success(Transform(result.Value)); } return result.Error;\nAfter: return result.Map(Transform);",
            "Tap" => "Before: if (result.IsSuccess) { Logger.Log(result.Value); } return result;\nAfter: return result.Tap(Logger.Log);",
            "Ensure" =>
                "Before: if (result.IsSuccess && !IsValid(result.Value)) { return ValidationError; } return result;\nAfter: return result.Ensure(IsValid, ValidationError);",
            "Match" =>
                "Before: if (result.IsSuccess) { return ProcessSuccess(result.Value); } return ProcessError(result.Error);\nAfter: return result.Match(() => ProcessSuccess(result.Value), ProcessError);",
            "ToResult" =>
                "Before: return pipeline.Bind(_ => Result.Success());\nAfter: return pipeline.ToResult();",
            "EnsureAsync" =>
                "Before: var ok = await GuardAsync(); return ok ? Result.Success() : Result.Failure(error);\nAfter: return await ResultExtensions.EnsureAsync(GuardAsync, error);",
            "FromCondition" =>
                "Before: return isValid ? Result.Success() : Result.Failure(error);\nAfter: return ResultExtensions.FromCondition(isValid, error);",
            "FromNullable" =>
                "Before: if (value is null) return Result.Failure(error); return Result.Success(value);\nAfter: return ResultExtensions.FromNullable(value, error);",
            _ => ""
        };

        return new TaggedText(TextTags.Text, beforeAfter);
    }

    private static void AddSnippetTemplate(ImmutableArray<TaggedText>.Builder descriptionParts, string methodName)
    {
        var snippet = methodName switch
        {
            "Bind" => ".Bind(${1:value} => ${2:NextOperation(${1:value})})",
            "Map" => ".Map(${1:value} => ${2:TransformValue(${1:value})})",
            "Tap" => ".Tap(${1:value} => ${2:SideEffect(${1:value})})",
            "Ensure" => ".Ensure(${1:value} => ${2:value.IsValid}, ${3:ValidationError})",
            "Match" => ".Match(\n    ${1:() => SuccessValue},\n    ${2:error => FailureValue})",
            "ToResult" => ".ToResult()",
            "EnsureAsync" => "await ResultExtensions.EnsureAsync(${1:asyncPredicate}, ${2:Error})",
            "FromCondition" => "ResultExtensions.FromCondition(${1:condition}, ${2:Error})",
            "FromNullable" => "ResultExtensions.FromNullable(${1:value}, ${2:Error})",
            _ => ""
        };

        if (!string.IsNullOrEmpty(snippet))
        {
            descriptionParts.Add(new TaggedText(TextTags.LineBreak, "\n\n"));
            descriptionParts.Add(new TaggedText(TextTags.Text, "Code Template: "));
            descriptionParts.Add(new TaggedText(TextTags.Text, snippet));
        }
    }

    public override Task<CompletionChange> GetChangeAsync(Document document, CompletionItem item, char? commitKey,
        CancellationToken cancellationToken)
    {
        // For now, just insert the method name - IDE will handle parameter completion
        var change = CompletionChange.Create(new TextChange(item.Span, item.DisplayText));
        return Task.FromResult(change);
    }
}

// Extension method to help with type symbol analysis
internal static class SymbolExtensions
{
    public static ITypeSymbol? GetReturnType(this ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.ReturnType,
        IPropertySymbol property => property.Type,
        IFieldSymbol field => field.Type,
        ILocalSymbol local => local.Type,
        IParameterSymbol parameter => parameter.Type,
        _ => null
    };
}
