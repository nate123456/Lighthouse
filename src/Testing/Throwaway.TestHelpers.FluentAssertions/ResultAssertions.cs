using FluentAssertions;
using FluentAssertions.Execution;
using FluentAssertions.Primitives;
using Throwaway.Core;

namespace Throwaway.TestHelpers.FluentAssertions;

public static class ResultAssertionExtensions
{
    public static ResultAssertions Should(this Result subject) => new(subject);

    public static ResultAssertions<T> Should<T>(this Result<T> subject) => new(subject);
}

public sealed class ResultAssertions
{
    internal ResultAssertions(Result subject) => Subject = subject;

    private Result Subject { get; }

    public AndConstraint<ResultAssertions> BeFailure(string because = "", params object[] becauseArgs)
    {
        Subject.IsFailure.Should().BeTrue(because, becauseArgs);
        return new AndConstraint<ResultAssertions>(this);
    }

    public AndConstraint<ResultAssertions> Be(Result expected, string because = "", params object[] becauseArgs)
    {
        ((object)Subject).Should().Be(expected, because, becauseArgs);
        return new AndConstraint<ResultAssertions>(this);
    }

    public AndConstraint<ResultAssertions> BeEquivalentTo(Result expected, string because = "", params object[] becauseArgs)
    {
        ((object)Subject).Should().BeEquivalentTo(expected, because, becauseArgs);
        return new AndConstraint<ResultAssertions>(this);
    }

    public AndConstraint<ResultAssertions> NotBeNull(string because = "", params object[] becauseArgs)
    {
        ((object?)Subject).Should().NotBeNull(because, becauseArgs);
        return new AndConstraint<ResultAssertions>(this);
    }

    public AndConstraint<ResultAssertions> BeSuccess(string because = "", params object[] becauseArgs)
    {
        Subject.IsSuccess.Should().BeTrue(because, becauseArgs);

        return new AndConstraint<ResultAssertions>(this);
    }
}

public sealed class ResultAssertions<T>
{
    internal ResultAssertions(Result<T> subject) => Subject = subject;

    private Result<T> Subject { get; }

    public AndWhichConstraint<ResultAssertions<T>, Error> BeFailure(string because = "", params object[] becauseArgs)
    {
        Subject.IsFailure.Should().BeTrue(because, becauseArgs);
        Subject.Error.Should().NotBeNull(because, becauseArgs);

        return new AndWhichConstraint<ResultAssertions<T>, Error>(this, Subject.Error!);
    }

    public AndConstraint<ResultAssertions<T>> Be(Result<T> expected, string because = "", params object[] becauseArgs)
    {
        ((object)Subject).Should().Be(expected, because, becauseArgs);
        return new AndConstraint<ResultAssertions<T>>(this);
    }

    public AndConstraint<ResultAssertions<T>> BeEquivalentTo(Result<T> expected, string because = "", params object[] becauseArgs)
    {
        ((object)Subject).Should().BeEquivalentTo(expected, because, becauseArgs);
        return new AndConstraint<ResultAssertions<T>>(this);
    }

    public AndWhichConstraint<ResultAssertions<T>, T> BeSuccess(string because = "", params object[] becauseArgs)
    {
        Subject.IsSuccess.Should().BeTrue(because, becauseArgs);

        return new AndWhichConstraint<ResultAssertions<T>, T>(this, Subject.Value!);
    }

    public AndWhichConstraint<ResultAssertions<T>, T> NotBeNull(string because = "", params object[] becauseArgs)
    {
        Subject.Value.Should().NotBeNull(because, becauseArgs);
        return new AndWhichConstraint<ResultAssertions<T>, T>(this, Subject.Value!);
    }
}

public static class AssertionGuards
{
    public static T Require<T>(this T? instance, string? because = "", params object[] becauseArgs) where T : class
    {
        instance.Should().NotBeNull(because, becauseArgs);
        return instance!;
    }
}
