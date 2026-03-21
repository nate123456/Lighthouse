using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferCombineOverTupleAssemblyAnalyzerTests
{
    [Fact]
    public async Task Fires_OnBindMapTupleAssembly()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    void M()
    {
        var a = default(Throwaway.Core.Result<int>);
        var b = default(Throwaway.Core.Result<string>);
        var r = a.Bind(x => b.Map(y => (x, y)));
    }
}
";
        // line 14: a.Bind(x => b.Map(y => (x, y)))
        var expected = new DiagnosticResult("THR0071", DiagnosticSeverity.Info)
            .WithSpan(15, 17, 15, 48);
        await AnalyzerTestHelper.CreateTest<PreferCombineOverTupleAssemblyAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_DependentMap()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> F(int x) => default;

    void M()
    {
        var a = default(Throwaway.Core.Result<int>);
        var r = a.Bind(x => F(x).Map(y => (x, y)));
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverTupleAssemblyAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NonTupleMap()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
        public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
    }
}
class Test
{
    void M()
    {
        var a = default(Throwaway.Core.Result<int>);
        var b = default(Throwaway.Core.Result<int>);
        var r = a.Bind(x => b.Map(y => y + 1));
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverTupleAssemblyAnalyzer>(source)
            .RunAsync();
    }
}
