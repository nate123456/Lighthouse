using FluentAssertions;
using Throwaway.Core;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

public class SyncCombineTests
{
    public class Arity2
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<string>.Success("hello");

            var result = Result.Combine(r1, r2);

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello"));
        }

        [Fact]
        public void FirstFails_ReturnsFirstError()
        {
            var r1 = Result<int>.Failure("First error");
            var r2 = Result<string>.Success("hello");

            var result = Result.Combine(r1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public void SecondFails_ReturnsSecondError()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<string>.Failure("Second error");

            var result = Result.Combine(r1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Second error");
        }

        [Fact]
        public void BothFail_ReturnsFirstError()
        {
            var r1 = Result<int>.Failure("First error");
            var r2 = Result<string>.Failure("Second error");

            var result = Result.Combine(r1, r2);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public void SameTypeCombine_ResolvesToGenericOverload()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<int>.Success(2);

            var result = Result.Combine(r1, r2);

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, 2));
        }

        [Fact]
        public void NullValueSuccess_HandledCorrectly()
        {
            var r1 = Result<string?>.Success(null);
            var r2 = Result<int>.Success(42);

            var result = Result.Combine(r1, r2);

            result.IsSuccess.Should().BeTrue();
            result.Value.Item1.Should().BeNull();
            result.Value.Item2.Should().Be(42);
        }
    }

    public class Arity3
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<string>.Success("hello");
            var r3 = Result<bool>.Success(true);

            var result = Result.Combine(r1, r2, r3);

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "hello", true));
        }

        [Fact]
        public void FirstFails_ReturnsFirstError()
        {
            var r1 = Result<int>.Failure("First error");
            var r2 = Result<string>.Success("hello");
            var r3 = Result<bool>.Success(true);

            var result = Result.Combine(r1, r2, r3);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("First error");
        }

        [Fact]
        public void MiddleFails_ReturnsMiddleError()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<string>.Failure("Middle error");
            var r3 = Result<bool>.Success(true);

            var result = Result.Combine(r1, r2, r3);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Middle error");
        }

        [Fact]
        public void LastFails_ReturnsLastError()
        {
            var r1 = Result<int>.Success(1);
            var r2 = Result<string>.Success("hello");
            var r3 = Result<bool>.Failure("Last error");

            var result = Result.Combine(r1, r2, r3);

            result.IsFailure.Should().BeTrue();
            result.Error!.Message.Should().Be("Last error");
        }
    }

    public class Arity4
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("a"),
                Result<bool>.Success(true),
                Result<double>.Success(3.14));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14));
        }
    }

    public class Arity5
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("a"),
                Result<bool>.Success(true),
                Result<double>.Success(3.14),
                Result<char>.Success('x'));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x'));
        }
    }

    public class Arity6
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("a"),
                Result<bool>.Success(true),
                Result<double>.Success(3.14),
                Result<char>.Success('x'),
                Result<byte>.Success(255));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x', (byte)255));
        }
    }

    public class Arity7
    {
        [Fact]
        public void AllSuccess_ReturnsTupleOfValues()
        {
            var result = Result.Combine(
                Result<int>.Success(1),
                Result<string>.Success("a"),
                Result<bool>.Success(true),
                Result<double>.Success(3.14),
                Result<char>.Success('x'),
                Result<byte>.Success(255),
                Result<long>.Success(42L));

            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be((1, "a", true, 3.14, 'x', (byte)255, 42L));
        }
    }
}
