using System;

namespace Throwaway.Core.Extensions;

public sealed class ResultRetryOptions
{
    private readonly Func<int, TimeSpan>? _delayFactory;
    private readonly bool _useJitter;

    private ResultRetryOptions(int maxAttempts, TimeSpan baseDelay, Func<int, TimeSpan>? delayFactory, bool useJitter)
    {
        if (maxAttempts <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), "Retry attempts must be greater than zero.");

        MaxAttempts = maxAttempts;
        BaseDelay = baseDelay < TimeSpan.Zero ? TimeSpan.Zero : baseDelay;
        _delayFactory = delayFactory;
        _useJitter = useJitter;
    }

    public int MaxAttempts { get; }

    public TimeSpan BaseDelay { get; }

    public static ResultRetryOptions Linear(int maxAttempts = 3, TimeSpan? delay = null)
    {
        var appliedDelay = delay ?? TimeSpan.FromMilliseconds(200);
        return new(maxAttempts, appliedDelay, _ => appliedDelay, false);
    }

    public static ResultRetryOptions Exponential(int maxAttempts = 3, TimeSpan? baseDelay = null, bool useJitter = true)
    {
        var delay = baseDelay ?? TimeSpan.FromMilliseconds(250);
        return new(maxAttempts, delay, attempt => TimeSpan.FromMilliseconds(delay.TotalMilliseconds * Math.Pow(2, attempt - 1)), useJitter);
    }

    internal TimeSpan GetDelay(int attempt)
    {
        var computed = _delayFactory?.Invoke(attempt) ?? BaseDelay;
        if (computed <= TimeSpan.Zero)
            return TimeSpan.Zero;

        if (!_useJitter)
            return computed;

        var jitter = computed.TotalMilliseconds * 0.25 * Random.Shared.NextDouble();
        return TimeSpan.FromMilliseconds(computed.TotalMilliseconds + jitter);
    }
}
