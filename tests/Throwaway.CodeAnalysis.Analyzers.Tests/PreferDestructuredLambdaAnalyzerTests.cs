using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferDestructuredLambdaAnalyzerTests
{
    [Fact]
    public async Task Fires_OnTupleItemAccess()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    void M()
    {
        var r = default(Throwaway.Core.Result<(int, string)>);
        var mapped = r.Map(t => t.Item1);
    }
}
";
        // line 12: r.Map(t => t.Item1)
        var expected = new DiagnosticResult("THR0062", DiagnosticSeverity.Info)
            .WithSpan(13, 22, 13, 41);
        await AnalyzerTestHelper.CreateTest<PreferDestructuredLambdaAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_DestructuredLambda()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    void M()
    {
        var r = default(Throwaway.Core.Result<(int, string)>);
        var mapped = r.Map(t => t.ToString());
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferDestructuredLambdaAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NonTupleResult()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    void M()
    {
        var r = default(Throwaway.Core.Result<int>);
        var mapped = r.Map(x => x.ToString());
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferDestructuredLambdaAnalyzer>(source)
            .RunAsync();
    }
}
