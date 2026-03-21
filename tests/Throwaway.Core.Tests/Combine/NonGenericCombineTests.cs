using FluentAssertions;
using Throwaway.Core;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

public class NonGenericCombineTests
{
    [Fact]
    public void Arity2_AllSuccess()
    {
        var result = Result.Combine(
            Result.Success(),
            Result.Success());

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Arity2_FirstFails()
    {
        var result = Result.Combine(
            Result.Failure("First"),
            Result.Success());

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("First");
    }

    [Fact]
    public void Arity2_SecondFails()
    {
        var result = Result.Combine(
            Result.Success(),
            Result.Failure("Second"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Second");
    }

    [Fact]
    public void Arity3_LastFails()
    {
        var result = Result.Combine(
            Result.Success(),
            Result.Success(),
            Result.Failure("Last"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last");
    }

    [Fact]
    public void Arity7_AllSuccess()
    {
        var result = Result.Combine(
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success());

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Arity7_LastFails()
    {
        var result = Result.Combine(
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Success(),
            Result.Failure("Seventh"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Seventh");
    }
}
