using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferCombineOverSequentialGuardsAnalyzerTests
{
    [Fact]
    public async Task Fires_OnTwoConsecutiveGuards()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public Result<TOut> ConvertFailure<TOut>() => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> M()
    {
        var r1 = default(Throwaway.Core.Result<int>);
        var r2 = default(Throwaway.Core.Result<int>);

        if (r1.IsFailure) return r1.ConvertFailure<string>();
        if (r2.IsFailure) return r2.ConvertFailure<string>();

        return default;
    }
}
";
        // line 18: first if statement
        var expected = new DiagnosticResult("THR0061", DiagnosticSeverity.Info)
            .WithSpan(17, 9, 17, 62);
        await AnalyzerTestHelper.CreateTest<PreferCombineOverSequentialGuardsAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_SingleGuard()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public Result<TOut> ConvertFailure<TOut>() => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> M()
    {
        var r1 = default(Throwaway.Core.Result<int>);

        if (r1.IsFailure) return r1.ConvertFailure<string>();

        return default;
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverSequentialGuardsAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_InsideForEach()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public bool IsSuccess { get; init; }
        public bool IsFailure => !IsSuccess;
        public Result<TOut> ConvertFailure<TOut>() => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> M()
    {
        var items = new int[] { 1, 2 };
        foreach (var item in items)
        {
            var r1 = default(Throwaway.Core.Result<int>);
            var r2 = default(Throwaway.Core.Result<int>);

            if (r1.IsFailure) return r1.ConvertFailure<string>();
            if (r2.IsFailure) return r2.ConvertFailure<string>();
        }

        return default;
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverSequentialGuardsAnalyzer>(source)
            .RunAsync();
    }
}
