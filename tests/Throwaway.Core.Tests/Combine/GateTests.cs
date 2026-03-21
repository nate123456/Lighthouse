using FluentAssertions;
using Throwaway.Core;
using Xunit;

namespace Throwaway.Core.Tests.Combine;

public class GateTests
{
    [Fact]
    public void ValidationPasses_AllSuccess_ReturnsCombinedValues()
    {
        var validation = Result.Success();
        var r1 = Result<int>.Success(1);
        var r2 = Result<string>.Success("hello");

        var result = Result.Gate(validation, r1, r2);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be((1, "hello"));
    }

    [Fact]
    public void ValidationFails_ReturnsValidationError()
    {
        var validation = Result.Failure("Validation failed");
        var r1 = Result<int>.Success(1);
        var r2 = Result<string>.Success("hello");

        var result = Result.Gate(validation, r1, r2);

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Validation failed");
    }

    [Fact]
    public void ValidationPasses_FirstGenericFails_ReturnsGenericError()
    {
        var validation = Result.Success();
        var r1 = Result<int>.Failure("Generic error");
        var r2 = Result<string>.Success("hello");

        var result = Result.Gate(validation, r1, r2);

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Generic error");
    }

    [Fact]
    public void ValidationFails_GenericAlsoFails_ReturnsValidationError()
    {
        var validation = Result.Failure("Validation failed");
        var r1 = Result<int>.Failure("Generic error");
        var r2 = Result<string>.Success("hello");

        var result = Result.Gate(validation, r1, r2);

        result.IsFailure.Should().BeTrue();
        result.Error!.Message.Should().Be("Validation failed");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void VariousArities_ValidationGateBlocksFirst(int arity)
    {
        var validation = Result.Failure("Gate closed");
        var r1 = Result<int>.Success(1);
        var r2 = Result<int>.Success(2);
        var r3 = Result<int>.Success(3);

        Result<(int, int)> result2 = Result.Gate(validation, r1, r2);
        Result<(int, int, int)> result3 = Result.Gate(validation, r1, r2, r3);

        if (arity == 2)
        {
            result2.IsFailure.Should().BeTrue();
            result2.Error!.Message.Should().Be("Gate closed");
        }
        else
        {
            result3.IsFailure.Should().BeTrue();
            result3.Error!.Message.Should().Be("Gate closed");
        }
    }
}
