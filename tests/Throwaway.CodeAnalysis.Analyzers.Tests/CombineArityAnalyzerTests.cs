using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class CombineArityAnalyzerTests
{
    [Fact]
    public async Task Fires_OnNestedCombineExceeding7()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T> { }
    public static class Result
    {
        public static Result<(T1, T2)> Combine<T1, T2>(
            Result<T1> r1, Result<T2> r2) => default;
        public static Result<(T1, T2, T3, T4)> Combine<T1, T2, T3, T4>(
            Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4) => default;
    }
}
class Test
{
    void M()
    {
        var r1 = default(Throwaway.Core.Result<int>);
        var r2 = default(Throwaway.Core.Result<int>);
        var r3 = default(Throwaway.Core.Result<int>);
        var r4 = default(Throwaway.Core.Result<int>);
        var r5 = default(Throwaway.Core.Result<int>);
        var r6 = default(Throwaway.Core.Result<int>);
        var r7 = default(Throwaway.Core.Result<int>);
        var r8 = default(Throwaway.Core.Result<int>);

        var combined = Throwaway.Core.Result.Combine(
            Throwaway.Core.Result.Combine(r1, r2, r3, r4),
            Throwaway.Core.Result.Combine(r5, r6, r7, r8));
    }
}
";
        // Outermost Combine on line 25
        var expected = new DiagnosticResult("THR0063", DiagnosticSeverity.Warning)
            .WithSpan(25, 24, 27, 59);
        await AnalyzerTestHelper.CreateTest<CombineArityAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_SingleCombineArity7()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T> { }
    public static class Result
    {
        public static Result<(T1, T2, T3, T4, T5, T6, T7)> Combine<T1, T2, T3, T4, T5, T6, T7>(
            Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4,
            Result<T5> r5, Result<T6> r6, Result<T7> r7) => default;
    }
}
class Test
{
    void M()
    {
        var r1 = default(Throwaway.Core.Result<int>);
        var r2 = default(Throwaway.Core.Result<int>);
        var r3 = default(Throwaway.Core.Result<int>);
        var r4 = default(Throwaway.Core.Result<int>);
        var r5 = default(Throwaway.Core.Result<int>);
        var r6 = default(Throwaway.Core.Result<int>);
        var r7 = default(Throwaway.Core.Result<int>);

        var combined = Throwaway.Core.Result.Combine(r1, r2, r3, r4, r5, r6, r7);
    }
}
";
        await AnalyzerTestHelper.CreateTest<CombineArityAnalyzer>(source)
            .RunAsync();
    }
}
