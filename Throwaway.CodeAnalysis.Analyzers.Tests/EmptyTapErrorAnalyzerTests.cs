using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class EmptyTapErrorAnalyzerTests
{
    private static DiagnosticResult Diagnostic() =>
        new DiagnosticResult(EmptyTapErrorAnalyzer.DiagnosticId, DiagnosticSeverity.Warning);

    [Fact]
    public async Task Fires_OnEmptyLambdaBody()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(1);
        {|#0:result.TapError(error => { })|};
    }
}";
        var expected = Diagnostic().WithLocation(0);
        await AnalyzerTestHelper.CreateTest<EmptyTapErrorAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task Fires_OnDiscardLambda()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(1);
        {|#0:result.TapError(_ => { })|};
    }
}";
        var expected = Diagnostic().WithLocation(0);
        await AnalyzerTestHelper.CreateTest<EmptyTapErrorAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_WithLogic()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(1);
        result.TapError(error => { System.Console.WriteLine(error); });
    }
}";
        await AnalyzerTestHelper.CreateTest<EmptyTapErrorAnalyzer>(source).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_ExpressionLambda()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(1);
        result.TapError(error => System.Console.WriteLine(error));
    }
}";
        await AnalyzerTestHelper.CreateTest<EmptyTapErrorAnalyzer>(source).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NotTapError()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(1);
        result.Tap(v => { });
    }
}";
        await AnalyzerTestHelper.CreateTest<EmptyTapErrorAnalyzer>(source).RunAsync();
    }
}
