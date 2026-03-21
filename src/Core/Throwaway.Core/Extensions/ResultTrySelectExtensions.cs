#nullable enable

using System.Collections.Generic;
using System.Threading.Tasks;

namespace Throwaway.Core.Extensions;

/// <summary>
/// Extension methods for applying fallible operations to collections (TrySelect/Traverse)
/// </summary>
public static class ResultTrySelectExtensions
{
    #region TrySelect (Sync)

    /// <summary>
    /// Applies a fallible operation to each item in a collection, returning either all successes or the first failure.
    /// Short-circuits: items after the first failure are never evaluated.
    /// </summary>
    public static Result<IReadOnlyList<TResult>> TrySelect<T, TResult>(
        this IEnumerable<T> items, Func<T, Result<TResult>> map)
    {
        var values = new List<TResult>();
        foreach (var item in items)
        {
            var result = map(item);
            if (result.IsFailure) return Result<IReadOnlyList<TResult>>.Failure(result.Error!);
            values.Add(result.Value!);
        }
        return Result<IReadOnlyList<TResult>>.Success(values);
    }

    /// <summary>
    /// Applies a fallible operation to each item in a collection with index, returning either all successes or the first failure.
    /// The index provides the position of each item for error context.
    /// </summary>
    public static Result<IReadOnlyList<TResult>> TrySelect<T, TResult>(
        this IEnumerable<T> items, Func<T, int, Result<TResult>> map)
    {
        var values = new List<TResult>();
        var index = 0;
        foreach (var item in items)
        {
            var result = map(item, index);
            if (result.IsFailure) return Result<IReadOnlyList<TResult>>.Failure(result.Error!);
            values.Add(result.Value!);
            index++;
        }
        return Result<IReadOnlyList<TResult>>.Success(values);
    }

    /// <summary>
    /// Functional programming alias for TrySelect. Applies a fallible operation to each item in a collection.
    /// </summary>
    public static Result<IReadOnlyList<TResult>> Traverse<T, TResult>(
        this IEnumerable<T> items, Func<T, Result<TResult>> map) => items.TrySelect(map);

    /// <summary>
    /// Functional programming alias for TrySelect with index.
    /// </summary>
    public static Result<IReadOnlyList<TResult>> Traverse<T, TResult>(
        this IEnumerable<T> items, Func<T, int, Result<TResult>> map) => items.TrySelect(map);

    #endregion

    #region TrySelectAsync (Async, Sequential)

    /// <summary>
    /// Asynchronously applies a fallible operation to each item in a collection (sequential processing)
    /// Returns either all successes or the first failure. Short-circuits on first failure.
    /// </summary>
    public static async Task<Result<IReadOnlyList<TResult>>> TrySelectAsync<T, TResult>(
        this IEnumerable<T> items, Func<T, Task<Result<TResult>>> map)
    {
        var values = new List<TResult>();
        foreach (var item in items)
        {
            var result = await map(item);
            if (result.IsFailure) return Result<IReadOnlyList<TResult>>.Failure(result.Error!);
            values.Add(result.Value!);
        }
        return Result<IReadOnlyList<TResult>>.Success(values);
    }

    /// <summary>
    /// Asynchronously applies a fallible operation to each item with index (sequential processing)
    /// </summary>
    public static async Task<Result<IReadOnlyList<TResult>>> TrySelectAsync<T, TResult>(
        this IEnumerable<T> items, Func<T, int, Task<Result<TResult>>> map)
    {
        var values = new List<TResult>();
        var index = 0;
        foreach (var item in items)
        {
            var result = await map(item, index);
            if (result.IsFailure) return Result<IReadOnlyList<TResult>>.Failure(result.Error!);
            values.Add(result.Value!);
            index++;
        }
        return Result<IReadOnlyList<TResult>>.Success(values);
    }

    /// <summary>
    /// Functional programming alias for TrySelectAsync.
    /// </summary>
    public static Task<Result<IReadOnlyList<TResult>>> TraverseAsync<T, TResult>(
        this IEnumerable<T> items, Func<T, Task<Result<TResult>>> map) => items.TrySelectAsync(map);

    /// <summary>
    /// Functional programming alias for TrySelectAsync with index.
    /// </summary>
    public static Task<Result<IReadOnlyList<TResult>>> TraverseAsync<T, TResult>(
        this IEnumerable<T> items, Func<T, int, Task<Result<TResult>>> map) => items.TrySelectAsync(map);

    #endregion
}
