#nullable enable

using System.Threading.Tasks;

namespace Throwaway.Core.Extensions;

/// <summary>
/// Extension methods for providing fallback values on failure (OrElse)
/// </summary>
public static class ResultOrElseExtensions
{
    #region OrElse (Sync, on Result<T>)

    /// <summary>
    /// Provides a fallback Result when the primary fails. The fallback is only evaluated on failure.
    /// </summary>
    public static Result<T> OrElse<T>(this Result<T> result, Func<Result<T>> fallback)
    {
        return result.IsSuccess ? result : fallback();
    }

    /// <summary>
    /// Provides a fallback Result that receives the original error for context.
    /// </summary>
    public static Result<T> OrElse<T>(this Result<T> result, Func<Error, Result<T>> fallback)
    {
        return result.IsSuccess ? result : fallback(result.Error!);
    }

    #endregion

    #region OrElseAsync (Sync result, Async fallback)

    /// <summary>
    /// Provides an async fallback Result when the primary fails.
    /// </summary>
    public static Task<Result<T>> OrElseAsync<T>(this Result<T> result, Func<Task<Result<T>>> fallback)
    {
        return result.IsSuccess ? Task.FromResult(result) : fallback();
    }

    /// <summary>
    /// Provides an async fallback Result that receives the original error.
    /// </summary>
    public static Task<Result<T>> OrElseAsync<T>(this Result<T> result, Func<Error, Task<Result<T>>> fallback)
    {
        return result.IsSuccess ? Task.FromResult(result) : fallback(result.Error!);
    }

    // Convenience aliases matching the Bind/BindAsync pattern

    /// <summary>
    /// Alias for OrElseAsync for consistency with Bind/BindAsync naming.
    /// </summary>
    public static Task<Result<T>> OrElse<T>(this Result<T> result, Func<Task<Result<T>>> fallback) =>
        result.OrElseAsync(fallback);

    /// <summary>
    /// Alias for OrElseAsync with error for consistency.
    /// </summary>
    public static Task<Result<T>> OrElse<T>(this Result<T> result, Func<Error, Task<Result<T>>> fallback) =>
        result.OrElseAsync(fallback);

    #endregion

    #region OrElse (on Task<Result<T>>, Async result, Sync fallback)

    /// <summary>
    /// Provides a sync fallback for an async Result.
    /// </summary>
    public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Result<T>> fallback)
    {
        var r = await result;
        return r.IsSuccess ? r : fallback();
    }

    /// <summary>
    /// Provides a sync fallback for an async Result, receiving the error.
    /// </summary>
    public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Error, Result<T>> fallback)
    {
        var r = await result;
        return r.IsSuccess ? r : fallback(r.Error!);
    }

    /// <summary>
    /// Provides an async fallback for an async Result.
    /// </summary>
    public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Task<Result<T>>> fallback)
    {
        var r = await result;
        return r.IsSuccess ? r : await fallback();
    }

    /// <summary>
    /// Provides an async fallback for an async Result, receiving the error.
    /// </summary>
    public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Error, Task<Result<T>>> fallback)
    {
        var r = await result;
        return r.IsSuccess ? r : await fallback(r.Error!);
    }

    #endregion

    #region OrElse (Non-generic Result)

    /// <summary>
    /// Provides a fallback non-generic Result when the primary fails.
    /// </summary>
    public static Result OrElse(this Result result, Func<Result> fallback)
    {
        return result.IsSuccess ? result : fallback();
    }

    /// <summary>
    /// Provides a fallback non-generic Result that receives the original error.
    /// </summary>
    public static Result OrElse(this Result result, Func<Error, Result> fallback)
    {
        return result.IsSuccess ? result : fallback(result.Error!);
    }

    /// <summary>
    /// Provides an async fallback for a sync non-generic Result.
    /// </summary>
    public static Task<Result> OrElseAsync(this Result result, Func<Task<Result>> fallback)
    {
        return result.IsSuccess ? Task.FromResult(result) : fallback();
    }

    /// <summary>
    /// Provides an async fallback for a sync non-generic Result, receiving the error.
    /// </summary>
    public static Task<Result> OrElseAsync(this Result result, Func<Error, Task<Result>> fallback)
    {
        return result.IsSuccess ? Task.FromResult(result) : fallback(result.Error!);
    }

    /// <summary>
    /// Provides an async fallback for an async non-generic Result.
    /// </summary>
    public static async Task<Result> OrElse(this Task<Result> result, Func<Task<Result>> fallback)
    {
        var r = await result;
        return r.IsSuccess ? r : await fallback();
    }

    #endregion
}
