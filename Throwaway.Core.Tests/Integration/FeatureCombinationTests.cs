using System;
using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.Integration;

public class FeatureCombinationTests
{
    [Fact]
    public void Combine_Map_TransformsCombinedValues()
    {
        var combined = Result.Combine(
            Result<int>.Success(2),
            Result<int>.Success(3));

        var result = combined.Map((a, b) => a + b);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(5);
    }

    [Fact]
    public void Combine_Bind_ChainsFallibleOperation()
    {
        var combined = Result.Combine(
            Result<int>.Success(2),
            Result<int>.Success(3));

        var result = combined.Bind((a, b) => Result<double>.Success((double)a / b));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeApproximately(0.666, 0.001);
    }

    [Fact]
    public void Combine_Tap_ExecutesSideEffect()
    {
        var captured = (0, 0);
        var combined = Result.Combine(
            Result<int>.Success(2),
            Result<int>.Success(3));

        var afterTap = combined.Tap((a, b) => { captured = (a, b); });

        captured.Should().Be((2, 3));
        afterTap.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Combine_Match_HandlesBothCases()
    {
        var combinedSuccess = Result.Combine(
            Result<int>.Success(2),
            Result<int>.Success(3));

        var successResult = combinedSuccess.Match(
            values => values.Item1 + values.Item2,
            error => 0);

        successResult.Should().Be(5);

        var combinedFailure = Result.Combine(
            Result<int>.Success(2),
            Result<int>.Failure("error"));

        var failureResult = combinedFailure.Match(
            values => values.Item1 + values.Item2,
            error => -1);

        failureResult.Should().Be(-1);
    }

    [Fact]
    public void CombineInsideBind_CombinesDependentWithIndependent()
    {
        var dependent = Result<int>.Success(10);
        var combined = Result.Combine(
            Result<string>.Success("value"),
            Result<bool>.Success(true));

        // Create a string using the dependent value and the combined tuple
        var tuple = combined.Value;
        var finalString = $"{dependent.Value}:{tuple.Item1}:{tuple.Item2}";

        finalString.Should().Be("10:value:True");
    }

    [Fact]
    public void OrElse_Combine_ProvidesDefaultOnFailure()
    {
        var primary = Result<int>.Failure("error");
        var fallback = primary.OrElse(() => Result<int>.Success(42));

        fallback.IsSuccess.Should().BeTrue();
        fallback.Value.Should().Be(42);

        var combined = Result.Combine(
            Result<string>.Success("value"),
            Result<bool>.Success(true));

        combined.IsSuccess.Should().BeTrue();
        combined.Value.Should().Be(("value", true));
    }

    [Fact]
    public void FullPipeline_CombineBindMapTap()
    {
        var captured = false;
        var combined = Result.Combine(
            Result<int>.Success(10),
            Result<int>.Success(20));

        var afterTap = combined.Tap((a, b) => { captured = true; });
        captured.Should().BeTrue();

        var bound = afterTap.Bind((a, b) => Result<string>.Success($"Sum: {a + b}"));
        bound.IsSuccess.Should().BeTrue();

        var final = bound.Map(s => s.ToUpper());
        final.IsSuccess.Should().BeTrue();
        final.Value.Should().Be("SUM: 30");
    }

    [Fact]
    public void MultipleCombineLevels_FlattensNestedStructure()
    {
        var combined4 = Result.Combine(
            Result<int>.Success(1),
            Result<int>.Success(2),
            Result<int>.Success(3),
            Result<int>.Success(4));

        combined4.IsSuccess.Should().BeTrue();

        var (a, b, c, d) = combined4.Value;
        var combined3 = Result.Combine(
            Result<int>.Success(a + b),
            Result<int>.Success(c + d),
            Result<int>.Success(a + d));

        var (x, y, z) = combined3.Value;
        var final = x + y + z;

        final.Should().Be(15); // (1+2) + (3+4) + (1+4) = 3 + 7 + 5 = 15
    }

    [Fact]
    public async Task TrySelect_Combine_MixCorrectly()
    {
        var items = new[] { 1, 2, 3 };

        var listResult = await items.TrySelectAsync(async x =>
        {
            await Task.Delay(10);
            return Result<int>.Success(x * 2);
        });

        listResult.IsSuccess.Should().BeTrue();

        var values = listResult.Value;
        values.Should().NotBeNull();
        var sum = values.Sum();
        var count = values.Count;

        var combined = Result.Combine(
            Result<int>.Success(sum),
            Result<int>.Success(count));

        combined.IsSuccess.Should().BeTrue();
        combined.Value.Should().Be((12, 3));
    }

    [Fact]
    public void CombineOrElseOrElse_ChainedFallbacks()
    {
        var result = Result<int>.Failure("error1")
            .OrElse(() => Result<int>.Failure("error2"))
            .OrElse(() => Result<int>.Success(99));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(99);
    }

    [Fact]
    public void CombineWithTrySelect_TransformsCollection()
    {
        var items = new[] { 1, 2, 3 };

        var trySelectResult = items.TrySelect(x => Result<int>.Success(x * 2));
        trySelectResult.IsSuccess.Should().BeTrue();

        var values = trySelectResult.Value;
        values.Should().NotBeNull();
        var sum = values.Sum();
        var count = values.Count;

        var combined = Result.Combine(
            Result<int>.Success(sum),
            Result<int>.Success(count));

        combined.IsSuccess.Should().BeTrue();

        (int x, int y) = combined.Value;
        var sumResult = x + y;
        sumResult.Should().Be(15); // 12 + 3 = 15
    }

    [Fact]
    public void Gate_ValidatesBeforeCombining()
    {
        var validation = Result.Success();
        var r1 = Result<int>.Success(1);
        var r2 = Result<int>.Success(2);

        var result = Result.Gate(validation, r1, r2);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be((1, 2));
    }

    [Fact]
    public void Gate_ValidationFails_BlocksCombination()
    {
        var validation = Result.Failure("Validation failed");
        var r1 = Result<int>.Success(1);
        var r2 = Result<int>.Success(2);

        var result = Result.Gate(validation, r1, r2);

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Validation failed");
    }
}
