#nullable enable

using System.Threading.Tasks;

namespace Throwaway.Core.Extensions;

/// <summary>
/// Extension methods for combining Results of different types and bridging sync/async contexts.
/// </summary>
public static class ResultCombineExtensions
{
    #region AsTask

    /// <summary>
    /// Bridges a synchronous Result into an async context by wrapping it in a completed Task.
    /// Use this to include sync Results in CombineAsync calls at arities 3–7.
    /// </summary>
    /// <typeparam name="T">The success value type.</typeparam>
    /// <param name="result">The synchronous result to wrap.</param>
    /// <returns>A completed Task containing the result.</returns>
    public static Task<Result<T>> AsTask<T>(this Result<T> result) => Task.FromResult(result);

    /// <summary>
    /// Bridges a synchronous non-generic Result into an async context.
    /// </summary>
    /// <param name="result">The synchronous result to wrap.</param>
    /// <returns>A completed Task containing the result.</returns>
    public static Task<Result> AsTask(this Result result) => Task.FromResult(result);

    #endregion

    #region Async Combine (Arities 2-7)

    /// <summary>
    /// Combines two Results of different types into a single Result containing a tuple.
    /// Short-circuits on first failure, returning the leftmost error.
    /// Tasks run in parallel; results are checked left-to-right after all complete.
    /// </summary>
    public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
        Task<Result<T1>> t1, Task<Result<T2>> t2)
    {
        await Task.WhenAll(t1, t2);

        var r1 = t1.Result;
        var r2 = t2.Result;

        if (r1.IsFailure) return Result<(T1, T2)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2)>.Failure(r2.Error!);
        return Result<(T1, T2)>.Success((r1.Value!, r2.Value!));
    }

    /// <summary>
    /// Combines three Results of different types into a single Result containing a tuple.
    /// </summary>
    public static async Task<Result<(T1, T2, T3)>> CombineAsync<T1, T2, T3>(
        Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3)
    {
        await Task.WhenAll(t1, t2, t3);

        var r1 = t1.Result;
        var r2 = t2.Result;
        var r3 = t3.Result;

        if (r1.IsFailure) return Result<(T1, T2, T3)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3)>.Failure(r3.Error!);
        return Result<(T1, T2, T3)>.Success((r1.Value!, r2.Value!, r3.Value!));
    }

    /// <summary>
    /// Combines four Results of different types into a single Result containing a tuple.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4)>> CombineAsync<T1, T2, T3, T4>(
        Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3, Task<Result<T4>> t4)
    {
        await Task.WhenAll(t1, t2, t3, t4);

        var r1 = t1.Result;
        var r2 = t2.Result;
        var r3 = t3.Result;
        var r4 = t4.Result;

        if (r1.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r3.Error!);
        if (r4.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r4.Error!);
        return Result<(T1, T2, T3, T4)>.Success((r1.Value!, r2.Value!, r3.Value!, r4.Value!));
    }

    /// <summary>
    /// Combines five Results of different types into a single Result containing a tuple.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5)>> CombineAsync<T1, T2, T3, T4, T5>(
        Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3, Task<Result<T4>> t4, Task<Result<T5>> t5)
    {
        await Task.WhenAll(t1, t2, t3, t4, t5);

        var r1 = t1.Result;
        var r2 = t2.Result;
        var r3 = t3.Result;
        var r4 = t4.Result;
        var r5 = t5.Result;

        if (r1.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(r3.Error!);
        if (r4.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(r4.Error!);
        if (r5.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(r5.Error!);
        return Result<(T1, T2, T3, T4, T5)>.Success((r1.Value!, r2.Value!, r3.Value!, r4.Value!, r5.Value!));
    }

    /// <summary>
    /// Combines six Results of different types into a single Result containing a tuple.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6)>> CombineAsync<T1, T2, T3, T4, T5, T6>(
        Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3, Task<Result<T4>> t4, Task<Result<T5>> t5, Task<Result<T6>> t6)
    {
        await Task.WhenAll(t1, t2, t3, t4, t5, t6);

        var r1 = t1.Result;
        var r2 = t2.Result;
        var r3 = t3.Result;
        var r4 = t4.Result;
        var r5 = t5.Result;
        var r6 = t6.Result;

        if (r1.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r3.Error!);
        if (r4.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r4.Error!);
        if (r5.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r5.Error!);
        if (r6.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(r6.Error!);
        return Result<(T1, T2, T3, T4, T5, T6)>.Success((r1.Value!, r2.Value!, r3.Value!, r4.Value!, r5.Value!, r6.Value!));
    }

    /// <summary>
    /// Combines seven Results of different types into a single Result containing a tuple.
    /// </summary>
    public static async Task<Result<(T1, T2, T3, T4, T5, T6, T7)>> CombineAsync<T1, T2, T3, T4, T5, T6, T7>(
        Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3, Task<Result<T4>> t4,
        Task<Result<T5>> t5, Task<Result<T6>> t6, Task<Result<T7>> t7)
    {
        await Task.WhenAll(t1, t2, t3, t4, t5, t6, t7);

        var r1 = t1.Result;
        var r2 = t2.Result;
        var r3 = t3.Result;
        var r4 = t4.Result;
        var r5 = t5.Result;
        var r6 = t6.Result;
        var r7 = t7.Result;

        if (r1.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r3.Error!);
        if (r4.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r4.Error!);
        if (r5.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r5.Error!);
        if (r6.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r6.Error!);
        if (r7.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(r7.Error!);
        return Result<(T1, T2, T3, T4, T5, T6, T7)>.Success((r1.Value!, r2.Value!, r3.Value!, r4.Value!, r5.Value!, r6.Value!, r7.Value!));
    }

    #endregion

    #region Mixed Combine (Sync + Async, Arity 2 Only)

    /// <summary>
    /// Combines a sync Result and an async Result into a tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
        Result<T1> r1, Task<Result<T2>> t2)
    {
        var r2 = await t2;

        if (r1.IsFailure) return Result<(T1, T2)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2)>.Failure(r2.Error!);
        return Result<(T1, T2)>.Success((r1.Value!, r2.Value!));
    }

    /// <summary>
    /// Combines an async Result and a sync Result into a tuple Result.
    /// </summary>
    public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
        Task<Result<T1>> t1, Result<T2> r2)
    {
        var r1 = await t1;

        if (r1.IsFailure) return Result<(T1, T2)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2)>.Failure(r2.Error!);
        return Result<(T1, T2)>.Success((r1.Value!, r2.Value!));
    }

    #endregion
}
