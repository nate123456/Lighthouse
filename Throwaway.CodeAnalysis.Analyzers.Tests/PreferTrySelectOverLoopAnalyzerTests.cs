using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferTrySelectOverLoopAnalyzerTests
{
    [Fact]
    public async Task Fires_OnExactThreeStatementPattern()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public T Value { get; init; }
        public Result<TOut> ConvertFailure<TOut>() => default;
        public static Result<T> Success(T value) => default;
    }
}
class Test
{
    Throwaway.Core.Result<int> Validate(string item) => default;

    Throwaway.Core.Result<System.Collections.Generic.List<int>> M()
    {
        var items = new[] { ""a"", ""b"" };
        var results = new System.Collections.Generic.List<int>();

        foreach (var item in items)
        {
            var result = Validate(item);
            if (result.IsFailure) return result.ConvertFailure<System.Collections.Generic.List<int>>();
            results.Add(result.Value);
        }

        return Throwaway.Core.Result<System.Collections.Generic.List<int>>.Success(results);
    }
}
";
        // foreach keyword on line 20
        var expected = new DiagnosticResult("THR0069", DiagnosticSeverity.Info)
            .WithSpan(21, 9, 21, 16);
        await AnalyzerTestHelper.CreateTest<PreferTrySelectOverLoopAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_FourStatements()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public T Value { get; init; }
        public Result<TOut> ConvertFailure<TOut>() => default;
    }
}
class Test
{
    Throwaway.Core.Result<int> Validate(string item) => default;

    Throwaway.Core.Result<int> M()
    {
        var items = new[] { ""a"", ""b"" };
        var results = new System.Collections.Generic.List<int>();

        foreach (var item in items)
        {
            var extra = 42;
            var result = Validate(item);
            if (result.IsFailure) return result.ConvertFailure<int>();
            results.Add(result.Value);
        }

        return default;
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferTrySelectOverLoopAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NoFailureGuard()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public T Value { get; init; }
    }
}
class Test
{
    Throwaway.Core.Result<int> Validate(string item) => default;

    void M()
    {
        var items = new[] { ""a"", ""b"" };
        var results = new System.Collections.Generic.List<int>();

        foreach (var item in items)
        {
            var result = Validate(item);
            var x = result.Value;
            results.Add(x);
        }
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferTrySelectOverLoopAnalyzer>(source)
            .RunAsync();
    }
}
