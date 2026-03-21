using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.AsTask;

public class AsTaskTests
{
    [Fact]
    public async Task GenericSuccess_WrapsInCompletedTask()
    {
        var result = Result<int>.Success(42);

        var task = result.AsTask();

        task.IsCompleted.Should().BeTrue();
        var awaited = await task;
        awaited.IsSuccess.Should().BeTrue();
        awaited.Value.Should().Be(42);
    }

    [Fact]
    public async Task GenericFailure_WrapsInCompletedTask()
    {
        var result = Result<int>.Failure("error");

        var task = result.AsTask();

        task.IsCompleted.Should().BeTrue();
        var awaited = await task;
        awaited.IsFailure.Should().BeTrue();
        awaited.Error!.Message.Should().Be("error");
    }

    [Fact]
    public async Task NonGenericSuccess_WrapsInCompletedTask()
    {
        var result = Result.Success();

        var task = result.AsTask();

        task.IsCompleted.Should().BeTrue();
        var awaited = await task;
        awaited.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task NonGenericFailure_WrapsInCompletedTask()
    {
        var result = Result.Failure("error");

        var task = result.AsTask();

        task.IsCompleted.Should().BeTrue();
        var awaited = await task;
        awaited.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task AsTask_UsableInCombineAsync()
    {
        var syncResult = Result<int>.Success(1);
        var asyncResult = Task.FromResult(Result<string>.Success("hello"));
        var anotherSync = Result<bool>.Success(true);

        var result = await ResultCombineExtensions.CombineAsync(
            syncResult.AsTask(),
            asyncResult,
            anotherSync.AsTask());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be((1, "hello", true));
    }
}
