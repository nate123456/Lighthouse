using FluentAssertions;
using Throwaway.Core;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

/// <summary>
/// Verifies that every arity correctly detects failure in the LAST parameter.
/// This catches copy-paste bug #2: forgetting to add the failure check for the new parameter.
/// </summary>
public class SyncCombineLastFailsTests
{
    [Fact]
    public void Arity3_LastFails()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Success("a"),
            Result<bool>.Failure("Last error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last error");
    }

    [Fact]
    public void Arity4_LastFails()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Success("a"),
            Result<bool>.Success(true),
            Result<double>.Failure("Last error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last error");
    }

    [Fact]
    public void Arity5_LastFails()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Success("a"),
            Result<bool>.Success(true),
            Result<double>.Success(3.14),
            Result<char>.Failure("Last error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last error");
    }

    [Fact]
    public void Arity6_LastFails()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Success("a"),
            Result<bool>.Success(true),
            Result<double>.Success(3.14),
            Result<char>.Success('x'),
            Result<byte>.Failure("Last error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last error");
    }

    [Fact]
    public void Arity7_LastFails()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Success("a"),
            Result<bool>.Success(true),
            Result<double>.Success(3.14),
            Result<char>.Success('x'),
            Result<byte>.Success(255),
            Result<long>.Failure("Last error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Last error");
    }

    [Fact]
    public void Arity4_MultipleFail_LeftmostWins()
    {
        var result = Result.Combine(
            Result<int>.Success(1),
            Result<string>.Failure("Second error"),
            Result<bool>.Success(true),
            Result<double>.Failure("Fourth error"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Second error");
    }

    [Fact]
    public void Arity7_AllFail_FirstWins()
    {
        var result = Result.Combine(
            Result<int>.Failure("First"),
            Result<string>.Failure("Second"),
            Result<bool>.Failure("Third"),
            Result<double>.Failure("Fourth"),
            Result<char>.Failure("Fifth"),
            Result<byte>.Failure("Sixth"),
            Result<long>.Failure("Seventh"));

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("First");
    }
}
