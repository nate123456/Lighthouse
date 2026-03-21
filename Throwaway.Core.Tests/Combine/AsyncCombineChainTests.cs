using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

/// <summary>
/// Tests that CombineAsync results can be chained with destructured Map/Bind/Tap
/// (the primary use case: CombineAsync(...).Map((a, b) => ...)).
/// </summary>
public class AsyncCombineChainTests
{
    [Fact]
    public async Task CombineAsync_Map_SyncLambda()
    {
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .Map((a, b) => a + b);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(5);
    }

    [Fact]
    public async Task CombineAsync_Map_AsyncLambda()
    {
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .Map(async (a, b) =>
            {
                await Task.Delay(10);
                return a + b;
            });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(5);
    }

    [Fact]
    public async Task CombineAsync_Bind_SyncLambda()
    {
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .Bind((a, b) => Result<int>.Success(a * b));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(6);
    }

    [Fact]
    public async Task CombineAsync_Bind_AsyncLambda()
    {
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .Bind(async (a, b) =>
            {
                await Task.Delay(10);
                return Result<int>.Success(a * b);
            });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(6);
    }

    [Fact]
    public async Task CombineAsync_Tap_SyncLambda()
    {
        var captured = (0, 0);
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .Tap((a, b) => { captured = (a, b); });

        result.IsSuccess.Should().BeTrue();
        captured.Should().Be((2, 3));
    }

    [Fact]
    public async Task CombineAsync_Tap_AsyncLambda()
    {
        var captured = (0, 0);
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(2)),
                Task.FromResult(Result<int>.Success(3)))
            .TapAsync(async (a, b) =>
            {
                await Task.Delay(10);
                captured = (a, b);
            });

        result.IsSuccess.Should().BeTrue();
        captured.Should().Be((2, 3));
    }

    [Fact]
    public async Task CombineAsync_Failure_SkipsMap()
    {
        var invoked = false;
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Failure("error")),
                Task.FromResult(Result<int>.Success(3)))
            .Map((a, b) => { invoked = true; return a + b; });

        result.IsFailure.Should().BeTrue();
        invoked.Should().BeFalse();
    }

    [Fact]
    public async Task CombineAsync_Arity3_Map()
    {
        var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("hello")),
                Task.FromResult(Result<bool>.Success(true)))
            .Map((a, b, c) => $"{a} {b} {c}");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("1 hello True");
    }
}
