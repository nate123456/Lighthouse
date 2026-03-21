using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

public class MixedCombineTests
{
    public class SyncFirstAsyncSecond
    {
        [Fact]
        public async Task BothSuccess_ReturnsTuple()
        {
            var r1 = Result<int>.Success(1);
            var t2 = Task.FromResult(Result<string>.Success("hello"));

            var result = await ResultCombineExtensions.CombineAsync(r1, t2);

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello"));
        }

        [Fact]
        public async Task SyncFails_ReturnsSyncError()
        {
            var r1 = Result<int>.Failure("Sync error");
            var t2 = Task.FromResult(Result<string>.Success("hello"));

            var result = await ResultCombineExtensions.CombineAsync(r1, t2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Sync error");
        }

        [Fact]
        public async Task AsyncFails_ReturnsAsyncError()
        {
            var r1 = Result<int>.Success(1);
            var t2 = Task.FromResult(Result<string>.Failure("Async error"));

            var result = await ResultCombineExtensions.CombineAsync(r1, t2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Async error");
        }

        [Fact]
        public async Task BothFail_ReturnsSyncError()
        {
            var r1 = Result<int>.Failure("Sync error");
            var t2 = Task.FromResult(Result<string>.Failure("Async error"));

            var result = await ResultCombineExtensions.CombineAsync(r1, t2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Sync error");
        }
    }

    public class AsyncFirstSyncSecond
    {
        [Fact]
        public async Task BothSuccess_ReturnsTuple()
        {
            var t1 = Task.FromResult(Result<int>.Success(1));
            var r2 = Result<string>.Success("hello");

            var result = await ResultCombineExtensions.CombineAsync(t1, r2);

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello"));
        }

        [Fact]
        public async Task AsyncFails_ReturnsAsyncError()
        {
            var t1 = Task.FromResult(Result<int>.Failure("Async error"));
            var r2 = Result<string>.Success("hello");

            var result = await ResultCombineExtensions.CombineAsync(t1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Async error");
        }

        [Fact]
        public async Task SyncFails_ReturnsSyncError()
        {
            var t1 = Task.FromResult(Result<int>.Success(1));
            var r2 = Result<string>.Failure("Sync error");

            var result = await ResultCombineExtensions.CombineAsync(t1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Sync error");
        }

        [Fact]
        public async Task BothFail_ReturnsAsyncError()
        {
            var t1 = Task.FromResult(Result<int>.Failure("Async error"));
            var r2 = Result<string>.Failure("Sync error");

            var result = await ResultCombineExtensions.CombineAsync(t1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Async error");
        }
    }
}
