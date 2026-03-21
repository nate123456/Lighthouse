using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Throwaway.CodeAnalysis.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UnsafeResultAccessCodeFixProvider))]
[Shared]
public class UnsafeResultAccessCodeFixProvider : CodeFixProvider
{
    private const string ConvertFailureNamespace = "Throwaway.Core.Extensions";

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.MinimallyQualifiedFormat;

    public sealed override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(
            UnsafeResultAccessAnalyzer.NullForgivingResultAccessId,
            UnsafeResultAccessAnalyzer.NullForgivingMemberAccessId,
            UnsafeResultAccessAnalyzer.UncheckedResultValueAccessId,
            UnsafeResultAccessAnalyzer.ManualErrorPropagationId);

    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root == null) return;

        foreach (var diagnostic in context.Diagnostics)
        {
            var diagnosticSpan = diagnostic.Location.SourceSpan;
            var node = root.FindNode(diagnosticSpan);

            switch (diagnostic.Id)
            {
                case UnsafeResultAccessAnalyzer.NullForgivingResultAccessId:
                    RegisterNullForgivingResultAccessFixes(context, root, node, diagnostic);
                    break;

                case UnsafeResultAccessAnalyzer.NullForgivingMemberAccessId:
                    RegisterNullForgivingMemberAccessFixes(context, root, node, diagnostic);
                    break;

                case UnsafeResultAccessAnalyzer.UncheckedResultValueAccessId:
                    RegisterUncheckedResultAccessFixes(context, root, node, diagnostic);
                    break;

                case UnsafeResultAccessAnalyzer.ManualErrorPropagationId:
                    RegisterManualErrorPropagationFix(context, root, node, diagnostic);
                    break;
            }
        }
    }

    private static void RegisterManualErrorPropagationFix(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not ExpressionSyntax errorExpression)
            return;

        var invocation = errorExpression.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (invocation is null)
            return;

        var action = CodeAction.Create(
            "Use ConvertFailure()",
            c => UseConvertFailureAsync(context.Document, invocation, errorExpression, c),
            "UseConvertFailure");

        context.RegisterCodeFix(action, diagnostic);
    }

    private static void RegisterNullForgivingResultAccessFixes(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not PostfixUnaryExpressionSyntax postfixExpression ||
            postfixExpression.Operand is not MemberAccessExpressionSyntax memberAccess)
            return;

        var memberName = memberAccess.Name.Identifier.ValueText;
        var resultExpression = memberAccess.Expression;

        if (memberName == "Value")
        {
            // Fix 1: Replace with GetValueOrThrow() (direct replacement)
            var getValueOrThrowAction = CodeAction.Create(
                "Use GetValueOrThrow()",
                c => ReplaceWithMethodCall(context.Document, root, postfixExpression, resultExpression, "GetValueOrThrow", c),
                "GetValueOrThrow");

            context.RegisterCodeFix(getValueOrThrowAction, diagnostic);

            var matchAction = CodeAction.Create(
                "Wrap with Match()",
                c => ReplaceValueAccessWithMatch(context.Document, root, postfixExpression, resultExpression, c),
                "WrapWithMatch");

            context.RegisterCodeFix(matchAction, diagnostic);
        }
        else if (memberName == "Error")
        {
            // Fix: Replace with GetErrorOrDefault()
            var getErrorOrDefaultAction = CodeAction.Create(
                "Use GetErrorOrDefault()",
                c => ReplaceWithMethodCall(context.Document, root, postfixExpression, resultExpression, "GetErrorOrDefault", c),
                "GetErrorOrDefault");

            context.RegisterCodeFix(getErrorOrDefaultAction, diagnostic);
        }
    }

    private static void RegisterNullForgivingMemberAccessFixes(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not PostfixUnaryExpressionSyntax postfixExpression ||
            postfixExpression.Operand is not ParenthesizedExpressionSyntax parenthesized ||
            parenthesized.Expression is not MemberAccessExpressionSyntax memberAccess)
            return;

        var memberName = memberAccess.Name.Identifier.ValueText;
        var resultExpression = memberAccess.Expression;

        if (memberName == "Value")
        {
            // Fix 1: Replace with GetValueOrThrow() (direct replacement)
            var getValueOrThrowAction = CodeAction.Create(
                "Use GetValueOrThrow()",
                c => ReplaceWithMethodCall(context.Document, root, postfixExpression, resultExpression, "GetValueOrThrow", c),
                "GetValueOrThrow");

            context.RegisterCodeFix(getValueOrThrowAction, diagnostic);

            var matchAction = CodeAction.Create(
                "Wrap with Match()",
                c => ReplaceValueAccessWithMatch(context.Document, root, postfixExpression, resultExpression, c),
                "WrapWithMatch");

            context.RegisterCodeFix(matchAction, diagnostic);
        }
        else if (memberName == "Error")
        {
            // Fix: Replace with GetErrorOrDefault()
            var getErrorOrDefaultAction = CodeAction.Create(
                "Use GetErrorOrDefault()",
                c => ReplaceWithMethodCall(context.Document, root, postfixExpression, resultExpression, "GetErrorOrDefault", c),
                "GetErrorOrDefault");

            context.RegisterCodeFix(getErrorOrDefaultAction, diagnostic);
        }
    }

    private static void RegisterUncheckedResultAccessFixes(CodeFixContext context, SyntaxNode root, SyntaxNode node, Diagnostic diagnostic)
    {
        if (node is not MemberAccessExpressionSyntax memberAccess)
            return;

        var memberName = memberAccess.Name.Identifier.ValueText;
        var resultExpression = memberAccess.Expression;

        if (memberName == "Value")
        {
            // Fix 1: Replace with GetValueOrThrow() (direct replacement)
            var getValueOrThrowAction = CodeAction.Create(
                "Use GetValueOrThrow()",
                c => ReplaceWithMethodCall(context.Document, root, memberAccess, resultExpression, "GetValueOrThrow", c),
                "GetValueOrThrow");

            context.RegisterCodeFix(getValueOrThrowAction, diagnostic);

            var matchAction = CodeAction.Create(
                "Wrap with Match()",
                c => ReplaceValueAccessWithMatch(context.Document, root, memberAccess, resultExpression, c),
                "WrapWithMatch");

            context.RegisterCodeFix(matchAction, diagnostic);
        }
        else if (memberName == "Error")
        {
            // Fix 1: Replace with GetErrorOrDefault()
            var getErrorOrDefaultAction = CodeAction.Create(
                "Use GetErrorOrDefault()",
                c => ReplaceWithMethodCall(context.Document, root, memberAccess, resultExpression, "GetErrorOrDefault", c),
                "GetErrorOrDefault");

            context.RegisterCodeFix(getErrorOrDefaultAction, diagnostic);

            // Fix 2: Add IsFailure check
            var addCheckAction = CodeAction.Create(
                "Add IsFailure check",
                c => AddSafetyCheck(context.Document, root, memberAccess, "IsFailure", c),
                "AddIsFailureCheck");

            context.RegisterCodeFix(addCheckAction, diagnostic);
        }
    }

    private static Task<Document> ReplaceWithMethodCall(
        Document document,
        SyntaxNode root,
        SyntaxNode nodeToReplace,
        ExpressionSyntax resultExpression,
        string methodName,
        CancellationToken cancellationToken)
    {
        var methodCall = SyntaxFactory.InvocationExpression(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                resultExpression,
                SyntaxFactory.IdentifierName(methodName)));

        var newRoot = root.ReplaceNode(nodeToReplace, methodCall);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static Task<Document> AddSafetyCheck(
        Document document,
        SyntaxNode root,
        MemberAccessExpressionSyntax memberAccess,
        string checkProperty,
        CancellationToken cancellationToken)
    {
        // Find the statement containing the member access
        var statement = memberAccess.FirstAncestorOrSelf<StatementSyntax>();
        if (statement == null)
            return Task.FromResult(document);

        // Create the safety check condition
        var condition = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            memberAccess.Expression,
            SyntaxFactory.IdentifierName(checkProperty));

        // Create the if statement wrapping the original statement
        var ifStatement = SyntaxFactory.IfStatement(
            condition,
            SyntaxFactory.Block(statement));

        var newRoot = root.ReplaceNode(statement, ifStatement);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static Task<Document> ReplaceWithMatchPattern(
        Document document,
        SyntaxNode root,
        SyntaxNode nodeToReplace,
        ExpressionSyntax resultExpression,
        CancellationToken cancellationToken)
    {
        // Replace with: result.Match(() => result.Value, error => handleError(error))
        var matchCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    resultExpression,
                    SyntaxFactory.IdentifierName("Match")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(
                    [
                        SyntaxFactory.Argument(
                            SyntaxFactory.SimpleLambdaExpression(
                                SyntaxFactory.Parameter(SyntaxFactory.Identifier("value")),
                                SyntaxFactory.IdentifierName("value"))),
                        SyntaxFactory.Argument(
                            SyntaxFactory.SimpleLambdaExpression(
                                SyntaxFactory.Parameter(SyntaxFactory.Identifier("error")),
                                SyntaxFactory.InvocationExpression(
                                        SyntaxFactory.IdentifierName("HandleError"))
                                    .WithArgumentList(
                                        SyntaxFactory.ArgumentList(
                                            SyntaxFactory.SingletonSeparatedList(
                                                SyntaxFactory.Argument(SyntaxFactory.IdentifierName("error")))))))
                    ])));

        var newRoot = root.ReplaceNode(nodeToReplace, matchCall);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static Task<Document> ReplaceValueAccessWithMatch(
        Document document,
        SyntaxNode root,
        SyntaxNode nodeToReplace,
        ExpressionSyntax resultExpression,
        CancellationToken cancellationToken)
    {
        var matchCall = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    resultExpression,
                    SyntaxFactory.IdentifierName("Match")))
            .WithArgumentList(
                SyntaxFactory.ArgumentList(
                    SyntaxFactory.SeparatedList(
                    [
                        SyntaxFactory.Argument(
                            SyntaxFactory.SimpleLambdaExpression(
                                SyntaxFactory.Parameter(SyntaxFactory.Identifier("value")),
                                SyntaxFactory.IdentifierName("value"))),
                        SyntaxFactory.Argument(
                            SyntaxFactory.SimpleLambdaExpression(
                                SyntaxFactory.Parameter(SyntaxFactory.Identifier("error")),
                                SyntaxFactory.ThrowExpression(
                                    SyntaxFactory.ObjectCreationExpression(
                                            SyntaxFactory.ParseTypeName("Throwaway.Core.InvalidResultAccessException"))
                                        .WithArgumentList(
                                            SyntaxFactory.ArgumentList(
                                                SyntaxFactory.SingletonSeparatedList(
                                                    SyntaxFactory.Argument(
                                                        SyntaxFactory.IdentifierName("error"))))))))
                    ])));

        var newRoot = root.ReplaceNode(nodeToReplace, matchCall);
        return Task.FromResult(document.WithSyntaxRoot(newRoot));
    }

    private static Task<Document> ReplaceWithEarlyReturn(
        Document document,
        SyntaxNode root,
        SyntaxNode nodeToReplace,
        ExpressionSyntax resultExpression,
        CancellationToken cancellationToken)
    {
        // Find the method or block containing this expression
        var statement = nodeToReplace.FirstAncestorOrSelf<StatementSyntax>();
        if (statement == null)
            return Task.FromResult(document);

        // Create: if (result.IsFailure) return result.Error;
        var earlyReturnCheck = SyntaxFactory.IfStatement(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                resultExpression,
                SyntaxFactory.IdentifierName("IsFailure")),
            SyntaxFactory.ReturnStatement(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    resultExpression,
                    SyntaxFactory.IdentifierName("Error"))));

        // Replace the original access with just the value (since we've guaranteed success)
        var valueAccess = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            resultExpression,
            SyntaxFactory.IdentifierName("Value"));

        var block = statement.FirstAncestorOrSelf<BlockSyntax>();
        if (block != null)
        {
            var statementIndex = block.Statements.IndexOf(statement);
            var newStatements = block.Statements.Insert(statementIndex, earlyReturnCheck);
            var newStatement = statement.ReplaceNode(nodeToReplace, valueAccess);
            newStatements = newStatements.Replace(statement, newStatement);
            var newBlock = block.WithStatements(newStatements);
            var newRoot = root.ReplaceNode(block, newBlock);
            return Task.FromResult(document.WithSyntaxRoot(newRoot));
        }

        var newRoot2 = root.ReplaceNode(nodeToReplace, valueAccess);
        return Task.FromResult(document.WithSyntaxRoot(newRoot2));
    }

    private static async Task<Document> UseConvertFailureAsync(
        Document document,
        InvocationExpressionSyntax failureInvocation,
        ExpressionSyntax errorExpression,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel is null)
            return document;

        var sourceExpression = ExtractResultExpression(errorExpression);
        if (sourceExpression is null)
            return document;

        if (semanticModel.GetSymbolInfo(failureInvocation, cancellationToken).Symbol is not IMethodSymbol failureMethod)
            return document;

        var convertCall = CreateConvertFailureInvocation(sourceExpression, failureMethod, semanticModel, cancellationToken);
        if (convertCall is null)
            return document;

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is not CompilationUnitSyntax compilationUnit)
            return document;

        var updatedRoot = compilationUnit.ReplaceNode(failureInvocation, convertCall.WithTriviaFrom(failureInvocation));
        updatedRoot = AddExtensionsUsingIfMissing(updatedRoot);

        return document.WithSyntaxRoot(updatedRoot);
    }

    private static ExpressionSyntax? ExtractResultExpression(ExpressionSyntax errorExpression)
    {
        var unwrapped = errorExpression is PostfixUnaryExpressionSyntax postfix &&
                        postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression)
            ? postfix.Operand
            : errorExpression;

        return unwrapped switch
        {
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Error" } member => member.Expression,
            _ => null
        };
    }

    private static ExpressionSyntax? CreateConvertFailureInvocation(
        ExpressionSyntax sourceExpression,
        IMethodSymbol failureMethod,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (failureMethod.ContainingType is not INamedTypeSymbol targetResultType)
            return null;

        SimpleNameSyntax methodName;
        if (targetResultType.TypeArguments.Length == 1)
        {
            var targetType = CreateTypeSyntax(targetResultType.TypeArguments[0]);
            methodName = SyntaxFactory.GenericName("ConvertFailure")
                .WithTypeArgumentList(
                    SyntaxFactory.TypeArgumentList(
                        SyntaxFactory.SingletonSeparatedList(targetType)));
        }
        else
        {
            methodName = SyntaxFactory.IdentifierName("ConvertFailure");
        }

        var memberAccess = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            sourceExpression.WithoutTrivia(),
            methodName);

        return SyntaxFactory.InvocationExpression(memberAccess);
    }

    private static TypeSyntax CreateTypeSyntax(ITypeSymbol symbol)
        => SyntaxFactory.ParseTypeName(symbol.ToDisplayString(TypeFormat));

    private static CompilationUnitSyntax AddExtensionsUsingIfMissing(CompilationUnitSyntax root)
    {
        if (root.Usings.Any(u => string.Equals(u.Name?.ToString(), ConvertFailureNamespace, StringComparison.Ordinal)))
            return root;

        var usingDirective = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ConvertFailureNamespace))
            .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed);

        return root.AddUsings(usingDirective);
    }
}
