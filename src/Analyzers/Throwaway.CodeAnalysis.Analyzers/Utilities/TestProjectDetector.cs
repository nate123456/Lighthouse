using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Throwaway.CodeAnalysis.Analyzers;

internal static class TestProjectDetector
{
    private const string IsTestProjectOption = "build_property.IsTestProject";
    private const string TestSentinelSuffix = ".throwaway-testproject";

    public static bool IsTestProject(this SyntaxNodeAnalysisContext context)
    {
        return context.Options.IsTestProject(context.Node.SyntaxTree, context.Compilation);
    }

    public static bool IsTestProject(this AnalyzerOptions options, SyntaxTree? tree, Compilation? compilation)
    {
        // File path-based detection (works even when IsTestProject=false)
        if (tree != null && tree.FilePath != null)
        {
            var filePath = tree.FilePath;
            // Check for test-related directories or file patterns
            if (filePath.Contains("/Test/", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("\\Test\\", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("/Testing/", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("\\Testing\\", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("/Spec/", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("\\Spec\\", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("/Tests/", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains("\\Tests\\", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains(".Test.", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains(".Tests.", StringComparison.OrdinalIgnoreCase) ||
                filePath.Contains(".Testing.", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (tree != null)
        {
            var perTreeOptions = options.AnalyzerConfigOptionsProvider.GetOptions(tree);
            if (TryReadFlag(perTreeOptions, out var value) && value)
                return true;
        }

        var globalOptions = options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (TryReadFlag(globalOptions, out var globalValue) && globalValue)
            return true;

        if (options.AdditionalFiles.Any(file => file.Path.EndsWith(TestSentinelSuffix, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (compilation != null)
        {
            if (compilation.AssemblyName is { } assemblyName)
            {
                if (assemblyName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase) ||
                    assemblyName.IndexOf(".Tests.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    assemblyName.EndsWith(".Testing", StringComparison.OrdinalIgnoreCase) ||
                    assemblyName.IndexOf(".Testing.", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            if (compilation.Assembly.GetAttributes().Any(attr =>
                    attr.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
                    attr.ConstructorArguments.Length == 2 &&
                    attr.ConstructorArguments[0].Value?.ToString() == "IsTestProject" &&
                    string.Equals(attr.ConstructorArguments[1].Value?.ToString(), "true", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryReadFlag(AnalyzerConfigOptions options, out bool value)
    {
        value = false;
        if (!options.TryGetValue(IsTestProjectOption, out var raw))
            return false;

        return bool.TryParse(raw, out value);
    }
}
