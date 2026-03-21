using System;
using Microsoft.CodeAnalysis;

namespace Throwaway.CodeAnalysis.Analyzers;

internal static class ResultTypeFacts
{
    private static readonly SymbolDisplayFormat DisplayFormat = SymbolDisplayFormat.CSharpErrorMessageFormat;

    public static bool IsResult(ITypeSymbol? type)
    {
        if (type == null) return false;

        if (type is INamedTypeSymbol named)
        {
            if (IsTaskLike(named)) return IsResult(named.TypeArguments[0]);

            var definitionDisplay = named.OriginalDefinition.ToDisplayString(DisplayFormat);
            if (MatchesResultDefinition(definitionDisplay)) return true;
        }

        var display = type.ToDisplayString(DisplayFormat);
        return MatchesResultDisplay(display);
    }

    private static bool IsTaskLike(INamedTypeSymbol symbol)
    {
        if (symbol.TypeArguments.Length != 1) return false;
        var ns = symbol.ContainingNamespace?.ToDisplayString(DisplayFormat);
        return ns == "System.Threading.Tasks" && (symbol.Name == "Task" || symbol.Name == "ValueTask");
    }

    private static bool MatchesResultDefinition(string display) => display switch
    {
        "Throwaway.Core.Result" => true,
        "Throwaway.Core.Result<T>" => true,
        "global::Throwaway.Core.Result" => true,
        "global::Throwaway.Core.Result<T>" => true,
        _ => false
    };

    private static bool MatchesResultDisplay(string display) =>
        MatchesResultDefinition(display) ||
        display.StartsWith("Throwaway.Core.Result<", StringComparison.Ordinal) ||
        display.StartsWith("global::Throwaway.Core.Result<", StringComparison.Ordinal);
}
