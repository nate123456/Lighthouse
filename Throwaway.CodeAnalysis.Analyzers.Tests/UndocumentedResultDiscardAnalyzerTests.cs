using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public class UndocumentedResultDiscardAnalyzerTests
{
    private static DiagnosticResult Diagnostic() =>
        new DiagnosticResult(UndocumentedResultDiscardAnalyzer.DiagnosticId, DiagnosticSeverity.Info);

    [Fact]
    public async Task Fires_OnDiscardWithoutTapError()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<int> GetResult() => Throwaway.Core.Result<int>.Success(42);

    void M()
    {
        {|#0:_ = GetResult()|};
    }
}";
        var expected = Diagnostic().WithLocation(0);
        await AnalyzerTestHelper.CreateTest<UndocumentedResultDiscardAnalyzer>(source, expected).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_WithTapError()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    Throwaway.Core.Result<int> GetResult() => Throwaway.Core.Result<int>.Success(42);

    void M()
    {
        _ = GetResult().TapError(e => System.Console.WriteLine(e));
    }
}";
        await AnalyzerTestHelper.CreateTest<UndocumentedResultDiscardAnalyzer>(source).RunAsync();
    }

    [Fact]
    public async Task NoDiagnostic_NonResultDiscard()
    {
        var source = AnalyzerTestHelper.ResultStub + @"
class Test
{
    void M()
    {
        _ = 42;
    }
}";
        await AnalyzerTestHelper.CreateTest<UndocumentedResultDiscardAnalyzer>(source).RunAsync();
    }
}
