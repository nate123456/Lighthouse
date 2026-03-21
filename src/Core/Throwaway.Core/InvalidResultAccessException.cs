namespace Throwaway.Core;

public sealed class InvalidResultAccessException : InvalidOperationException
{
    public InvalidResultAccessException()
        : base("Cannot access Value on a failed Result. Check IsSuccess before accessing Value or use Match/Switch pattern for safe access.")
    {
    }

    public InvalidResultAccessException(bool accessingError = false)
        : base(
            accessingError
                ? "Cannot access Error on a successful Result. Check IsFailure before accessing Error or use Match/Switch pattern for safe access."
                : "Cannot access Value on a failed Result. Check IsSuccess before accessing Value or use Match/Switch pattern for safe access.")
    {
    }

    public InvalidResultAccessException(string message)
        : base(message)
    {
    }

    public InvalidResultAccessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}