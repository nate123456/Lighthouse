using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Throwaway.Core.Extensions;

#pragma warning disable CS8604 // Framework implementation: Safe access to Result properties within controlled contexts

public static class ResultExtensions
{
    private static readonly Func<Error> DefaultConvertFailureErrorFactory =
        () => "ConvertFailure can only be invoked on a failure Result.";

    #region Result<T> convenience overloads

    public static Task<Result<TResult>> Bind<T, TResult>(this Result<T> result, Func<T, Task<Result<TResult>>> bindAsync) =>
        result.BindAsync(bindAsync);

    public static Task<Result> Bind<T>(this Result<T> result, Func<T, Task<Result>> bindAsync) =>
        result.BindAsync(bindAsync);

    public static Task<Result> Bind(this Result result, Func<Task<Result>> bindAsync) =>
        result.BindAsync(bindAsync);

    #endregion

    public static async Task<Result> BindAsync(this Task<Result> task, Func<Result, Task<Result>> bind)
    {
        var result = await task;
        return result.IsSuccess ? await bind(result) : result;
    }

    public static async Task<Result> BindAsync(this Task<Result> task, Func<Task<Result>> bind)
    {
        var result = await task;
        return result.IsSuccess ? await bind() : result;
    }

    public static async Task<Result> Bind<T>(this Task<Result<T>> task, Func<T, Result> bind)
    {
        var result = await task;
        return result.IsSuccess ? bind(result.Value!) : Result.Failure(result.Error!);
    }

    public static async Task<Result<TResult>> Bind<T, TResult>(this Task<Result<T>> task, Func<T, Result<TResult>> bind)
    {
        var result = await task;
        return result.Bind(bind);
    }

    public static async Task<Result<TResult>> Bind<T, TResult>(this Task<Result<T>> task, Func<T, Task<Result<TResult>>> bindAsync)
    {
        var result = await task;
        return result.IsSuccess
            ? await bindAsync(result.Value!)
            : Result<TResult>.Failure(result.Error!);
    }

    public static async Task<Result> Bind(this Task<Result> task, Func<Result> bind)
    {
        var result = await task;
        return result.IsSuccess ? bind() : Result.Failure(result.Error!);
    }

    #region Functional Builders

    public static Result<T> When<T>(this Result<T> result, Func<T, bool> predicate, Func<T, Result<T>> whenTrue, Func<T, Result<T>> whenFalse)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(whenTrue);
        ArgumentNullException.ThrowIfNull(whenFalse);

        if (result.IsFailure)
            return Result<T>.Failure(result.Error!);

