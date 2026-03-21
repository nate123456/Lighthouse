using System;
using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

public class AsyncCombineTests
{
    public class Arity2
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("hello")));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello"));
        }

        [Fact]
        public async Task FirstFails_ReturnsFirstError()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Failure("First error")),
                Task.FromResult(Result<string>.Success("hello")));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public async Task SecondFails_ReturnsSecondError()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Failure("Second error")));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Second error");
        }

        [Fact]
        public async Task BothFail_ReturnsFirstError()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Failure("First error")),
                Task.FromResult(Result<string>.Failure("Second error")));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public async Task DelayedTasks_CompletesAfterAllFinish()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.Delay(50).ContinueWith(_ => Result<int>.Success(1)),
                Task.Delay(20).ContinueWith(_ => Result<string>.Success("hello")));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello"));
        }

        [Fact]
        public async Task DeterministicErrorOrdering_LeftmostWinsRegardlessOfCompletion()
        {
            // First task completes later but fails first in left-to-right check
            var t1 = Task.Delay(100).ContinueWith(_ => Result<int>.Failure("First error"));
            var t2 = Task.FromResult(Result<string>.Failure("Second error"));

            var result = await ResultCombineExtensions.CombineAsync(t1, t2);

            result.Error!.Message.Should().Be("First error");
        }
    }

    public class Arity3
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("hello")),
                Task.FromResult(Result<bool>.Success(true)));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello", true));
        }

        [Fact]
        public async Task MiddleFails_ReturnsMiddleError()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Failure("Middle error")),
                Task.FromResult(Result<bool>.Success(true)));

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Middle error");
        }
    }

    public class Arity4
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("a")),
                Task.FromResult(Result<bool>.Success(true)),
                Task.FromResult(Result<double>.Success(3.14)));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14));
        }
    }

    public class Arity5
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("a")),
                Task.FromResult(Result<bool>.Success(true)),
                Task.FromResult(Result<double>.Success(3.14)),
                Task.FromResult(Result<char>.Success('x')));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x'));
        }
    }

    public class Arity6
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("a")),
                Task.FromResult(Result<bool>.Success(true)),
                Task.FromResult(Result<double>.Success(3.14)),
                Task.FromResult(Result<char>.Success('x')),
                Task.FromResult(Result<byte>.Success(255)));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x', (byte)255));
        }
    }

    public class Arity7
    {
        [Fact]
        public async Task AllSuccess_ReturnsTupleOfValues()
        {
            var result = await ResultCombineExtensions.CombineAsync(
                Task.FromResult(Result<int>.Success(1)),
                Task.FromResult(Result<string>.Success("a")),
                Task.FromResult(Result<bool>.Success(true)),
                Task.FromResult(Result<double>.Success(3.14)),
                Task.FromResult(Result<char>.Success('x')),
                Task.FromResult(Result<byte>.Success(255)),
                Task.FromResult(Result<long>.Success(42L)));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x', (byte)255, 42L));
        }
    }
}
