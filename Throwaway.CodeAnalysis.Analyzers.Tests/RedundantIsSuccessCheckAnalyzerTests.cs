using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class RedundantIsSuccessCheckAnalyzerTests
{
    private static DiagnosticResult Diagnostic() =>
        new DiagnosticResult(RedundantIsSuccessCheckAnalyzer.DiagnosticId, DiagnosticSeverity.Info);

    [Fact]
    public async Task Fires_OnIsSuccessGuardWithValueAccess()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(42);
        {|#0:if|} (result.IsSuccess)
        {
            var x = result.Value;
        }
    }
}";
        var expected = Diagnostic().WithLocation(0);
        await AnalyzerTestHelper.CreateTest<RedundantIsSuccessCheckAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NoValueAccess()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        var result = Throwaway.Core.Result<int>.Success(42);
        if (result.IsSuccess)
        {
            System.Console.WriteLine(""success"");
        }
    }
}";
        await AnalyzerTestHelper.CreateTest<RedundantIsSuccessCheckAnalyzer>(source).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NonResultType()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Wrapper
{
    public bool IsSuccess { get; set; }
    public int Value { get; set; }
}

class Test
{
    void M()
    {
        var someObj = new Wrapper();
        if (someObj.IsSuccess)
        {
            var x = someObj.Value;
        }
    }
}";
        await AnalyzerTestHelper.CreateTest<RedundantIsSuccessCheckAnalyzer>(source).RunAsync();
    }
}
