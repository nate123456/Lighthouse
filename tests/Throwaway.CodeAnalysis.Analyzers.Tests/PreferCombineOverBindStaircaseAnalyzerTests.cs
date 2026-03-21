using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class PreferCombineOverBindStaircaseAnalyzerTests
{
    [Fact]
    public async Task Fires_OnIndependentBindStaircase()
    {
        // The outer .Bind fires because IndependentOp() doesn't reference lambda param 'a'
        // The inner .Bind's lambda body GetImmediateExpression returns Use(a,b) which is the whole
        // invocation (no further chain), and Use references 'a', so inner Bind does NOT fire.
        // BUT the outer Bind: lambda body is IndependentOp().Bind(b => Use(a, b))
        // GetImmediateExpression sees the .Bind chain, returns receiver = IndependentOp()
        // IndependentOp() does NOT reference 'a' => fires on the outer Bind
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
    Throwaway.Core.Result<string> Use(int a, int b) => default;
    Throwaway.Core.Result<int> IndependentOp() => default;

    void M()
    {
        var x = default(Throwaway.Core.Result<int>);
        var r = x.Bind(a => IndependentOp().Bind(b => Use(a, b)));
    }
}
";
        // line 17, the outer .Bind call: x.Bind(a => IndependentOp().Bind(b => Use(a, b)))
        var expected = new DiagnosticResult("THR0060", DiagnosticSeverity.Info)
            .WithSpan(17, 17, 17, 66);
        await AnalyzerTestHelper.CreateTest<PreferCombineOverBindStaircaseAnalyzer>(source, expected)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_DependentBind()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> Use(int a, int b) => default;
    Throwaway.Core.Result<int> DependentOp(int a) => default;

    void M()
    {
        var x = default(Throwaway.Core.Result<int>);
        var r = x.Bind(a => DependentOp(a).Bind(b => Use(a, b)));
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverBindStaircaseAnalyzer>(source)
            .RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_SingleBind()
    {
        var source = @"namespace Throwaway.Core
{
    public readonly record struct Result<T>
    {
        public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
    }
}
class Test
{
    Throwaway.Core.Result<string> Transform(int a) => default;

    void M()
    {
        var x = default(Throwaway.Core.Result<int>);
        var r = x.Bind(a => Transform(a));
    }
}
";
        await AnalyzerTestHelper.CreateTest<PreferCombineOverBindStaircaseAnalyzer>(source)
            .RunAsync();
    }
}
