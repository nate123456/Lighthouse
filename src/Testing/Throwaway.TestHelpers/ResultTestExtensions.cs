using Throwaway.Core;

namespace Throwaway.TestHelpers;

/// <summary>
///     Test helper extensions for Result types.
///     These methods should ONLY be used in test projects for convenience.
///     Production code should use proper Result pattern methods like Bind, Map, Match, etc.
/// </summary>
public static class ResultTestExtensions
{
    /// <summary>
    ///     Gets the error of the result, throwing an exception if the result is successful.
    ///     FOR TEST USE ONLY - do not use in production code.
    /// </summary>
    /// <typeparam name="T">The type of the result value.</typeparam>
    /// <param name="result">The result to extract the error from.</param>
    /// <returns>The error if the result is a failure.</returns>
    ///     <exception cref="ResultFailureException">Thrown when the result is successful.</exception>
    public static Error GetErrorOrThrow<T>(this Result<T> result) =>
        result.IsFailure ? result.Error! : throw new ResultFailureException(result.Error ?? "Result was successful");

    /// <summary>
    ///     Gets the error of the result, throwing an exception if the result is successful.
    ///     FOR TEST USE ONLY - do not use in production code.
    /// </summary>
    /// <param name="result">The result to extract the error from.</param>
    /// <returns>The error if the result is a failure.</returns>
    /// <exception cref="ResultFailureException">Thrown when the result is successful.</exception>
    public static Error GetErrorOrThrow(this Result result) =>
        result.IsFailure ? result.Error! : throw new ResultFailureException(result.Error ?? "Result was successful");

    /// <summary>
    ///     Gets the value of the result or throws if the result is a failure.
    ///     FOR TEST USE ONLY - production code should use Match/Bind/Tap.
    /// </summary>
    public static T GetValueOrThrow<T>(this Result<T> result, string? because = null)
    {
        if (result.IsSuccess)
            return result.Value!;

        var error = result.Error ?? (because ?? "Result was expected to succeed but failed");
        throw new ResultFailureException(error);
    }

    /// <summary>
    ///     Ensures a non-generic Result succeeded or throws.
    ///     FOR TEST USE ONLY.
    /// </summary>
    public static void EnsureSuccess(this Result result, string? because = null)
    {
        if (result.IsFailure)
        {
            var error = result.Error ?? (because ?? "Result was expected to succeed but failed");
            throw new ResultFailureException(error);
        }
    }
}
