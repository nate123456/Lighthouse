using System;
using System.Threading.Tasks;
using Throwaway.Core;

namespace Throwaway.Core.Extensions;

/// <summary>
///     Provides TapError helpers for chaining side-effects on failures.
/// </summary>
public static class ResultTapExtensions
{
    public static Result TapError(this Result result, Action<Error?>? onFailure)
    {
        if (result.IsFailure)
        {
            onFailure?.Invoke(result.Error);
        }

        return result;
    }

    public static Result<T> TapError<T>(this Result<T> result, Action<Error?>? onFailure)
    {
        if (result.IsFailure)
        {
            onFailure?.Invoke(result.Error);
        }

        return result;
    }

    public static async Task<Result> TapError(this Result result, Func<Error?, Task>? onFailureAsync)
    {
        if (result.IsFailure && onFailureAsync is not null)
        {
            await onFailureAsync(result.Error);
        }

        return result;
    }

    public static async Task<Result<T>> TapError<T>(this Result<T> result, Func<Error?, Task>? onFailureAsync)
    {
        if (result.IsFailure && onFailureAsync is not null)
        {
            await onFailureAsync(result.Error);
        }

        return result;
    }

    public static async Task<Result> TapError(this Task<Result> task, Action<Error?>? onFailure)
    {
        var result = await task;
        return result.TapError(onFailure);
    }

    public static async Task<Result<T>> TapError<T>(this Task<Result<T>> task, Action<Error?>? onFailure)
    {
        var result = await task;
        return result.TapError(onFailure);
    }

    public static async Task<Result> TapError(this Task<Result> task, Func<Error?, Task>? onFailureAsync)
    {
        var result = await task;
        return await result.TapError(onFailureAsync);
    }

    public static async Task<Result<T>> TapError<T>(this Task<Result<T>> task, Func<Error?, Task>? onFailureAsync)
    {
        var result = await task;
        return await result.TapError(onFailureAsync);
    }
}
