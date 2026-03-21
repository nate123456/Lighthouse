#nullable enable

using System.Threading.Tasks;

namespace Throwaway.Core.Extensions;

/// <summary>
/// Extension methods for destructuring tuple Results in Map, Bind, and Tap operations.
/// Eliminates .Item1/.Item2 noise when working with combined Results.
/// </summary>
public static class ResultDestructureExtensions
{
    #region Map (Sync)

    /// <summary>
    /// Transforms a tuple Result by applying a function to the destructured values.
    /// </summary>
    public static Result<TResult> Map<T1, T2, TResult>(
        this Result<(T1, T2)> result, Func<T1, T2, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return Result<TResult>.Success(map(v1, v2));
    }

    /// <summary>
    /// Transforms a 3-tuple Result.
    /// </summary>
    public static Result<TResult> Map<T1, T2, T3, TResult>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3));
    }

    /// <summary>
    /// Transforms a 4-tuple Result.
    /// </summary>
    public static Result<TResult> Map<T1, T2, T3, T4, TResult>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4));
    }

    /// <summary>
    /// Transforms a 5-tuple Result.
    /// </summary>
    public static Result<TResult> Map<T1, T2, T3, T4, T5, TResult>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5));
    }

    /// <summary>
    /// Transforms a 6-tuple Result.
    /// </summary>
    public static Result<TResult> Map<T1, T2, T3, T4, T5, T6, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5, v6));
    }

    /// <summary>
    /// Transforms a 7-tuple Result.
    /// </summary>
    public static Result<TResult> Map<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, TResult> map)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5, v6, v7));
    }

    #endregion

    #region Map (Async)

    /// <summary>
    /// Asynchronously transforms a tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, TResult>(
        this Task<Result<(T1, T2)>> task, Func<T1, T2, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2));
    }

    /// <summary>
    /// Asynchronously transforms a 3-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, TResult>(
        this Task<Result<(T1, T2, T3)>> task, Func<T1, T2, T3, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2, v3));
    }

    /// <summary>
    /// Asynchronously transforms a 4-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, TResult>(
        this Task<Result<(T1, T2, T3, T4)>> task, Func<T1, T2, T3, T4, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2, v3, v4));
    }

    /// <summary>
    /// Asynchronously transforms a 5-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Func<T1, T2, T3, T4, T5, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2, v3, v4, v5));
    }

    /// <summary>
    /// Asynchronously transforms a 6-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, T6, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Func<T1, T2, T3, T4, T5, T6, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2, v3, v4, v5, v6));
    }

    /// <summary>
    /// Asynchronously transforms a 7-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Func<T1, T2, T3, T4, T5, T6, T7, Task<TResult>> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return Result<TResult>.Success(await map(v1, v2, v3, v4, v5, v6, v7));
    }

    #endregion

    #region Map (Async, Sync Lambda)

    /// <summary>
    /// Transforms a tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, TResult>(
        this Task<Result<(T1, T2)>> task, Func<T1, T2, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return Result<TResult>.Success(map(v1, v2));
    }

    /// <summary>
    /// Transforms a 3-tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, TResult>(
        this Task<Result<(T1, T2, T3)>> task, Func<T1, T2, T3, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3));
    }

    /// <summary>
    /// Transforms a 4-tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, TResult>(
        this Task<Result<(T1, T2, T3, T4)>> task, Func<T1, T2, T3, T4, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4));
    }

    /// <summary>
    /// Transforms a 5-tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Func<T1, T2, T3, T4, T5, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5));
    }

    /// <summary>
    /// Transforms a 6-tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, T6, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Func<T1, T2, T3, T4, T5, T6, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5, v6));
    }

    /// <summary>
    /// Transforms a 7-tuple Result from an async source using a sync transform function.
    /// </summary>
    public static async Task<Result<TResult>> Map<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Func<T1, T2, T3, T4, T5, T6, T7, TResult> map)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return Result<TResult>.Success(map(v1, v2, v3, v4, v5, v6, v7));
    }

    #endregion

    #region Bind (Sync)

    /// <summary>
    /// Chains a fallible operation on tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, TResult>(
        this Result<(T1, T2)> result, Func<T1, T2, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return bind(v1, v2);
    }

    /// <summary>
    /// Chains a fallible operation on 3-tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, T3, TResult>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return bind(v1, v2, v3);
    }

    /// <summary>
    /// Chains a fallible operation on 4-tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, T3, T4, TResult>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Chains a fallible operation on 5-tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, T3, T4, T5, TResult>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Chains a fallible operation on 6-tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, T3, T4, T5, T6, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Chains a fallible operation on 7-tuple values.
    /// </summary>
    public static Result<TResult> Bind<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, Result<TResult>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6, v7);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result.
    /// </summary>
    public static Result Bind<T1, T2>(
        this Result<(T1, T2)> result, Func<T1, T2, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return bind(v1, v2);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result (3-tuple)
    /// </summary>
    public static Result Bind<T1, T2, T3>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return bind(v1, v2, v3);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result (4-tuple)
    /// </summary>
    public static Result Bind<T1, T2, T3, T4>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result (5-tuple)
    /// </summary>
    public static Result Bind<T1, T2, T3, T4, T5>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result (6-tuple)
    /// </summary>
    public static Result Bind<T1, T2, T3, T4, T5, T6>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Chains a fallible operation returning non-generic Result (7-tuple)
    /// </summary>
    public static Result Bind<T1, T2, T3, T4, T5, T6, T7>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, Result> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6, v7);
    }

    #endregion

    #region Bind (Async)

    /// <summary>
    /// Asynchronously chains a fallible operation on tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, TResult>(
        this Result<(T1, T2)> result, Func<T1, T2, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return await bind(v1, v2);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation on 3-tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, TResult>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return await bind(v1, v2, v3);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation on 4-tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, TResult>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return await bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation on 5-tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, TResult>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return await bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation on 6-tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation on 7-tuple values.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, Task<Result<TResult>>> bind)
    {
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6, v7);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result.
    /// </summary>
    public static async Task<Result> Bind<T1, T2>(
        this Result<(T1, T2)> result, Func<T1, T2, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return await bind(v1, v2);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result (3-tuple)
    /// </summary>
    public static async Task<Result> Bind<T1, T2, T3>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return await bind(v1, v2, v3);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result (4-tuple)
    /// </summary>
    public static async Task<Result> Bind<T1, T2, T3, T4>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return await bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result (5-tuple)
    /// </summary>
    public static async Task<Result> Bind<T1, T2, T3, T4, T5>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return await bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result (6-tuple)
    /// </summary>
    public static async Task<Result> Bind<T1, T2, T3, T4, T5, T6>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Asynchronously chains a fallible operation returning non-generic Result (7-tuple)
    /// </summary>
    public static async Task<Result> Bind<T1, T2, T3, T4, T5, T6, T7>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, Task<Result>> bind)
    {
        if (result.IsFailure) return Result.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6, v7);
    }

    #endregion

    #region Bind (Task Result, Sync Lambda)

    /// <summary>
    /// Chains a sync fallible operation on an async tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, TResult>(
        this Task<Result<(T1, T2)>> task, Func<T1, T2, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return bind(v1, v2);
    }

    /// <summary>
    /// Chains a sync fallible operation on an async 3-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, TResult>(
        this Task<Result<(T1, T2, T3)>> task, Func<T1, T2, T3, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return bind(v1, v2, v3);
    }

    /// <summary>
    /// Chains a sync fallible operation on an async 4-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, TResult>(
        this Task<Result<(T1, T2, T3, T4)>> task, Func<T1, T2, T3, T4, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Chains a sync fallible operation on an async 5-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Func<T1, T2, T3, T4, T5, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Chains a sync fallible operation on an async 6-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Func<T1, T2, T3, T4, T5, T6, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Chains a sync fallible operation on an async 7-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Func<T1, T2, T3, T4, T5, T6, T7, Result<TResult>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return bind(v1, v2, v3, v4, v5, v6, v7);
    }

    #endregion

    #region Bind (Task Result, Async Lambda)

    /// <summary>
    /// Chains an async fallible operation on an async tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, TResult>(
        this Task<Result<(T1, T2)>> task, Func<T1, T2, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2) = result.Value!;
        return await bind(v1, v2);
    }

    /// <summary>
    /// Chains an async fallible operation on an async 3-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, TResult>(
        this Task<Result<(T1, T2, T3)>> task, Func<T1, T2, T3, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3) = result.Value!;
        return await bind(v1, v2, v3);
    }

    /// <summary>
    /// Chains an async fallible operation on an async 4-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, TResult>(
        this Task<Result<(T1, T2, T3, T4)>> task, Func<T1, T2, T3, T4, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4) = result.Value!;
        return await bind(v1, v2, v3, v4);
    }

    /// <summary>
    /// Chains an async fallible operation on an async 5-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Func<T1, T2, T3, T4, T5, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5) = result.Value!;
        return await bind(v1, v2, v3, v4, v5);
    }

    /// <summary>
    /// Chains an async fallible operation on an async 6-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Func<T1, T2, T3, T4, T5, T6, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6);
    }

    /// <summary>
    /// Chains an async fallible operation on an async 7-tuple Result.
    /// </summary>
    public static async Task<Result<TResult>> Bind<T1, T2, T3, T4, T5, T6, T7, TResult>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Func<T1, T2, T3, T4, T5, T6, T7, Task<Result<TResult>>> bind)
    {
        var result = await task;
        if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
        var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
        return await bind(v1, v2, v3, v4, v5, v6, v7);
    }

    #endregion

    #region Tap (Sync)

    /// <summary>
    /// Executes a side effect with tuple values if successful, preserving the result.
    /// </summary>
    public static Result<(T1, T2)> Tap<T1, T2>(
        this Result<(T1, T2)> result, Action<T1, T2> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2) = result.Value!;
            action(v1, v2);
        }
        return result;
    }

    /// <summary>
    /// Executes a side effect with 3-tuple values if successful.
    /// </summary>
    public static Result<(T1, T2, T3)> Tap<T1, T2, T3>(
        this Result<(T1, T2, T3)> result, Action<T1, T2, T3> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3) = result.Value!;
            action(v1, v2, v3);
        }
        return result;
    }

    /// <summary>
    /// Executes a side effect with 4-tuple values if successful.
    /// </summary>
    public static Result<(T1, T2, T3, T4)> Tap<T1, T2, T3, T4>(
        this Result<(T1, T2, T3, T4)> result, Action<T1, T2, T3, T4> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4) = result.Value!;
            action(v1, v2, v3, v4);
        }
        return result;
    }

    /// <summary>
    /// Executes a side effect with 5-tuple values if successful.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5)> Tap<T1, T2, T3, T4, T5>(
        this Result<(T1, T2, T3, T4, T5)> result, Action<T1, T2, T3, T4, T5> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5) = result.Value!;
            action(v1, v2, v3, v4, v5);
        }
        return result;
    }

    /// <summary>
    /// Executes a side effect with 6-tuple values if successful.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5, T6)> Tap<T1, T2, T3, T4, T5, T6>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Action<T1, T2, T3, T4, T5, T6> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6) = result.Value!;
            action(v1, v2, v3, v4, v5, v6);
        }
        return result;
    }

    /// <summary>
    /// Executes a side effect with 7-tuple values if successful.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5, T6, T7)> Tap<T1, T2, T3, T4, T5, T6, T7>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Action<T1, T2, T3, T4, T5, T6, T7> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
            action(v1, v2, v3, v4, v5, v6, v7);
        }
        return result;
    }

    #endregion

    #region Tap (Async)

    /// <summary>
    /// Asynchronously executes a side effect with tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2)>> TapAsync<T1, T2>(
        this Result<(T1, T2)> result, Func<T1, T2, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2) = result.Value!;
            await action(v1, v2);
        }
        return result;
    }

    /// <summary>
    /// Asynchronously executes a side effect with 3-tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2, T3)>> TapAsync<T1, T2, T3>(
        this Result<(T1, T2, T3)> result, Func<T1, T2, T3, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3) = result.Value!;
            await action(v1, v2, v3);
        }
        return result;
    }

    /// <summary>
    /// Asynchronously executes a side effect with 4-tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4)>> TapAsync<T1, T2, T3, T4>(
        this Result<(T1, T2, T3, T4)> result, Func<T1, T2, T3, T4, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4) = result.Value!;
            await action(v1, v2, v3, v4);
        }
        return result;
    }

    /// <summary>
    /// Asynchronously executes a side effect with 5-tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5)>> TapAsync<T1, T2, T3, T4, T5>(
        this Result<(T1, T2, T3, T4, T5)> result, Func<T1, T2, T3, T4, T5, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5) = result.Value!;
            await action(v1, v2, v3, v4, v5);
        }
        return result;
    }

    /// <summary>
    /// Asynchronously executes a side effect with 6-tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6)>> TapAsync<T1, T2, T3, T4, T5, T6>(
        this Result<(T1, T2, T3, T4, T5, T6)> result, Func<T1, T2, T3, T4, T5, T6, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6) = result.Value!;
            await action(v1, v2, v3, v4, v5, v6);
        }
        return result;
    }

    /// <summary>
    /// Asynchronously executes a side effect with 7-tuple values if successful.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> TapAsync<T1, T2, T3, T4, T5, T6, T7>(
        this Result<(T1, T2, T3, T4, T5, T6, T7)> result, Func<T1, T2, T3, T4, T5, T6, T7, Task> action)
    {
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
            await action(v1, v2, v3, v4, v5, v6, v7);
        }
        return result;
    }

    #endregion

    #region Tap (Task Result)

    /// <summary>
    /// Executes a sync side effect on an async tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2)>> Tap<T1, T2>(
        this Task<Result<(T1, T2)>> task, Action<T1, T2> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2) = result.Value!;
            action(v1, v2);
        }
        return result;
    }

    /// <summary>
    /// Executes a sync side effect on an async 3-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3)>> Tap<T1, T2, T3>(
        this Task<Result<(T1, T2, T3)>> task, Action<T1, T2, T3> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3) = result.Value!;
            action(v1, v2, v3);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2)>> TapAsync<T1, T2>(
        this Task<Result<(T1, T2)>> task, Func<T1, T2, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2) = result.Value!;
            await action(v1, v2);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async 3-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3)>> TapAsync<T1, T2, T3>(
        this Task<Result<(T1, T2, T3)>> task, Func<T1, T2, T3, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3) = result.Value!;
            await action(v1, v2, v3);
        }
        return result;
    }

    /// <summary>
    /// Executes a sync side effect on an async 4-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4)>> Tap<T1, T2, T3, T4>(
        this Task<Result<(T1, T2, T3, T4)>> task, Action<T1, T2, T3, T4> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4) = result.Value!;
            action(v1, v2, v3, v4);
        }
        return result;
    }

    /// <summary>
    /// Executes a sync side effect on an async 5-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5)>> Tap<T1, T2, T3, T4, T5>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Action<T1, T2, T3, T4, T5> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5) = result.Value!;
            action(v1, v2, v3, v4, v5);
        }
        return result;
    }

    /// <summary>
    /// Executes a sync side effect on an async 6-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6)>> Tap<T1, T2, T3, T4, T5, T6>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Action<T1, T2, T3, T4, T5, T6> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6) = result.Value!;
            action(v1, v2, v3, v4, v5, v6);
        }
        return result;
    }

    /// <summary>
    /// Executes a sync side effect on an async 7-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> Tap<T1, T2, T3, T4, T5, T6, T7>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Action<T1, T2, T3, T4, T5, T6, T7> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
            action(v1, v2, v3, v4, v5, v6, v7);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async 4-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4)>> TapAsync<T1, T2, T3, T4>(
        this Task<Result<(T1, T2, T3, T4)>> task, Func<T1, T2, T3, T4, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4) = result.Value!;
            await action(v1, v2, v3, v4);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async 5-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5)>> TapAsync<T1, T2, T3, T4, T5>(
        this Task<Result<(T1, T2, T3, T4, T5)>> task, Func<T1, T2, T3, T4, T5, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5) = result.Value!;
            await action(v1, v2, v3, v4, v5);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async 6-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6)>> TapAsync<T1, T2, T3, T4, T5, T6>(
        this Task<Result<(T1, T2, T3, T4, T5, T6)>> task, Func<T1, T2, T3, T4, T5, T6, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6) = result.Value!;
            await action(v1, v2, v3, v4, v5, v6);
        }
        return result;
    }

    /// <summary>
    /// Executes an async side effect on an async 7-tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> TapAsync<T1, T2, T3, T4, T5, T6, T7>(
        this Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> task, Func<T1, T2, T3, T4, T5, T6, T7, Task> action)
    {
        var result = await task;
        if (result.IsSuccess)
        {
            var (v1, v2, v3, v4, v5, v6, v7) = result.Value!;
            await action(v1, v2, v3, v4, v5, v6, v7);
        }
        return result;
    }

    #endregion
}
