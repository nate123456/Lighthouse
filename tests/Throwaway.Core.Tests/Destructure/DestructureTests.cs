using System.Threading.Tasks;
using FluentAssertions;
using Throwaway.Core;
using Throwaway.Core.Extensions;
using Xunit;

namespace Throwaway.Core.Tests.Destructure;

public class DestructureTests
{
    public class Map
    {
        [Fact]
        public void Map_TwoParameters_ReceivesValuesInOrder()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .Map((a, b) => $"{b} {a}");

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1");
        }

        [Fact]
        public void Map_ThreeParameters_ReceivesValuesInOrder()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"),
                Result<bool>.Success(true))
                .Map((a, b, c) => $"{b} {a} {c}");

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1 True");
        }

        [Fact]
        public void Map_OnFailure_DoesNotInvokeLambda()
        {
            var invoked = false;
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Failure("error"))
                .Map((a, b) => { invoked = true; return "x"; });

            invoked.Should().BeFalse();
            result.IsFailure.Should().BeTrue();
        }

        [Fact]
        public async Task MapAsync_TwoParameters_ReceivesValuesInOrder()
        {
            var result = await Task.FromResult(Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello")))
                .Map(async (a, b) => { await Task.Delay(10); return $"{b} {a}"; });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1");
        }
    }

    public class Bind
    {
        [Fact]
        public void Bind_TwoParameters_ReceivesValuesInOrder()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .Bind((a, b) => Result<string>.Success($"{b} {a}"));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1");
        }

        [Fact]
        public void Bind_ThreeParameters_ReceivesValuesInOrder()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"),
                Result<bool>.Success(true))
                .Bind((a, b, c) => Result<string>.Success($"{b} {a} {c}"));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1 True");
        }

        [Fact]
        public void Bind_OnFailure_DoesNotInvokeLambda()
        {
            var invoked = false;
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Failure("error"))
                .Bind((a, b) => { invoked = true; return Result<string>.Success("x"); });

            invoked.Should().BeFalse();
            result.IsFailure.Should().BeTrue();
        }

        [Fact]
        public void Bind_NonGenericReturn_ReturnsNonGenericResult()
        {
            Result result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .Bind((a, b) => Result.Success());

            result.IsSuccess.Should().BeTrue();
        }

        [Fact]
        public async Task BindAsync_TwoParameters_ReceivesValuesInOrder()
        {
            var result = await Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .Bind(async (a, b) => { await Task.Delay(10); return Result<string>.Success($"{b} {a}"); });

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be("hello 1");
        }
    }

    public class Tap
    {
        [Fact]
        public void Tap_TwoParameters_ExecutesSideEffect()
        {
            var captured = (0, "");
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .Tap((a, b) => { captured = (a, b); });

            result.IsSuccess.Should().BeTrue();
            captured.Should().Be((1, "hello"));
        }

        [Fact]
        public void Tap_OnFailure_DoesNotInvokeLambda()
        {
            var invoked = false;
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Failure("error"))
                .Tap((a, b) => { invoked = true; });

            invoked.Should().BeFalse();
            result.IsFailure.Should().BeTrue();
        }

        [Fact]
        public void Tap_PreservesOriginalResult()
        {
            var original = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"));
            var result = original.Tap((a, b) => { });

            result.Should().Be(original);
        }

        [Fact]
        public async Task TapAsync_TwoParameters_ExecutesSideEffect()
        {
            var captured = (0, "");
            var result = await Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("hello"))
                .TapAsync(async (a, b) => { await Task.Delay(10); captured = (a, b); });

            result.IsSuccess.Should().BeTrue();
            captured.Should().Be((1, "hello"));
        }
    }
}
