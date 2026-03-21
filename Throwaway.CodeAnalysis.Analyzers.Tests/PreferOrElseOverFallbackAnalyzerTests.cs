using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferOrElseOverFallbackAnalyzerTests
{
    [Fact]
    public async Task Fires_OnIsFailureReassignment()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
    }
}
class Test
{
    Throwaway.Core.Result<int> Fallback() => default;

    void M()
    {
        var result = default(Throwaway.Core.Result<int>);
        if (result.IsFailure) result = Fallback();
    }
}
";
        // if statement on line 15
        var expected = new DiagnosticResult("THR0070", DiagnosticSeverity.Info)
            .WithSpan(16, 9, 16, 51);
        await AnalyzerTestHelper.CreateTest<PreferOrElseOverFallbackAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_WithElseClause()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
    }
}
class Test
{
    Throwaway.Core.Result<int> Fallback() => default;

    void M()
    {
        var result = default(Throwaway.Core.Result<int>);
        if (result.IsFailure) result = Fallback(); else result = default;
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferOrElseOverFallbackAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_DifferentVariable()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
    }
}
class Test
{
    Throwaway.Core.Result<int> Fallback() => default;

    void M()
    {
        var result = default(Throwaway.Core.Result<int>);
        var other = default(Throwaway.Core.Result<int>);
        if (result.IsFailure) other = Fallback();
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferOrElseOverFallbackAnalyzer>(source)
            .RunAsync();
    }
}
