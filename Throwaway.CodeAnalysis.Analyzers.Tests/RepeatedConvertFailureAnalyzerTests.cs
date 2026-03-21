using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class RepeatedConvertFailureAnalyzerTests
{
    private static DiagnosticResult Diagnostic() =>
        new DiagnosticResult(RepeatedConvertFailureAnalyzer.DiagnosticId, DiagnosticSeverity.Info);

    [Fact]
    public async Task Fires_WithThreeConvertFailureCalls()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<string> {|#0:M|}()
    {
        var a = Throwaway.Core.Result<int>.Success(1).ConvertFailure<string>();
        var b = Throwaway.Core.Result<int>.Success(2).ConvertFailure<string>();
        var c = Throwaway.Core.Result<int>.Success(3).ConvertFailure<string>();
        return Throwaway.Core.Result<string>.Success(""ok"");
    }
}";
        var expected = Diagnostic()
            .WithLocation(0)
            .WithArguments("M", 3);
        await AnalyzerTestHelper.CreateTest<RepeatedConvertFailureAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_WithTwoCalls()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<string> M()
    {
        var a = Throwaway.Core.Result<int>.Success(1).ConvertFailure<string>();
        var b = Throwaway.Core.Result<int>.Success(2).ConvertFailure<string>();
        return Throwaway.Core.Result<string>.Success(""ok"");
    }
}";
        await AnalyzerTestHelper.CreateTest<RepeatedConvertFailureAnalyzer>(source).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_WithOneCall()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<string> M()
    {
        var a = Throwaway.Core.Result<int>.Success(1).ConvertFailure<string>();
        return Throwaway.Core.Result<string>.Success(""ok"");
    }
}";
        await AnalyzerTestHelper.CreateTest<RepeatedConvertFailureAnalyzer>(source).RunAsync();
    }
}
