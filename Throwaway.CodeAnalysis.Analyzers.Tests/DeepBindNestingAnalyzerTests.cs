using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class DeepBindNestingAnalyzerTests
{
    private static DiagnosticResult Diagnostic() =>
        new DiagnosticResult(DeepBindNestingAnalyzer.DiagnosticId, DiagnosticSeverity.Info);

    [Fact]
    public async Task Fires_OnFiveLevelBind()
    {
        // Use block lambdas to make nesting structure unambiguous
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<int> GetResult() => Throwaway.Core.Result<int>.Success(1);

    void M()
    {
        var result = {|#0:GetResult().Bind(a =>
        {
            return GetResult().Bind(b =>
            {
                return GetResult().Bind(c =>
                {
                    return GetResult().Bind(d =>
                    {
                        return GetResult().Bind(e =>
                        {
                            return Throwaway.Core.Result<int>.Success(a);
                        });
                    });
                });
            });
        })|};
    }
}";
        var expected = Diagnostic()
            .WithLocation(0)
            .WithArguments("5");
        await AnalyzerTestHelper.CreateTest<DeepBindNestingAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_ThreeLevel()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<int> GetResult() => Throwaway.Core.Result<int>.Success(1);

    void M()
    {
        var result = GetResult().Bind(a =>
        {
            return GetResult().Bind(b =>
            {
                return GetResult().Bind(c =>
                {
                    return Throwaway.Core.Result<int>.Success(a);
                });
            });
        });
    }
}";
        await AnalyzerTestHelper.CreateTest<DeepBindNestingAnalyzer>(source).RunAsync();
    }
}
