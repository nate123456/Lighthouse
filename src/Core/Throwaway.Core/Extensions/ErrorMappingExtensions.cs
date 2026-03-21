namespace Throwaway.Core.Extensions;

/// <summary>
///     Provides extension methods for Error mapping that enable clean, functional error transformation patterns.
///     These extensions complement the existing Result.MapError functionality with specialized error code mapping.
/// </summary>
/// <remarks>
///     <para>
///         These extensions are designed for scenarios where you need to transform errors from one domain
///         to another while preserving the original error message. Common use cases include:
///         - Domain errors → Contract/API errors
///         - Internal errors → Public-facing errors
///         - Layer-specific error transformations
///     </para>
///     <para>
///         <strong>Design Philosophy:</strong> Keep the original error message (context) but change the
///         error code (classification) to match the target domain's error taxonomy.
///     </para>
/// </remarks>
public static class ErrorMappingExtensions
{
    /// <summary>
    ///     Maps an error to a new error code while preserving the original message.
    ///     This is the fundamental building block for error domain transformations.
    /// </summary>
    /// <typeparam name="TEnum">The target error code enum type.</typeparam>
    /// <param name="error">The source error to map.</param>
    /// <param name="targetCode">The target error code.</param>
    /// <returns>A new Error with the original message but new error code.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var domainError = Error.Create(UserDomainErrors.InvalidEmail, "user@invalid");
    ///     var contractError = domainError.MapTo(UserContractErrors.InvalidInput);
    ///     // Result: Error with message "Email 'user@invalid' is invalid" but code UserContractErrors.InvalidInput
    ///     </code>
    /// </remarks>
    public static Error MapTo<TEnum>(this Error error, TEnum targetCode) where TEnum : Enum =>
        new(error.Message, targetCode);

    /// <summary>
    ///     Maps an error using a dictionary of code mappings. Returns the original error if no mapping is found.
    ///     This is useful for bulk configuration-based error mapping scenarios.
    /// </summary>
    /// <param name="error">The source error to map.</param>
    /// <param name="mappings">Dictionary mapping source error codes to target error codes.</param>
    /// <returns>Mapped error if a mapping exists, otherwise the original error.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var mappings = new Dictionary&lt;Enum, Enum&gt;
    ///     {
    ///         [UserDomainErrors.InvalidEmail] = UserContractErrors.InvalidInput,
    ///         [UserDomainErrors.EmailTaken] = UserContractErrors.AlreadyExists
    ///     };
    ///     var mappedError = domainError.MapUsing(mappings);
    ///     </code>
    /// </remarks>
    public static Error MapUsing(this Error error, IReadOnlyDictionary<Enum, Enum> mappings) =>
        mappings.TryGetValue(error.Code, out var targetCode) ? error.MapTo(targetCode) : error;

    /// <summary>
    ///     Checks if an error belongs to a contract/API error namespace.
    ///     Uses namespace convention to determine if an error is already externally-facing.
    /// </summary>
    /// <param name="error">The error to check.</param>
    /// <returns>True if the error code's namespace contains "Contracts.Errors", false otherwise.</returns>
    /// <remarks>
    ///     <para>
    ///         This method assumes a naming convention where contract/API errors are in namespaces
    ///         containing "Contracts.Errors". This helps avoid double-transformation of errors.
    ///     </para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var domainError = Error.Create(UserDomainErrors.InvalidEmail, "test");
    ///     var contractError = Error.Create(UserContractErrors.InvalidInput, "test");
    ///     
    ///     domainError.IsContractError();   // false
    ///     contractError.IsContractError(); // true
    ///     </code>
    /// </remarks>
    public static bool IsContractError(this Error error) =>
        error.Code.GetType().Namespace?.Contains("Contracts.Errors") == true;

    /// <summary>
    ///     Creates a fluent mapping builder for conditional error mapping.
    ///     Provides a more readable syntax for complex mapping scenarios.
    /// </summary>
    /// <param name="error">The source error to potentially map.</param>
    /// <returns>An ErrorMappingBuilder for fluent mapping operations.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var mappedError = error
    ///         .MapWhen(UserDomainErrors.InvalidEmail, UserContractErrors.InvalidInput)
    ///         .MapWhen(UserDomainErrors.EmailTaken, UserContractErrors.AlreadyExists)
    ///         .OrMapTo(UserContractErrors.UnknownError); // fallback
    ///     </code>
    /// </remarks>
    public static ErrorMappingBuilder MapWhen<TSource, TTarget>(this Error error, TSource sourceCode, TTarget targetCode)
        where TSource : Enum where TTarget : Enum =>
        new(error, error.Code.Equals(sourceCode) ? error.MapTo(targetCode) : error);
}

/// <summary>
///     Fluent builder for conditional error mapping operations.
///     Enables clean, readable error transformation chains.
/// </summary>
/// <param name="OriginalError">The original source error.</param>
/// <param name="CurrentError">The current state of the error (may have been mapped).</param>
public readonly record struct ErrorMappingBuilder(Error OriginalError, Error CurrentError)
{
    /// <summary>
    ///     Initializes a new mapping builder with the same error for both original and current.
    /// </summary>
    public ErrorMappingBuilder(Error error) : this(error, error) { }

    /// <summary>
    ///     Conditionally maps the error if the original error code matches the source code.
    ///     Only applies if no previous mapping has occurred.
    /// </summary>
    /// <typeparam name="TSource">The source error code enum type.</typeparam>
    /// <typeparam name="TTarget">The target error code enum type.</typeparam>
    /// <param name="sourceCode">The error code to match against.</param>
    /// <param name="targetCode">The target error code to map to.</param>
    /// <returns>A new ErrorMappingBuilder with the potentially mapped error.</returns>
    public ErrorMappingBuilder MapWhen<TSource, TTarget>(TSource sourceCode, TTarget targetCode)
        where TSource : Enum where TTarget : Enum
    {
        // Only apply mapping if we haven't already mapped (CurrentError == OriginalError)
        if (ReferenceEquals(CurrentError, OriginalError) && OriginalError.Code.Equals(sourceCode))
            return new ErrorMappingBuilder(OriginalError, OriginalError.MapTo(targetCode));

        return this;
    }

    /// <summary>
    ///     Provides a fallback mapping if no previous mappings have been applied.
    ///     Use this as the final step in a mapping chain to ensure all errors are handled.
    /// </summary>
    /// <typeparam name="TTarget">The fallback target error code enum type.</typeparam>
    /// <param name="fallbackCode">The fallback error code to use.</param>
    /// <returns>The final mapped error.</returns>
    public Error OrMapTo<TTarget>(TTarget fallbackCode) where TTarget : Enum =>
        ReferenceEquals(CurrentError, OriginalError) ? OriginalError.MapTo(fallbackCode) : CurrentError;

    /// <summary>
    ///     Returns the current error state, whether mapped or original.
    ///     Use this to complete the mapping chain without a fallback.
    /// </summary>
    /// <returns>The current error (mapped if any mappings applied, otherwise original).</returns>
    public Error Build() => CurrentError;

    /// <summary>
    ///     Implicit conversion to Error for convenient usage in return statements.
    /// </summary>
    public static implicit operator Error(ErrorMappingBuilder builder) => builder.Build();
}