        var value = result.Value!;
        return predicate(value) ? whenTrue(value) : whenFalse(value);
    }

    public static Result<T> When<T>(this Result<T> result, Func<T, bool> predicate, Func<T, Result<T>> whenTrue) =>
        result.When(predicate, whenTrue, _ => result);

    public static Result When(this Result result, Func<bool> predicate, Func<Result> whenTrue, Func<Result>? whenFalse = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(whenTrue);

        if (result.IsFailure)
            return Result.Failure(result.Error!);

        return predicate() ? whenTrue() : (whenFalse?.Invoke() ?? result);
    }

    public static async Task<Result<T>> WhenAsync<T>(this Task<Result<T>> task, Func<T, bool> predicate, Func<T, Task<Result<T>>> whenTrue, Func<T, Task<Result<T>>> whenFalse)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(whenTrue);
        ArgumentNullException.ThrowIfNull(whenFalse);

        var result = await task;
        if (result.IsFailure)
            return Result<T>.Failure(result.Error!);

        var value = result.Value!;
        return predicate(value) ? await whenTrue(value) : await whenFalse(value);
    }

    public static async Task<Result<T>> WhenAsync<T>(this Task<Result<T>> task, Func<T, bool> predicate, Func<T, Task<Result<T>>> whenTrue)
        => await task.WhenAsync(predicate, whenTrue, value => Task.FromResult(Result<T>.Success(value)));

    public static async Task<Result> WhenAsync(this Task<Result> task, Func<bool> predicate, Func<Task<Result>> whenTrue, Func<Task<Result>>? whenFalse = null)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(whenTrue);

        var result = await task;
        if (result.IsFailure)
            return Result.Failure(result.Error!);

        return predicate()
            ? await whenTrue()
            : whenFalse is null
                ? result
                : await whenFalse();
    }

    public static async Task<Result<IReadOnlyList<T>>> WhenAll<T>(this IEnumerable<Task<Result<T>>> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var taskList = tasks.ToList();
        if (taskList.Count == 0)
            return Result<IReadOnlyList<T>>.Success(Array.Empty<T>());

        var results = await Task.WhenAll(taskList);
        var values = new List<T>(results.Length);
        foreach (var result in results)
        {
            if (result.IsFailure)
                return Result<IReadOnlyList<T>>.Failure(result.Error!);

            values.Add(result.Value!);
        }

        return Result<IReadOnlyList<T>>.Success(values);
    }

    public static async Task<Result> WhenAll(this IEnumerable<Task<Result>> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var taskList = tasks.ToList();
        if (taskList.Count == 0)
            return Result.Success();

        var results = await Task.WhenAll(taskList);
        foreach (var result in results)
        {
            if (result.IsFailure)
                return Result.Failure(result.Error!);
        }

        return Result.Success();
    }

    public static async Task<Result<T>> Race<T>(this IEnumerable<Task<Result<T>>> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var pending = tasks.ToList();
        if (pending.Count == 0)
            throw new ArgumentException("Race requires at least one task.", nameof(tasks));

        var remaining = new List<Task<Result<T>>>(pending);
        while (remaining.Count > 0)
        {
            var completed = await Task.WhenAny(remaining);
            remaining.Remove(completed);
            var outcome = await completed;
            if (outcome.IsFailure)
                return outcome;

            return outcome;
        }

        throw new InvalidOperationException("Race evaluation terminated unexpectedly.");
    }

    public static Task<Result> RetryAsync(Func<Task<Result>> operation, ResultRetryOptions? options = null, CancellationToken cancellationToken = default)
        => RetryInternalAsync(operation, options, cancellationToken);

    public static Task<Result<T>> RetryAsync<T>(Func<Task<Result<T>>> operation, ResultRetryOptions? options = null, CancellationToken cancellationToken = default)
        => RetryInternalAsync(operation, options, cancellationToken);

    private static async Task<Result<T>> RetryInternalAsync<T>(Func<Task<Result<T>>> operation, ResultRetryOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var appliedOptions = options ?? ResultRetryOptions.Exponential();

        Result<T> last = default!;
        var hasLast = false;
        for (var attempt = 1; attempt <= appliedOptions.MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            last = await operation();
            hasLast = true;
            if (last.IsSuccess)
                return last;

            if (attempt == appliedOptions.MaxAttempts)
                break;

            var delay = appliedOptions.GetDelay(attempt);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken);
        }

        if (!hasLast)
            throw new InvalidOperationException("RetryAsync operation did not produce a Result.");

        return last;
    }

    private static async Task<Result> RetryInternalAsync(Func<Task<Result>> operation, ResultRetryOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var appliedOptions = options ?? ResultRetryOptions.Exponential();

        Result last = default!;
        var hasLast = false;
        for (var attempt = 1; attempt <= appliedOptions.MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            last = await operation();
            hasLast = true;
            if (last.IsSuccess)
                return last;

            if (attempt == appliedOptions.MaxAttempts)
                break;

            var delay = appliedOptions.GetDelay(attempt);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken);
        }

        if (!hasLast)
            throw new InvalidOperationException("RetryAsync operation did not produce a Result.");

        return last;
    }

    #endregion

    public static async Task<Result<TResult>> Ensure<TResult>(this Task<Result<TResult>> task, Func<TResult, bool> predicate,
        Error error)
    {
        var result = await task;
        return result.Ensure(predicate, error);
    }

    public static async Task<Result<TResult>> Map<T, TResult>(this Task<Result<T>> task, Func<T, TResult> mapper)
    {
        var result = await task;
        return result.IsSuccess
            ? Result<TResult>.Success(mapper(result.Value!))
            : Result<TResult>.Failure(result.Error!);
    }

    public static Task<Result<TResult>> MapAsync<T, TResult>(this Task<Result<T>> task, Func<T, TResult> mapper) =>
        task.Map(mapper);

    public static async Task<Result<T>> Tap<T>(this Task<Result<T>> task, Action<T> action)
    {
        var result = await task;
        return result.Tap(action);
    }

    public static async Task<Result<T>> Tap<T>(this Task<Result<T>> task, Action action)
    {
        var result = await task;
        return result.Tap(action);
    }

    public static async Task<Result<T>> TapAsync<T>(this Task<Result<T>> task, Func<T, Task> asyncAction)
    {
        var result = await task;
        return await result.TapAsync(asyncAction);
    }

    public static async Task<Result<T>> TapAsync<T>(this Task<Result<T>> task, Func<Task> asyncAction)
    {
        var result = await task;
        return await result.TapAsync(asyncAction);
    }

    public static async Task<Result> Tap(this Task<Result> task, Action action)
    {
        var result = await task;
        return result.Tap(action);
    }

    public static async Task<Result> TapAsync(this Task<Result> task, Func<Task> asyncAction)
    {
        var result = await task;
        return await result.TapAsync(asyncAction);
    }

    public static IEnumerable<T> Map<T>(this IEnumerable<Result<T>> results, Func<T, T> mapper) => results
        .Where(result => result.IsSuccess)
        .Select(result => mapper(result.Value!));

    public static IEnumerable<TOut> Bind<TIn, TOut>(this IEnumerable<Result<TIn>> results, Func<TIn, Result<TOut>> binder) => results
        .Where(result => result.IsSuccess)
        .Select(result => binder(result.Value!))
        .Where(bindResult => bindResult.IsSuccess)
        .Select(bindResult => bindResult.Value!);

    public static IEnumerable<T> Match<T>(this IEnumerable<Result<T>> results, Func<T, T> onSuccess, Func<Error, T> onFailure) =>
        results.Select(result =>
            result.IsSuccess
                ? onSuccess(result.Value!)
                : onFailure(result.Error!));

    public static async Task<IEnumerable<TOut>> MapAsync<TIn, TOut>(this IEnumerable<Result<TIn>> results,
        Func<TIn, Task<TOut>> asyncMapper)
    {
        var resultList = new List<TOut>();
        foreach (var result in results.Where(r => r.IsSuccess))
        {
            var mappedValue = await asyncMapper(result.Value!);
            resultList.Add(mappedValue);
        }

        return resultList;
    }

    public static Result Combine(this IEnumerable<Result> results)
    {
        foreach (var result in results)
            if (!result.IsSuccess)
                return Result.Failure(result.Error!);
        return Result.Success();
    }

    public static Result<IEnumerable<T>> Combine<T>(this IEnumerable<Result<T>> results)
    {
        var values = new List<T>();
        foreach (var result in results)
        {
            if (!result.IsSuccess)
                return Result<IEnumerable<T>>.Failure(result.Error!);

            values.Add(result.Value!);
        }

        return Result<IEnumerable<T>>.Success(values);
    }

    public static async Task<Result> CombineAsync(this IEnumerable<Task<Result>> tasks)
    {
        foreach (var task in tasks)
        {
            var result = await task;
            if (!result.IsSuccess) return Result.Failure(result.Error!);
        }

        return Result.Success();
    }

    public static async Task<Result<IEnumerable<T>>> CombineAsync<T>(this IEnumerable<Task<Result<T>>> tasks)
    {
        var results = new List<T>();
        foreach (var task in tasks)
        {
            var result = await task;
            if (!result.IsSuccess) return Result<IEnumerable<T>>.Failure(result.Error!);

            results.Add(result.Value!);
        }

        return Result<IEnumerable<T>>.Success(results);
    }

    public static async Task<IEnumerable<T>> MapAsync<T>(this IEnumerable<Task<Result<T>>> tasks, Func<T, Task<T>> mapper)
    {
        var results = new List<T>();
        foreach (var task in tasks)
        {
            var result = await task;
            if (!result.IsSuccess) continue;
            var mappedValue = await mapper(result.Value!);
            results.Add(mappedValue);
        }

        return results;
    }

    public static async Task<IEnumerable<TOut>> BindAsync<TIn, TOut>(
        this IEnumerable<Task<Result<TIn>>> tasks,
        Func<TIn, Task<Result<TOut>>> binder)
    {
        var results = new List<TOut>();
        foreach (var task in tasks)
        {
            var result = await task;
            if (!result.IsSuccess) continue;
            var boundResult = await binder(result.Value!);
            if (boundResult.IsSuccess)
                results.Add(boundResult.Value!);
        }

        return results;
    }

    public static async Task<Result> TryExecuteAsync(Func<Task> operation)
    {
        try
        {
            await operation();
            return Result.Success();
        }
        catch (Exception e)
        {
            return Result.Failure(e);
        }
    }

    public static async Task<Result<T>> TryExecuteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            var result = await operation();
            return Result<T>.Success(result);
        }
        catch (Exception e)
        {
            return Result<T>.Failure(e);
        }
    }

    public static Result TryExecute(Action operation)
    {
        try
        {
            operation();
            return Result.Success();
        }
        catch (Exception e)
        {
            return Result.Failure(e);
        }
    }

    public static Result<T> TryExecute<T>(Func<T> operation)
    {
        try
        {
            var result = operation();
            return Result<T>.Success(result);
        }
        catch (Exception e)
        {
            return Result<T>.Failure(e);
        }
    }

    public static Result<T> Tap<T>(this Result<T> result, Action<T> action)
    {
        if (result.IsSuccess) action(result.Value!);
        return result;
    }

    public static Result<T> TapResult<T>(this Result<T> result, Func<T, Result> action)
    {
        if (!result.IsSuccess) return result;

        var actionResult = action(result.Value!);
        return actionResult.IsSuccess ? result : Result<T>.Failure(actionResult.Error!);
    }

    public static Result TapResult(this Result result, Func<Result> action) => !result.IsSuccess ? result : action();

    public static Result Tap(this Result result, Action action)
    {
        if (result.IsSuccess)
            action();
        return result;
    }

    public static async Task<Result> TapAsync(this Result result, Func<Task> asyncAction)
    {
        if (!result.IsSuccess) return result;
        await asyncAction();
        return result;
    }


    public static async Task<Result<T>> TapAsync<T>(this Result<T> result, Func<T, Task> asyncAction)
    {
        if (!result.IsSuccess) return result;
        await asyncAction(result.Value!);
        return result;
    }

    public static async Task<Result<T>> TapAsync<T>(this Result<T> result, Func<Task> asyncAction)
    {
        if (!result.IsSuccess) return result;
        await asyncAction();
        return result;
    }

    public static async Task<Result<T>> TapResultAsync<T>(this Result<T> result, Func<T, Task<Result>> action)
    {
        if (!result.IsSuccess) return result;

        var actionResult = await action(result.Value!);
        return actionResult.IsSuccess ? result : Result<T>.Failure(actionResult.Error!);
    }

    public static async Task<Result> TapResultAsync(this Result result, Func<Task<Result>> action)
    {
        if (!result.IsSuccess) return result;

        return await action();
    }

    public static Result<T> EnsureAll<T>(this Result<T> result, params (Func<T, bool> predicate, Error error)[] validations)
    {
        if (!result.IsSuccess) return result;

        foreach (var (predicate, error) in validations)
            if (!predicate(result.Value!))
                return Result<T>.Failure(error);

        return result;
    }

    public static Result EnsureAll(this Result result, params (Func<bool> predicate, Error error)[] validations)
    {
        if (!result.IsSuccess) return result;

        foreach (var (predicate, error) in validations)
            if (!predicate())
                return Result.Failure(error);

        return result;
    }

    public static Result<T> Flatten<T>(this Result<Result<T>> nestedResult) =>
        nestedResult.IsSuccess ? nestedResult.Value : Result<T>.Failure(nestedResult.Error!);

    public static Result Flatten(this Result<Result> nestedResult) =>
        nestedResult.IsSuccess ? nestedResult.Value : Result.Failure(nestedResult.Error!);

    public static async Task<Result> TryExecuteAsync(Func<ValueTask> operation)
    {
        try
        {
            await operation();
            return Result.Success();
        }
        catch (Exception e)
        {
            return Result.Failure(e);
        }
    }

    public static async Task<Result<T>> TryExecuteAsync<T>(Func<ValueTask<T>> operation)
    {
        try
        {
            var result = await operation();
            return Result<T>.Success(result);
        }
        catch (Exception e)
        {
            return Result<T>.Failure(e);
        }
    }

    public static Result<T> MapError<T>(this Result<T> result, Func<Error, Error> errorMapper) =>
        result.IsSuccess ? result : Result<T>.Failure(errorMapper(result.Error!));

    public static async Task<Result<T>> MapErrorAsync<T>(this Result<T> result, Func<Error, Task<Error>> errorMapper) =>
        result.IsSuccess ? result : Result<T>.Failure(await errorMapper(result.Error!));

    public static async Task<Result<T>> MapError<T>(this Task<Result<T>> task, Func<Error, Error> errorMapper)
    {
        var result = await task;
        return result.MapError(errorMapper);
    }

    public static Result MapError(this Result result, Func<Error, Error> errorMapper) =>
        result.IsSuccess ? result : Result.Failure(errorMapper(result.Error!));

    public static async Task<Result> MapErrorAsync(this Result result, Func<Error, Task<Error>> errorMapper) =>
        result.IsSuccess ? result : Result.Failure(await errorMapper(result.Error!));

    public static async Task<Result> MapError(this Task<Result> task, Func<Error, Error> errorMapper)
    {
        var result = await task;
        return result.MapError(errorMapper);
    }

    /// <summary>
    ///     Converts a <see cref="Result{T}" /> into a non-generic <see cref="Result" /> while preserving failure details.
    /// </summary>
    /// <remarks>
    ///     Useful at the end of fluent pipelines where the success value is not needed. Avoid chaining
    ///     <c>.Bind(_ =&gt; Result.Success())</c> solely to drop the value; call <c>.ToResult()</c> instead.
    /// </remarks>
    public static Result ToResult<T>(this Result<T> result) =>
        result.IsSuccess
            ? Result.Success()
            : Result.Failure(result.EnsureFailureHasError(DefaultConvertFailureErrorFactory).Error!);

    /// <summary>
    ///     Asynchronously converts a <see cref="Task{Result}" /> returning value into a non-generic <see cref="Result" />.
    /// </summary>
    public static async Task<Result> ToResult<T>(this Task<Result<T>> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var result = await task;
        return result.ToResult();
    }

    public static Result EnsureFailureHasError(this Result result, Func<Error> fallbackErrorFactory)
    {
        ArgumentNullException.ThrowIfNull(fallbackErrorFactory);
        return result.IsSuccess || result.Error is not null
            ? result
            : Result.Failure(fallbackErrorFactory());
    }

    public static Result<T> EnsureFailureHasError<T>(this Result<T> result, Func<Error> fallbackErrorFactory)
    {
        ArgumentNullException.ThrowIfNull(fallbackErrorFactory);
        return result.IsSuccess || result.Error is not null
            ? result
            : Result<T>.Failure(fallbackErrorFactory());
    }

    public static Result Ensure(Func<bool> predicate, Error error) =>
        Ensure(predicate, () => error);

    public static Result Ensure(Func<bool> predicate, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(errorFactory);
        return predicate()
            ? Result.Success()
            : Result.Failure(errorFactory());
    }

    public static Task<Result> EnsureAsync(Func<Task<bool>> predicate, Error error) =>
        EnsureAsync(predicate, () => error);

    public static async Task<Result> EnsureAsync(Func<Task<bool>> predicate, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(errorFactory);
        return await predicate()
            ? Result.Success()
            : Result.Failure(errorFactory());
    }

    public static Task<Result> FromCondition(Func<Task<bool>> predicate, Error error) =>
        FromCondition(predicate, () => error);

    public static async Task<Result> FromCondition(Func<Task<bool>> predicate, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(errorFactory);
        return await predicate()
            ? Result.Success()
            : Result.Failure(errorFactory());
    }

    public static Result FromCondition(bool condition, Error error) =>
        condition ? Result.Success() : Result.Failure(error);

    public static Result FromCondition(bool condition, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(errorFactory);
        return condition ? Result.Success() : Result.Failure(errorFactory());
    }

    public static Result FromCondition(Func<bool> predicate, Error error)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return FromCondition(predicate(), error);
    }

    public static Result FromCondition(Func<bool> predicate, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return FromCondition(predicate(), errorFactory);
    }

    public static Result<T> FromNullable<T>(T? value, Error error) =>
        value is null ? Result<T>.Failure(error) : Result<T>.Success(value);

    public static Result<T> FromNullable<T>(T? value, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(errorFactory);
        return value is null ? Result<T>.Failure(errorFactory()) : Result<T>.Success(value);
    }

    public static async Task<Result<T>> FromNullableAsync<T>(Task<T?> valueTask, Func<Error> errorFactory)
    {
        ArgumentNullException.ThrowIfNull(valueTask);
        ArgumentNullException.ThrowIfNull(errorFactory);
        var value = await valueTask;
        return value is null ? Result<T>.Failure(errorFactory()) : Result<T>.Success(value);
    }

    public static Result<T> EnsureHasValue<T>(this Result<T> result, Func<Error> missingValueErrorFactory)
    {
        ArgumentNullException.ThrowIfNull(missingValueErrorFactory);
        if (result.IsFailure) return result.EnsureFailureHasError(missingValueErrorFactory);
        return result.Value is not null ? result : Result<T>.Failure(missingValueErrorFactory());
    }

    public static Result<T> EnsureSuccessWithValue<T>(
        this Result<T> result,
        Func<Error> failureErrorFactory,
        Func<Error> missingValueErrorFactory)
    {
        ArgumentNullException.ThrowIfNull(failureErrorFactory);
        ArgumentNullException.ThrowIfNull(missingValueErrorFactory);
        var normalized = result.EnsureFailureHasError(failureErrorFactory);
        return normalized.IsFailure ? normalized : normalized.EnsureHasValue(missingValueErrorFactory);
    }

    public static Error GetFailureError(this Result result, Func<Error> fallbackErrorFactory) =>
        result.EnsureFailureHasError(fallbackErrorFactory).Error!;

    public static Error GetFailureError<T>(this Result<T> result, Func<Error> fallbackErrorFactory) =>
        result.EnsureFailureHasError(fallbackErrorFactory).Error!;

    public static Result<TResult> ConvertFailure<TResult>(this Result result, Func<Error>? fallbackErrorFactory = null) =>
        ConvertFailure<TResult>((IResult)result, fallbackErrorFactory);

    public static Result<TTarget> ConvertFailure<TSource, TTarget>(this Result<TSource> result, Func<Error>? fallbackErrorFactory = null) =>
        ConvertFailure<TTarget>((IResult)result, fallbackErrorFactory);

    public static Result ConvertFailure<TSource>(this Result<TSource> result, Func<Error>? fallbackErrorFactory = null)
    {
        if (result.IsSuccess)
            throw new InvalidOperationException("ConvertFailure can only be called on a failed Result.");

        var normalized = result.EnsureFailureHasError(fallbackErrorFactory ?? DefaultConvertFailureErrorFactory);
        return Result.Failure(normalized.Error!);
    }

    public static Result<TTarget> ConvertFailure<TTarget>(this IResult result, Func<Error>? fallbackErrorFactory = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess)
            throw new InvalidOperationException("ConvertFailure can only be called on a failed Result.");

        var error = result.Error ?? (fallbackErrorFactory ?? DefaultConvertFailureErrorFactory)();
        return Result<TTarget>.Failure(error);
    }


    internal static Result<T> Switch<T>(this Result<T> result, Action<T> onSuccess, Action<Error> onFailure)
    {
        if (result.IsSuccess)
            onSuccess(result.Value!);
        else
            onFailure(result.Error!);

        return result;
    }

    public static async Task<Result<T>> SwitchAsync<T>(this Result<T> result, Func<T, Task> onSuccess, Func<Error, Task> onFailure)
    {
        if (result.IsSuccess)
            await onSuccess(result.Value!);
        else
            await onFailure(result.Error!);

        return result;
    }

    public static async Task<Result<T>> Switch<T>(this Task<Result<T>> task, Action<T> onSuccess, Action<Error> onFailure)
    {
        var result = await task;
        return result.Switch(onSuccess, onFailure);
    }

    internal static TResult Switch<T, TResult>(this Result<T> result, Func<T, TResult> onSuccess, Func<Error, TResult> onFailure) =>
        result.IsSuccess ? onSuccess(result.Value!) : onFailure(result.Error!);

    public static async Task<TResult> SwitchAsync<T, TResult>(this Result<T> result, Func<T, Task<TResult>> onSuccess,
        Func<Error, Task<TResult>> onFailure) =>
        result.IsSuccess ? await onSuccess(result.Value!) : await onFailure(result.Error!);

    public static async Task<TResult> Switch<T, TResult>(this Task<Result<T>> task, Func<T, TResult> onSuccess, Func<Error, TResult> onFailure)
    {
        var result = await task;
        return result.Switch(onSuccess, onFailure);
    }

    public static Error? GetErrorOrDefault<T>(this Result<T> result) =>
        result.IsFailure ? result.Error : null;

    public static Error? GetErrorOrDefault(this Result result) =>
        result.IsFailure ? result.Error : null;

    public static Error? GetErrorOrDefault(this IResult result) =>
        result.IsFailure ? result.Error : null;

    public static bool IsSuccess(this IResult result) => result.IsSuccess;

    public static bool IsFailure(this IResult result) => result.IsFailure;

    /// <summary>
    ///     Gets the value of the result, throwing an exception if the result is a failure.
    /// </summary>
    /// <param name="result">The result to get the value from.</param>
    /// <returns>The value if successful.</returns>
    /// <exception cref="ResultFailureException">Thrown when the result is a failure.</exception>
    public static T GetValueOrThrow<T>(this Result<T> result) =>
        result.IsSuccess ? result.Value! : throw new ResultFailureException(result.Error!);
}

#pragma warning restore CS8604
