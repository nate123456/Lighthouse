using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.OrElse;

public class OrElseTests
{
    public class SyncResult_SyncFallback
    {
        [Fact]
        public void PrimarySuccess_ReturnsPrimary()
        {
            var primary = Result<int>.Success(42);
            var fallbackCalled = false;

            var result = primary.OrElse(() =>
            {
                fallbackCalled = true;
                return Result<int>.Success(0);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(42);
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public void PrimaryFailure_ReturnsFallback()
        {
            var primary = Result<int>.Failure("Primary error");

            var result = primary.OrElse(() => Result<int>.Success(99));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(99);
        }

        [Fact]
        public void PrimaryFailure_WithError_ReceivesError()
        {
            var primary = Result<int>.Failure("Primary error");
            Error? receivedError = null;

            var result = primary.OrElse(error =>
            {
                receivedError = error;
                return Result<int>.Success(99);
            });

            result.IsSuccess.Should().BeTrue();
            receivedError!.Message.Should().Be("Primary error");
        }

        [Fact]
        public void PrimarySuccess_WithError_DoesNotInvokeFallback()
        {
            var primary = Result<int>.Success(42);
            var invoked = false;

            var result = primary.OrElse(error =>
            {
                invoked = true;
                return Result<int>.Success(0);
            });

            invoked.Should().BeFalse();
            result.Value.Should().Be(42);
        }

        [Fact]
        public void FallbackAlsoFails_ReturnsFallbackError()
        {
            var primary = Result<int>.Failure("Primary error");

            var result = primary.OrElse(() => Result<int>.Failure("Fallback error"));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Fallback error");
        }
    }

    public class SyncResult_AsyncFallback
    {
        [Fact]
        public async Task PrimarySuccess_ReturnsPrimary()
        {
            var primary = Result<int>.Success(42);
            var fallbackCalled = false;

            var result = await primary.OrElseAsync(async () =>
            {
                await Task.Delay(10);
                fallbackCalled = true;
                return Result<int>.Success(0);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(42);
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public async Task PrimaryFailure_ReturnsFallback()
        {
            var primary = Result<int>.Failure("Primary error");

            var result = await primary.OrElseAsync(async () =>
            {
                await Task.Delay(10);
                return Result<int>.Success(99);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(99);
        }

        [Fact]
        public async Task PrimaryFailure_WithError_ReceivesError()
        {
            var primary = Result<int>.Failure("Primary error");
            Error? receivedError = null;

            var result = await primary.OrElseAsync(async error =>
            {
                await Task.Delay(10);
                receivedError = error;
                return Result<int>.Success(99);
            });

            result.IsSuccess.Should().BeTrue();
            receivedError!.Message.Should().Be("Primary error");
        }
    }

    public class AsyncResult_SyncFallback
    {
        [Fact]
        public async Task PrimarySuccess_ReturnsPrimary()
        {
            var primary = Task.FromResult(Result<int>.Success(42));
            var fallbackCalled = false;

            var result = await primary.OrElse(() =>
            {
                fallbackCalled = true;
                return Result<int>.Success(0);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(42);
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public async Task PrimaryFailure_ReturnsFallback()
        {
            var primary = Task.FromResult(Result<int>.Failure("Primary error"));

            var result = await primary.OrElse(() => Result<int>.Success(99));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(99);
        }

        [Fact]
        public async Task PrimaryFailure_WithError_ReceivesError()
        {
            var primary = Task.FromResult(Result<int>.Failure("Primary error"));
            Error? receivedError = null;

            var result = await primary.OrElse(error =>
            {
                receivedError = error;
                return Result<int>.Success(99);
            });

            result.IsSuccess.Should().BeTrue();
            receivedError!.Message.Should().Be("Primary error");
        }
    }

    public class AsyncResult_AsyncFallback
    {
        [Fact]
        public async Task PrimarySuccess_ReturnsPrimary()
        {
            var primary = Task.FromResult(Result<int>.Success(42));
            var fallbackCalled = false;

            var result = await primary.OrElse(async () =>
            {
                await Task.Delay(10);
                fallbackCalled = true;
                return Result<int>.Success(0);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(42);
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public async Task PrimaryFailure_ReturnsFallback()
        {
            var primary = Task.FromResult(Result<int>.Failure("Primary error"));

            var result = await primary.OrElse(async () =>
            {
                await Task.Delay(10);
                return Result<int>.Success(99);
            });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(99);
        }
    }

    public class NonGenericResult
    {
        [Fact]
        public void PrimarySuccess_ReturnsPrimary()
        {
            var primary = Result.Success();
            var fallbackCalled = false;

            var result = primary.OrElse(() =>
            {
                fallbackCalled = true;
                return Result.Success();
            });

            result.IsSuccess.Should().BeTrue();
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public void PrimaryFailure_ReturnsFallback()
        {
            var primary = Result.Failure("Primary error");

            var result = primary.OrElse(() => Result.Success());

            result.IsSuccess.Should().BeTrue();
        }

        [Fact]
        public async Task PrimarySuccess_AsyncFallback_ReturnsPrimary()
        {
            var primary = Result.Success();
            var fallbackCalled = false;

            var result = await primary.OrElseAsync(async () =>
            {
                await Task.Delay(10);
                fallbackCalled = true;
                return Result.Success();
            });

            result.IsSuccess.Should().BeTrue();
            fallbackCalled.Should().BeFalse();
        }

        [Fact]
        public async Task PrimaryFailure_AsyncFallback_ReturnsFallback()
        {
            var primary = Result.Failure("Primary error");

            var result = await primary.OrElseAsync(async () =>
            {
                await Task.Delay(10);
                return Result.Success();
            });

            result.IsSuccess.Should().BeTrue();
        }
    }

    public class ChainedOrElse
    {
        [Fact]
        public void FirstSuccess_AllFallbacksSkipped()
        {
            var result = Result<int>.Success(1)
                .OrElse(() => Result<int>.Success(2))
                .OrElse(() => Result<int>.Success(3));

            result.Value.Should().Be(1);
        }

        [Fact]
        public void FirstFails_SecondSuccess_ReturnsSecond()
        {
            var result = Result<int>.Failure("error1")
                .OrElse(() => Result<int>.Success(2))
                .OrElse(() => Result<int>.Success(3));

            result.Value.Should().Be(2);
        }

        [Fact]
        public void TwoFail_ThirdSuccess_ReturnsThird()
        {
            var result = Result<int>.Failure("error1")
                .OrElse(() => Result<int>.Failure("error2"))
                .OrElse(() => Result<int>.Success(3));

            result.Value.Should().Be(3);
        }

        [Fact]
        public void AllFail_ReturnsLastError()
        {
            var result = Result<int>.Failure("error1")
                .OrElse(() => Result<int>.Failure("error2"))
                .OrElse(() => Result<int>.Failure("error3"));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("error3");
        }
    }
}
