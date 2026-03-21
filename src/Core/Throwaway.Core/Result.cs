namespace Throwaway.Core;

/// <summary>
///     Base interface for all Result types, providing access to success/failure state and error information.
/// </summary>
public interface IResult
{
    /// <summary>
    ///     Indicates whether the operation succeeded.
    /// </summary>
    bool IsSuccess { get; }

    /// <summary>
    ///     Indicates whether the operation failed.
    /// </summary>
    bool IsFailure { get; }

    /// <summary>
    ///     Gets the error if the result is a failure, otherwise null.
    /// </summary>
    Error? Error { get; }

    /// <summary>
    ///     Attempts to get the error from the result.
    /// </summary>
    /// <param name="error">When this method returns, contains the error if the result is a failure; otherwise, null.</param>
    /// <returns>true if the result is a failure and has an error; otherwise, false.</returns>
    bool TryGetError(out Error? error);
}

/// <summary>
///     Interface for Result types that carry a value, extending the base Result interface.
/// </summary>
/// <typeparam name="T">The type of value contained in successful results.</typeparam>
public interface IResult<T> : IResult
{
    /// <summary>
    ///     Gets the value if the result is successful, otherwise throws an exception.
    /// </summary>
    T? Value { get; }

    /// <summary>
    ///     Gets the value of the result, or returns the default value for T if the result is a failure.
    /// </summary>
    T? GetValueOrDefault();

    /// <summary>
    ///     Gets the value of the result, or returns the specified default value if the result is a failure.
    /// </summary>
    /// <param name="defaultValue">The value to return if the result is a failure.</param>
    T GetValueOrDefault(T defaultValue);

    /// <summary>
    ///     Attempts to get the value from the result.
    /// </summary>
    /// <param name="value">The value if successful, otherwise default(T).</param>
    /// <returns>True if the result is successful, false otherwise.</returns>
    bool TryGetValue(out T? value);
}

/// <summary>
///     Exception thrown when attempting to access the value of a failed result.
/// </summary>
public sealed class ResultFailureException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the ResultFailureException class.
    /// </summary>
    /// <param name="error">The error that caused the result to fail.</param>
    public ResultFailureException(Error error) : base(error.Message) => Error = error;

    /// <summary>
    ///     Initializes a new instance of the ResultFailureException class.
    /// </summary>
    /// <param name="error">The error that caused the result to fail.</param>
    /// <param name="innerException">The exception that is the cause of the current exception.</param>
    public ResultFailureException(Error error, Exception innerException) : base(error.Message, innerException) => Error = error;

    /// <summary>
    ///     Gets the error that caused the result to fail.
    /// </summary>
    public Error Error { get; }
}

/// <summary>
///     Represents the result of an operation that can either succeed with a value or fail with an error.
///     This type encourages functional error handling patterns over exception-based approaches.
/// </summary>
/// <typeparam name="T">The type of value contained in a successful result.</typeparam>
/// <remarks>
///     <para>
///         The Result type is designed to make error handling explicit and safe. Instead of relying on
///         exceptions or null checks, operations return a Result that clearly indicates success or failure.
///     </para>
///     <para>
///         For developers new to functional patterns: Think of Result as a container that holds either
///         a successful value OR an error, but never both. Use the fluent methods (Map, Bind, Match)
///         to safely work with the contained value without risking exceptions.
///     </para>
/// </remarks>
public readonly record struct Result<T> : IResult<T>
{
    private readonly Error? _error;
    private readonly T? _value;

    /// <summary>
    ///     Indicates whether the operation succeeded.
    ///     <strong>Avoid using this directly in business logic.</strong>
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ Discouraged Usage Pattern:</strong>
    ///     </para>
    ///     <code>
    ///     if (result.IsSuccess)
    ///     {
    ///         var value = result.Value; // Risky! Could throw if IsSuccess changes
    ///         // ... use value
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>✅ Preferred Functional Pattern:</strong>
    ///     </para>
    ///     <code>
    ///     result.Match(
    ///         onSuccess: value => ProcessValue(value),
    ///         onFailure: error => HandleError(error)
    ///     );
    ///     </code>
    ///     <para>
    ///         Use fluent methods like <see cref="Match{TResult}(Func{T, TResult}, Func{Error, TResult})" />,
    ///         <see cref="Map{TResult}(Func{T, TResult})" />, or <see cref="Bind{TResult}(Func{T, Result{TResult}})" />
    ///         instead of checking this property directly.
    ///     </para>
    /// </remarks>
    public required bool IsSuccess { get; init; }

    /// <summary>
    ///     Gets the value if the result is successful, otherwise throws an exception.
    ///     <strong>Strongly discouraged for use in business logic.</strong>
    /// </summary>
    /// <exception cref="InvalidResultAccessException">Thrown when accessing Value on a failed result.</exception>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ This property is dangerous and should be avoided in business logic!</strong>
    ///     </para>
    ///     <para>
    ///         Direct value access can throw exceptions and makes error handling implicit.
    ///         This property is primarily intended for framework code, testing, or scenarios where
    ///         you have already verified success through other means.
    ///     </para>
    ///     <para>
    ///         <strong>Instead of:</strong>
    ///     </para>
    ///     <code>
    ///     if (result.IsSuccess)
    ///     {
    ///         return result.Value.ToString(); // Risky!
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>Use functional patterns:</strong>
    ///     </para>
    ///     <code>
    ///     // Safe transformation with Map
    ///     return result.Map(value => value.ToString());
    ///     
    ///     // Safe access with TryGetValue
    ///     if (result.TryGetValue(out var value))
    ///     {
    ///         return value.ToString();
    ///     }
    ///     
    ///     // Safe handling with Match
    ///     return result.Match(
    ///         value => value.ToString(),
    ///         error => "Error occurred"
    ///     );
    ///     </code>
    ///     <para>
    ///         See <see cref="TryGetValue(out T?)" />, <see cref="Map{TResult}(Func{T, TResult})" />,
    ///         <see cref="Match{TResult}(Func{T, TResult}, Func{Error, TResult})" />, or
    ///         <see cref="GetValueOrDefault()" /> for safer alternatives.
    ///     </para>
    /// </remarks>
    public T? Value
    {
        get => IsSuccess ? _value : throw new InvalidResultAccessException();
        private init => _value = value;
    }

    /// <summary>
    ///     Gets the error if the result is a failure, otherwise throws an exception.
    ///     <strong>Discouraged for direct use in business logic.</strong>
    /// </summary>
    /// <exception cref="InvalidResultAccessException">Thrown when accessing Error on a successful result.</exception>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ Direct error access should be avoided in business logic!</strong>
    ///     </para>
    ///     <para>
    ///         This property throws an exception when accessed on successful results.
    ///         Prefer functional patterns that handle both success and failure cases safely.
    ///     </para>
    ///     <para>
    ///         <strong>Instead of:</strong>
    ///     </para>
    ///     <code>
    ///     if (result.IsFailure)
    ///     {
    ///         Console.WriteLine(result.Error.Message); // Risky!
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>Use safer alternatives:</strong>
    ///     </para>
    ///     <code>
    ///     // Safe access with TryGetError
    ///     if (result.TryGetError(out var error))
    ///     {
    ///         Console.WriteLine(error.Message);
    ///     }
    ///     
    ///     // Comprehensive handling with Match
    ///     result.Match(
    ///         value => ProcessSuccess(value),
    ///         error => LogError(error.Message)
    ///     );
    ///     </code>
    ///     <para>
    ///         See <see cref="TryGetError(out Error?)" /> or
    ///         <see cref="Match{TResult}(Func{T, TResult}, Func{Error, TResult})" /> for safer error handling.
    ///     </para>
    /// </remarks>
    public Error? Error
    {
        get => IsSuccess ? throw new InvalidResultAccessException(true) : _error;
        private init => _error = value;
    }

    /// <summary>
    ///     Indicates whether the operation failed.
    ///     <strong>Avoid using this directly in business logic.</strong>
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ Discouraged Usage Pattern:</strong>
    ///     </para>
    ///     <code>
    ///     if (result.IsFailure)
    ///     {
    ///         HandleError(result.Error); // Risky! Could throw if IsFailure logic changes
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>✅ Preferred Functional Pattern:</strong>
    ///     </para>
    ///     <code>
    ///     result.Match(
    ///         onSuccess: value => ProcessValue(value),
    ///         onFailure: error => HandleError(error)
    ///     );
    ///     </code>
    ///     <para>
    ///         This is simply the inverse of <see cref="IsSuccess" />. Prefer functional methods
    ///         like <see cref="Match{TResult}(Func{T, TResult}, Func{Error, TResult})" /> or
    ///         <see cref="TryGetError(out Error?)" /> for safer error handling.
    ///     </para>
    /// </remarks>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    ///     Creates a successful result containing the specified value.
    /// </summary>
    /// <param name="value">The value to wrap in a successful result.</param>
    /// <returns>A new successful <see cref="Result{T}" /> containing the value.</returns>
    /// <remarks>
    ///     <para>This is a factory method for creating successful results.</para>
    ///     <code>
    ///     var result = Result&lt;string&gt;.Success("Hello, World!");
    ///     // result.IsSuccess == true
    ///     // result.Value == "Hello, World!"
    ///     </code>
    ///     <para>
    ///         You can also use implicit conversion from the value type:
    ///     </para>
    ///     <code>
    ///     Result&lt;string&gt; result = "Hello, World!"; // Implicitly creates Success
    ///     </code>
    /// </remarks>
    public static Result<T> Success(T value) => new() { IsSuccess = true, Value = value };

    /// <summary>
    ///     Creates a failed result containing the specified error.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <returns>A new failed <see cref="Result{T}" /> containing the error.</returns>
    /// <remarks>
    ///     <para>This is a factory method for creating failed results.</para>
    ///     <code>
    ///     var error = Error.Create(MyErrorCode.ValidationFailed, "Invalid input");
    ///     var result = Result&lt;string&gt;.Failure(error);
    ///     // result.IsSuccess == false
    ///     // result.IsFailure == true
    ///     </code>
    ///     <para>
    ///         You can also use implicit conversion from Error or enum types:
    ///     </para>
    ///     <code>
    ///     Result&lt;string&gt; result = MyErrorCode.ValidationFailed; // Implicitly creates Failure
    ///     Result&lt;string&gt; result = error; // Implicitly creates Failure from Error
    ///     </code>
    /// </remarks>
    public static Result<T> Failure(Error error) => new() { IsSuccess = false, Error = error };

    /// <summary>
    ///     Transforms the value of a successful result using the provided function.
    ///     If the result is a failure, the error is propagated unchanged.
    ///     <strong>This is the preferred way to transform values safely.</strong>
    /// </summary>
    /// <typeparam name="TResult">The type of the transformed value.</typeparam>
    /// <param name="map">The function to apply to the value if the result is successful.</param>
    /// <returns>
    ///     A new <see cref="Result{TResult}" /> containing the transformed value if successful,
    ///     or the original error if failed.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <strong>✅ Map is the safe way to transform values without exceptions!</strong>
    ///     </para>
    ///     <para>
    ///         Map applies the transformation function only if the result is successful,
    ///         eliminating the need for manual success checks and exception handling.
    ///     </para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result&lt;int&gt; GetNumber() => 42;
    ///     Result&lt;string&gt; GetSquaredAsString() => GetNumber()
    ///         .Map(n => n * n)           // Transforms int to int (42 -> 1764)
    ///         .Map(n => n.ToString());   // Transforms int to string (1764 -> "1764")
    ///     
    ///     // If GetNumber() failed, both Map operations are skipped and error propagates
    ///     </code>
    ///     <para>
    ///         This is much safer than manual checking:
    ///     </para>
    ///     <code>
    ///     // ❌ Manual approach (error-prone):
    ///     var numberResult = GetNumber();
    ///     if (numberResult.IsSuccess)
    ///     {
    ///         var squared = numberResult.Value * numberResult.Value; // Could throw!
    ///         return Result&lt;string&gt;.Success(squared.ToString());
    ///     }
    ///     return Result&lt;string&gt;.Failure(numberResult.Error);
    ///     
    ///     // ✅ Functional approach (safe):
    ///     return GetNumber()
    ///         .Map(n => n * n)
    ///         .Map(n => n.ToString());
    ///     </code>
    /// </remarks>
    public Result<TResult> Map<TResult>(Func<T, TResult> map) => IsSuccess ? Result<TResult>.Success(map(_value!)) : Result<TResult>.Failure(Error!);

    /// <summary>
    ///     Asynchronously transforms the value of a successful result using the provided async function.
    ///     If the result is a failure, the error is propagated unchanged.
    /// </summary>
    /// <typeparam name="TResult">The type of the transformed value.</typeparam>
    /// <param name="asyncMapper">The async function to apply to the value if the result is successful.</param>
    /// <returns>
    ///     A task representing a new <see cref="Result{TResult}" /> containing the transformed value if successful,
    ///     or the original error if failed.
    /// </returns>
    /// <remarks>
    ///     <para>This is the async version of <see cref="Map{TResult}(Func{T, TResult})" />.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result&lt;string&gt; urlResult = "https://api.example.com/data";
    ///     Result&lt;ApiResponse&gt; response = await urlResult
    ///         .MapAsync(url => httpClient.GetAsync(url))         // Task&lt;HttpResponse&gt;
    ///         .MapAsync(response => response.Content.ReadAsStringAsync()); // Task&lt;string&gt;
    ///     </code>
    /// </remarks>
    public async Task<Result<TResult>> MapAsync<TResult>(Func<T, Task<TResult>> asyncMapper) =>
        IsSuccess ? Result<TResult>.Success(await asyncMapper(_value!)) : Result<TResult>.Failure(Error!);

    /// <summary>
    ///     Asynchronously transforms the value using a function that returns a Task&lt;Result&lt;TResult&gt;&gt;.
    ///     This flattens nested results to avoid Result&lt;Result&lt;T&gt;&gt; patterns.
    /// </summary>
    /// <typeparam name="TResult">The type of the result value.</typeparam>
    /// <param name="asyncMapper">The async function that returns a Result.</param>
    /// <returns>A flattened Result containing the transformed value or propagated error.</returns>
    /// <remarks>
    ///     <para>Use this when your transformation function can also fail and returns a Result.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&lt;User&gt;&gt; GetUserAsync(int id) { /* ... */ }
    ///     
    ///     Result&lt;int&gt; userIdResult = GetUserId();
    ///     Result&lt;User&gt; user = await userIdResult.MapAsync(id => GetUserAsync(id));
    ///     // Returns Result&lt;User&gt;, not Result&lt;Result&lt;User&gt;&gt;
    ///     </code>
    /// </remarks>
    public async Task<Result<TResult>> MapAsync<TResult>(Func<T, Task<Result<TResult>>> asyncMapper) =>
        IsSuccess ? await asyncMapper(_value!) : Result<TResult>.Failure(Error!);

    /// <summary>
    ///     Chains operations that can fail by applying a function that returns another Result.
    ///     Also known as "flatMap" in functional programming. This prevents nested Result types.
    ///     <strong>Use this for operations that can fail and need to be chained together.</strong>
    /// </summary>
    /// <typeparam name="TResult">The type of value in the resulting Result.</typeparam>
    /// <param name="bind">A function that takes the current value and returns a new Result.</param>
    /// <returns>
    ///     The result of the bind function if this result is successful,
    ///     otherwise propagates the current error.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <strong>✅ Bind enables safe operation chaining without nested Results!</strong>
    ///     </para>
    ///     <para>
    ///         The key difference between Map and Bind:
    ///         - <strong>Map:</strong> transforms the value (T -> TResult)
    ///         - <strong>Bind:</strong> chains operations that can fail (T -> Result&lt;TResult&gt;)
    ///     </para>
    ///     <para>
    ///         <strong>Example - Processing user input through multiple validation steps:</strong>
    ///     </para>
    ///     <code>
    ///     Result&lt;string&gt; ValidateEmail(string input) { /* ... */ }
    ///     Result&lt;User&gt; CreateUser(string email) { /* ... */ }
    ///     Result&lt;string&gt; SendWelcomeEmail(User user) { /* ... */ }
    ///     
    ///     Result&lt;string&gt; ProcessRegistration(string input) =>
    ///         Result&lt;string&gt;.Success(input)
    ///             .Bind(ValidateEmail)      // string -> Result&lt;string&gt;
    ///             .Bind(CreateUser)         // string -> Result&lt;User&gt;
    ///             .Bind(SendWelcomeEmail);  // User -> Result&lt;string&gt;
    ///     
    ///     // If any step fails, the chain stops and the error propagates
    ///     // Final result is Result&lt;string&gt;, not Result&lt;Result&lt;Result&lt;string&gt;&gt;&gt;
    ///     </code>
    ///     <para>Compare with unsafe manual approach:</para>
    ///     <code>
    ///     // ❌ Manual approach (verbose and error-prone):
    ///     var emailResult = ValidateEmail(input);
    ///     if (!emailResult.IsSuccess) return Result&lt;string&gt;.Failure(emailResult.Error);
    ///     
    ///     var userResult = CreateUser(emailResult.Value);
    ///     if (!userResult.IsSuccess) return Result&lt;string&gt;.Failure(userResult.Error);
    ///     
    ///     return SendWelcomeEmail(userResult.Value);
    ///     </code>
    /// </remarks>
    public Result<TResult> Bind<TResult>(Func<T, Result<TResult>> bind) => IsSuccess ? bind(_value!) : Result<TResult>.Failure(Error!);

    /// <summary>
    ///     Chains a subsequent operation that returns a non-generic <see cref="Result"/> while preserving
    ///     the current failure semantics.
    /// </summary>
    /// <param name="bind">Function executed when the current result is successful.</param>
    /// <returns>
    ///     The result of <paramref name="bind"/> when the current instance is successful; otherwise the
    ///     original failure.
    /// </returns>
    /// <remarks>
    ///     Use this overload when you need to transition from a valued result to a non-valued workflow, e.g.
    ///     <code>
    ///     return consumer.CanProcessEvent(eventType)
    ///         .Bind(canProcess => canProcess ? ExecuteAsync() : Result.Success());
    ///     </code>
    ///     This keeps the failure path explicit without boilerplate null checks or manual conversions.
    /// </remarks>
    public Result Bind(Func<T, Result> bind) => IsSuccess ? bind(_value!) : Result.Failure(Error!);

    /// <summary>
    ///     Asynchronously chains operations that can fail, similar to <see cref="Bind{TResult}(Func{T, Result{TResult}})" />
    ///     but for async operations.
    /// </summary>
    /// <typeparam name="TResult">The type of value in the resulting Result.</typeparam>
    /// <param name="bind">An async function that takes the current value and returns a Task&lt;Result&lt;TResult&gt;&gt;.</param>
    /// <returns>A task representing the result of the bind operation.</returns>
    /// <remarks>
    ///     <para>This is the async version of <see cref="Bind{TResult}(Func{T, Result{TResult}})" />.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&lt;User&gt;&gt; ValidateAndCreateUserAsync(string email) =>
    ///         await Result&lt;string&gt;.Success(email)
    ///             .BindAsync(email => ValidateEmailAsync(email))    // async validation
    ///             .BindAsync(email => CreateUserInDbAsync(email));  // async database operation
    ///     </code>
    /// </remarks>
    public Task<Result<TResult>> BindAsync<TResult>(Func<T, Task<Result<TResult>>> bind) =>
        IsSuccess ? bind(_value!) : Task.FromResult(Result<TResult>.Failure(Error!));

    /// <summary>
    ///     Asynchronously chains operations that don't return a value but can fail.
    ///     This is useful for operations like logging, sending notifications, or cleanup tasks.
    /// </summary>
    /// <param name="bind">An async function that takes the current value and returns a Task&lt;Result&gt; (no value).</param>
    /// <returns>A task representing a Result with no value, indicating success or failure of the operation.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&gt; ProcessUserRegistration(User user) =>
    ///         await Result&lt;User&gt;.Success(user)
    ///             .BindAsync(u => SendWelcomeEmailAsync(u))    // Task&lt;Result&gt; - can fail
    ///             .BindAsync(u => LogUserCreationAsync(u));    // Task&lt;Result&gt; - can fail
    ///     
    ///     // Final result is Result (no value), indicating overall success/failure
    ///     </code>
    /// </remarks>
    public Task<Result> BindAsync(Func<T, Task<Result>> bind) =>
        IsSuccess ? bind(_value!) : Task.FromResult(Result.Failure(Error!));

    /// <summary>
    ///     Provides safe, comprehensive handling of both success and failure cases.
    ///     This is often the best choice for consuming Results in application logic.
    ///     <strong>Strongly recommended over direct property access!</strong>
    /// </summary>
    /// <typeparam name="TResult">The type returned by both success and failure handlers.</typeparam>
    /// <param name="onSuccess">Function to execute if the result is successful. Receives the value.</param>
    /// <param name="onFailure">Function to execute if the result is a failure. Receives the error.</param>
    /// <returns>The result of either the success or failure function.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>✅ Match forces you to handle both success and failure cases explicitly!</strong>
    ///     </para>
    ///     <para>
    ///         Match is the functional programming equivalent of a switch statement for Results.
    ///         It ensures you always handle both cases and eliminates the possibility of
    ///         forgetting to check for errors or accessing properties unsafely.
    ///     </para>
    ///     <para>
    ///         <strong>Example - Converting Result to HTTP response:</strong>
    ///     </para>
    ///     <code>
    ///     public IActionResult GetUser(int id)
    ///     {
    ///         return userService.GetUser(id)
    ///             .Match(
    ///                 onSuccess: user => Ok(user),                    // Return 200 with user data
    ///                 onFailure: error => BadRequest(error.Message)   // Return 400 with error
    ///             );
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>Example - Providing default values:</strong>
    ///     </para>
    ///     <code>
    ///     string GetUserDisplayName(int userId) =>
    ///         userService.GetUser(userId)
    ///             .Match(
    ///                 onSuccess: user => $"{user.FirstName} {user.LastName}",
    ///                 onFailure: error => "Unknown User"  // Safe fallback
    ///             );
    ///     </code>
    ///     <para>Compare with risky manual approach:</para>
    ///     <code>
    ///     // ❌ Risky manual approach:
    ///     var result = userService.GetUser(id);
    ///     if (result.IsSuccess)
    ///     {
    ///         return Ok(result.Value); // Could throw if IsSuccess changes!
    ///     }
    ///     // Easy to forget this case or access Error unsafely
    ///     return BadRequest(result.Error.Message);
    ///     </code>
    /// </remarks>
    public TResult Match<TResult>(Func<T, TResult> onSuccess, Func<Error, TResult> onFailure) => IsSuccess ? onSuccess(_value!) : onFailure(Error!);

    /// <summary>
    ///     Asynchronously provides safe, comprehensive handling of both success and failure cases.
    ///     This is the async version of <see cref="Match{TResult}(Func{T, TResult}, Func{Error, TResult})" />.
    /// </summary>
    /// <typeparam name="TResult">The type returned by both success and failure handlers.</typeparam>
    /// <param name="onSuccess">Async function to execute if the result is successful. Receives the value.</param>
    /// <param name="onFailure">Async function to execute if the result is a failure. Receives the error.</param>
    /// <returns>A task representing the result of either the success or failure function.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     public async Task&lt;IActionResult&gt; ProcessOrderAsync(int orderId)
    ///     {
    ///         return await orderService.GetOrderAsync(orderId)
    ///             .MatchAsync(
    ///                 onSuccess: async order => {
    ///                     await paymentService.ProcessPaymentAsync(order);
    ///                     return Ok("Order processed");
    ///                 },
    ///                 onFailure: async error => {
    ///                     await logger.LogErrorAsync(error.Message);
    ///                     return BadRequest(error.Message);
    ///                 }
    ///             );
    ///     }
    ///     </code>
    /// </remarks>
    public Task<TResult> MatchAsync<TResult>(Func<T, Task<TResult>> onSuccess, Func<Error, Task<TResult>> onFailure) =>
        IsSuccess ? onSuccess(_value!) : onFailure(Error!);

    /// <summary>
    ///     Validates that the value meets a specified condition, converting success to failure if the condition is not met.
    ///     This allows adding validation steps to a processing pipeline.
    /// </summary>
    /// <param name="predicate">A function that returns true if the value is valid.</param>
    /// <param name="error">The error to return if the predicate fails.</param>
    /// <returns>
    ///     The current result if it's already failed or if the predicate succeeds;
    ///     otherwise, a failure result with the specified error.
    /// </returns>
    /// <remarks>
    ///     <para>Ensure allows you to add validation steps in a functional pipeline.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result&lt;int&gt; ValidateAge(int age) =>
    ///         Result&lt;int&gt;.Success(age)
    ///             .Ensure(a => a >= 0, "Age cannot be negative")
    ///             .Ensure(a => a <= 150, "Age seems unrealistic")
    ///             .Ensure(a => a >= 18, "Must be 18 or older");
    ///     
    ///     // Chain with other operations
    ///     var result = GetUserInput()
    ///         .Bind(ParseAge)           // string -> Result&lt;int&gt;
    ///         .Ensure(age => age >= 18, "Must be adult")  // Add validation
    ///         .Map(age => new User(age)); // int -> User
    ///     </code>
    /// </remarks>
    public Result<T> Ensure(Func<T, bool> predicate, Error error) => IsSuccess ? predicate(_value!) ? this : Failure(error) : this;

    /// <summary>
    ///     Executes a side effect if the result is successful, without modifying the result.
    ///     Useful for logging, debugging, or other operations that don't change the value.
    /// </summary>
    /// <param name="action">The action to execute if the result is successful.</param>
    /// <returns>The original result unchanged.</returns>
    /// <remarks>
    ///     <para>Tap is useful for side effects like logging without breaking the method chain.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var result = GetUser(id)
    ///         .Tap(() => logger.LogInformation("User retrieved successfully")) // Log on success
    ///         .Map(user => user.Email)
    ///         .Tap(() => logger.LogInformation("Email extracted"))            // Log transformation
    ///         .Ensure(email => email.Contains('@'), "Invalid email format");
    ///     </code>
    /// </remarks>
    public Result<T> Tap(Action action)
    {
        if (IsSuccess) action();
        return this;
    }

    /// <summary>
    ///     Executes a side effect with the value if the result is successful, without modifying the result.
    ///     Useful for logging, debugging, or other operations that need access to the value.
    /// </summary>
    /// <param name="action">The action to execute with the value if the result is successful.</param>
    /// <returns>The original result unchanged.</returns>
    /// <remarks>
    ///     <para>This overload provides access to the actual value for logging or debugging.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var result = GetUser(id)
    ///         .Tap(user => logger.LogInformation($"Retrieved user: {user.Name}")) // Log with value
    ///         .Map(user => user.Orders)
    ///         .Tap(orders => logger.LogInformation($"User has {orders.Count} orders"));
    ///     </code>
    /// </remarks>
    public Result<T> Tap(Action<T> action)
    {
        if (IsSuccess) action(_value!);
        return this;
    }

    /// <summary>
    ///     Asynchronously executes a side effect if the result is successful, without modifying the result.
    ///     This is the async version of <see cref="Tap(Action)" />.
    /// </summary>
    /// <param name="action">The async action to execute if the result is successful.</param>
    /// <returns>A task representing the original result unchanged.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var result = await GetUserAsync(id)
    ///         .TapAsync(() => auditService.LogUserAccessAsync(id))  // Async logging
    ///         .MapAsync(user => enrichmentService.EnrichUserAsync(user));
    ///     </code>
    /// </remarks>
    public Task<Result<T>> TapAsync(Func<Task> action)
    {
        var result = this;
        return !IsSuccess ? Task.FromResult(result) : action().ContinueWith(_ => result);
    }

    /// <summary>
    ///     Asynchronously executes a side effect with the value if the result is successful, without modifying the result.
    ///     This is the async version of <see cref="Tap(Action{T})" />.
    /// </summary>
    /// <param name="action">The async action to execute with the value if the result is successful.</param>
    /// <returns>A task representing the original result unchanged.</returns>
    /// <remarks>
    ///     <para>This overload provides access to the actual value for async logging or debugging operations.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var result = await GetUserAsync(id)
    ///         .TapAsync(user => auditService.LogUserAccessAsync(user.Id, user.Name))  // Async logging with value
    ///         .MapAsync(user => enrichmentService.EnrichUserAsync(user));
    ///     </code>
    /// </remarks>
    public Task<Result<T>> TapAsync(Func<T, Task> action)
    {
        var result = this;
        return !IsSuccess ? Task.FromResult(result) : action(_value!).ContinueWith(_ => result);
    }

    /// <summary>
    ///     Implicitly converts a tuple of error code and arguments to a failed Result.
    /// </summary>
    /// <param name="error">A tuple containing the error code and format arguments.</param>
    /// <returns>A failed Result containing the formatted error.</returns>
    /// <remarks>
    ///     <para>This allows concise error creation:</para>
    ///     <code>
    ///     Result&lt;User&gt; GetUser(int id)
    ///     {
    ///         if (id <= 0)
    ///             return (UserErrorCode.InvalidId, new object[] { id }); // Implicit conversion
    ///         // ... rest of method
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result<T>((Enum code, object[] args) error) => Failure(Error.Create(error.code, error.args));

    /// <summary>
    ///     Implicitly converts an enum error code to a failed Result.
    /// </summary>
    /// <param name="code">The error code enum value.</param>
    /// <returns>A failed Result containing the error.</returns>
    /// <remarks>
    ///     <para>This allows very concise error returns:</para>
    ///     <code>
    ///     Result&lt;User&gt; GetUser(int id)
    ///     {
    ///         if (id <= 0)
    ///             return UserErrorCode.InvalidId; // Implicit conversion to failed Result
    ///         // ... rest of method
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result<T>(Enum code) => Failure(Error.Create(code));

    /// <summary>
    ///     Implicitly converts an Error to a failed Result.
    /// </summary>
    /// <param name="error">The error instance.</param>
    /// <returns>A failed Result containing the error.</returns>
    /// <remarks>
    ///     <para>This allows direct assignment from Error instances:</para>
    ///     <code>
    ///     Result&lt;string&gt; ProcessData()
    ///     {
    ///         var validationError = ValidateInput();
    ///         if (validationError != null)
    ///             return validationError; // Implicit conversion
    ///         // ... rest of method
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>
    ///     Implicitly converts a value to a successful Result.
    /// </summary>
    /// <param name="value">The value to wrap in a successful Result.</param>
    /// <returns>A successful Result containing the value.</returns>
    /// <remarks>
    ///     <para>This allows direct assignment from values:</para>
    ///     <code>
    ///     Result&lt;string&gt; GetMessage()
    ///     {
    ///         if (someCondition)
    ///             return "Success message"; // Implicit conversion to successful Result
    ///         
    ///         return ErrorCode.SomeError; // Or error code to failed Result
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>
    ///     Implicitly converts a Result to a boolean indicating success.
    ///     <strong>Use with caution - prefer explicit pattern matching.</strong>
    /// </summary>
    /// <param name="result">The Result to convert.</param>
    /// <returns>True if the result is successful, false otherwise.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ While convenient, this can lead to loss of error information:</strong>
    ///     </para>
    ///     <code>
    ///     // ❌ Discouraged - loses error information:
    ///     if (GetUser(id)) // Only tells you success/failure, not why it failed
    ///     {
    ///         // ...
    ///     }
    ///     
    ///     // ✅ Preferred - preserves all information:
    ///     GetUser(id).Match(
    ///         user => ProcessUser(user),
    ///         error => HandleError(error)
    ///     );
    ///     </code>
    /// </remarks>
    public static implicit operator bool(Result<T> result) => result.IsSuccess;

    // Framework implementation: Safe access - Error is guaranteed non-null when IsSuccess is false
#pragma warning disable CS8604
    /// <summary>
    ///     Implicitly converts a generic Result&lt;T&gt; to a non-generic Result, discarding the value.
    /// </summary>
    /// <param name="result">The generic Result to convert.</param>
    /// <returns>A non-generic Result with the same success/failure state.</returns>
    /// <remarks>
    ///     <para>This is useful when you only care about the success/failure state, not the value:</para>
    ///     <code>
    ///     Result&lt;User&gt; userResult = GetUser(id);
    ///     Result operationResult = userResult; // Implicitly converts, discards User value
    ///     
    ///     // Useful for chaining operations that don't need the value:
    ///     Result finalResult = GetUser(id)      // Result&lt;User&gt;
    ///         .Bind(user => LogUser(user))      // Result&lt;User&gt; -> Result
    ///         .Bind(() => SendNotification());   // Result -> Result
    ///     </code>
    /// </remarks>
    public static implicit operator Result(Result<T> result) => result.IsSuccess ? Result.Success() : Result.Failure(result.Error!);
#pragma warning restore CS8604

    // Framework implementation: Safe access - Value is guaranteed non-null when IsSuccess is true
#pragma warning disable CS8604
    /// <summary>
    ///     Asynchronously validates that the value meets a specified condition, converting success to failure if the condition
    ///     is not met.
    ///     This is the async version of <see cref="Ensure(Func{T, bool}, Error)" />.
    /// </summary>
    /// <param name="predicate">An async function that returns true if the value is valid.</param>
    /// <param name="error">The error to return if the predicate fails.</param>
    /// <returns>
    ///     A task representing the current result if it's already failed or if the predicate succeeds;
    ///     otherwise, a failure result with the specified error.
    /// </returns>
    /// <remarks>
    ///     <para>Use this when validation requires async operations like database checks or external API calls.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&lt;string&gt;&gt; ValidateUniqueEmailAsync(string email) =>
    ///         await Result&lt;string&gt;.Success(email)
    ///             .EnsureAsync(e => ValidateEmailFormatAsync(e), "Invalid email format")
    ///             .EnsureAsync(e => CheckEmailNotInUseAsync(e), "Email already in use");
    ///     </code>
    /// </remarks>
    public async Task<Result<T>> EnsureAsync(Func<T, Task<bool>> predicate, Error error) =>
        IsSuccess && await predicate(_value!) ? this : Failure(error);
#pragma warning restore CS8604


    /// <summary>
    ///     Gets the value of the result, or returns the default value for T if the result is a failure.
    /// </summary>
    /// <returns>The value if successful, otherwise default(T).</returns>
    public T? GetValueOrDefault() => IsSuccess ? _value : default;

    /// <summary>
    ///     Gets the value of the result, or returns the specified default value if the result is a failure.
    /// </summary>
    /// <param name="defaultValue">The value to return if the result is a failure.</param>
    /// <returns>The value if successful, otherwise the provided default value.</returns>
    public T GetValueOrDefault(T defaultValue) => IsSuccess ? _value! : defaultValue;

    /// <summary>
    ///     Attempts to get the value from the result.
    /// </summary>
    /// <param name="value">The value if successful, otherwise default(T).</param>
    /// <returns>True if the result is successful, false otherwise.</returns>
    public bool TryGetValue(out T? value)
    {
        if (IsSuccess)
        {
            value = _value;
            return true;
        }

        value = default;
        return false;
    }


    /// <summary>
    ///     Attempts to get the error from the result.
    /// </summary>
    /// <param name="error">When this method returns, contains the error if the result is a failure; otherwise, null.</param>
    /// <returns>true if the result is a failure and has an error; otherwise, false.</returns>
    public bool TryGetError(out Error? error)
    {
        error = IsSuccess ? null : Error;
        return IsFailure;
    }

}

#pragma warning disable CS8604 // Framework implementation: Safe access to Result properties within controlled contexts
/// <summary>
///     Represents the result of an operation that can either succeed or fail with an error, but does not carry a value.
///     This is useful for operations that only need to indicate success or failure (like validation, logging, or cleanup).
/// </summary>
/// <remarks>
///     <para>
///         This is the non-generic version of <see cref="Result{T}" />, used when operations don't need to return a value.
///         Like its generic counterpart, it encourages functional error handling patterns over exceptions.
///     </para>
///     <para>
///         For developers new to functional patterns: Think of this as a boolean success indicator with rich error
///         information.
///         Use the fluent methods (Map, Bind, Match) instead of checking properties directly.
///     </para>
/// </remarks>
public readonly record struct Result : IResult
{
    /// <summary>
    ///     Indicates whether the operation succeeded.
    ///     <strong>Avoid using this directly in business logic.</strong>
    /// </summary>
    /// <remarks>
    ///     <para>See <see cref="Result{T}.IsSuccess" /> for detailed guidance on why direct usage is discouraged.</para>
    ///     <para>Prefer functional methods like <see cref="Match{TResult}(Func{TResult}, Func{Error, TResult})" /> instead.</para>
    /// </remarks>
    public required bool IsSuccess { get; init; }

    /// <summary>
    ///     Gets the error if the result is a failure, otherwise null.
    ///     <strong>Discouraged for direct use in business logic.</strong>
    /// </summary>
    /// <remarks>
    ///     <para>See <see cref="Result{T}.Error" /> for detailed guidance on why direct usage is discouraged.</para>
    ///     <para>
    ///         Prefer <see cref="TryGetError(out Error?)" /> or
    ///         <see cref="Match{TResult}(Func{TResult}, Func{Error, TResult})" /> instead.
    ///     </para>
    /// </remarks>
    public Error? Error { get; private init; }

    /// <summary>
    ///     Indicates whether the operation failed.
    ///     <strong>Avoid using this directly in business logic.</strong>
    /// </summary>
    /// <remarks>
    ///     <para>See <see cref="Result{T}.IsFailure" /> for detailed guidance on why direct usage is discouraged.</para>
    ///     <para>Prefer functional methods like <see cref="Match{TResult}(Func{TResult}, Func{Error, TResult})" /> instead.</para>
    /// </remarks>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    ///     Creates a successful result with no value.
    /// </summary>
    /// <returns>A new successful <see cref="Result" />.</returns>
    /// <remarks>
    ///     <para>Use this for operations that only need to indicate success without returning data.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result LogUserAction(string action)
    ///     {
    ///         try
    ///         {
    ///             logger.LogInformation(action);
    ///             return Result.Success();  // Operation completed successfully
    ///         }
    ///         catch (Exception ex)
    ///         {
    ///             return Result.Failure(Error.Create(ex));
    ///         }
    ///     }
    ///     </code>
    /// </remarks>
    public static Result Success() => new() { IsSuccess = true };

    /// <summary>
    ///     Creates a failed result containing the specified error.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <returns>A new failed <see cref="Result" /> containing the error.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result ValidateConfiguration()
    ///     {
    ///         if (config.DatabaseConnection == null)
    ///             return Result.Failure("Database connection not configured");
    ///         
    ///         return Result.Success();
    ///     }
    ///     </code>
    ///     <para>You can also use implicit conversion from Error or enum types:</para>
    ///     <code>
    ///     Result result = MyErrorCode.ValidationFailed; // Implicitly creates Failure
    ///     </code>
    /// </remarks>
    public static Result Failure(Error error) => new() { IsSuccess = false, Error = error };

    /// <summary>
    ///     Converts this result to the specified Result type, preserving success/failure state and error information.
    ///     This is useful for pipeline behaviors and generic contexts where the exact Result type is not known at compile time.
    /// </summary>
    /// <typeparam name="TResult">The Result type to convert to (must implement IResult)</typeparam>
    /// <returns>A result of type TResult with the same success/failure state and error as this result</returns>
    /// <remarks>
    ///     <para>Use this method when you need to convert a Result to a different Result type in generic contexts.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     // In a generic pipeline behavior:
    ///     var sessionResult = await sessionService.BeginAsync();
    ///     if (!sessionResult.IsSuccess)
    ///     {
    ///         return sessionResult.As&lt;TResponse&gt;();
    ///     }
    ///     </code>
    /// </remarks>
    public TResult As<TResult>() where TResult : IResult
    {
        if (IsSuccess)
        {
            // For success, create a successful result of the target type
            return CreateSuccessOfType<TResult>();
        }

        // For failures, convert to failure of target type preserving the error
        return CreateFailureOfType<TResult>(Error!);
    }

    private static TResult CreateSuccessOfType<TResult>() where TResult : IResult
    {
        // Handle Result (non-generic) case
        if (typeof(TResult) == typeof(Result))
        {
            return (TResult)(object)new Result { IsSuccess = true };
        }

        // Handle Result<T> (generic) case - we can't create a successful Result<T> without a value
        if (typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var valueType = typeof(TResult).GetGenericArguments()[0];

            // For reference types, use null as default value
            if (!valueType.IsValueType)
            {
                var resultType = typeof(Result<>).MakeGenericType(valueType);
                var result = Activator.CreateInstance(resultType);

                var isSuccessProperty = resultType.GetProperty(nameof(IsSuccess));
                var valueProperty = resultType.GetProperty("Value");

                isSuccessProperty?.SetValue(result, true);
                valueProperty?.SetValue(result, null);

                return (TResult)result!;
            }

            // For value types, use default(T)
            {
                var resultType = typeof(Result<>).MakeGenericType(valueType);
                var result = Activator.CreateInstance(resultType);

                var isSuccessProperty = resultType.GetProperty(nameof(IsSuccess));
                var valueProperty = resultType.GetProperty("Value");
                var defaultValue = Activator.CreateInstance(valueType);

                isSuccessProperty?.SetValue(result, true);
                valueProperty?.SetValue(result, defaultValue);

                return (TResult)result!;
            }
        }

        throw new InvalidOperationException($"Cannot create success result for unsupported type: {typeof(TResult)}");
    }

    private static TResult CreateFailureOfType<TResult>(Error error) where TResult : IResult
    {
        // Handle Result (non-generic) case
        if (typeof(TResult) == typeof(Result))
        {
            return (TResult)(object)new Result { IsSuccess = false, Error = error };
        }

        // Handle Result<T> (generic) case
        if (typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var valueType = typeof(TResult).GetGenericArguments()[0];
            var resultType = typeof(Result<>).MakeGenericType(valueType);
            var result = Activator.CreateInstance(resultType);

            // Set the properties using reflection
            var isSuccessProperty = resultType.GetProperty(nameof(IsSuccess));
            var errorProperty = resultType.GetProperty(nameof(Error));

            isSuccessProperty?.SetValue(result, false);
            errorProperty?.SetValue(result, error);

            return (TResult)result!;
        }

        throw new InvalidOperationException($"Cannot create failure result for unsupported type: {typeof(TResult)}");
    }

    /// <summary>
    ///     Maps a successful result to a specific value, discarding the original success state but preserving errors.
    ///     This is useful when you want to replace the success with a predetermined value.
    /// </summary>
    /// <typeparam name="T">The type of the value to map to</typeparam>
    /// <param name="value">The value to use if this result is successful</param>
    /// <returns>A Result&lt;T&gt; containing the specified value if successful, or the original error if failed</returns>
    /// <remarks>
    ///     <para>Use this when you need to transform a Result into a Result&lt;T&gt; with a specific value on success.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     var sessionResult = await _sessionService.EndAsync(result);
    ///     return sessionResult.MapTo(result); // Preserve the original result if session end succeeds
    ///     </code>
    /// </remarks>
    public Result<T> MapTo<T>(T value) => IsSuccess ? Result<T>.Success(value) : Result<T>.Failure(Error!);

    /// <summary>
    ///     Chains operations that can fail. If this result is successful, executes the bind function;
    ///     otherwise, propagates the current error.
    /// </summary>
    /// <param name="bind">A function that returns another Result.</param>
    /// <returns>The result of the bind function if this result is successful, otherwise this result.</returns>
    /// <remarks>
    ///     <para>Use this to chain multiple operations that can fail but don't return values.</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result ProcessUserRegistration() =>
    ///         ValidateUserInput()
    ///             .Bind(() => CreateUserAccount())     // Result -> Result
    ///             .Bind(() => SendWelcomeEmail())      // Result -> Result
    ///             .Bind(() => LogRegistrationEvent()); // Result -> Result
    ///     
    ///     // If any step fails, the chain stops and error propagates
    ///     </code>
    /// </remarks>
    public Result Bind(Func<Result> bind) => IsSuccess ? bind() : this;

    /// <summary>
    ///     Asynchronously chains operations that can fail. This is the async version of <see cref="Bind(Func{Result})" />.
    /// </summary>
    /// <param name="bind">An async function that returns a Task&lt;Result&gt;.</param>
    /// <returns>A task representing the result of the bind operation.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&gt; ProcessOrderAsync() =>
    ///         await ValidateInventory()
    ///             .BindAsync(() => ChargePaymentAsync())     // async operation
    ///             .BindAsync(() => UpdateInventoryAsync())   // async operation
    ///             .BindAsync(() => SendConfirmationAsync()); // async operation
    ///     </code>
    /// </remarks>
    public Task<Result> BindAsync(Func<Task<Result>> bind) => IsSuccess ? bind() : Task.FromResult(this);

    /// <summary>
    ///     Transforms a successful result into a <see cref="Result{T}" /> by applying a function that produces a value.
    ///     If this result is a failure, the error is propagated to the new Result&lt;T&gt;.
    /// </summary>
    /// <typeparam name="T">The type of value to produce.</typeparam>
    /// <param name="map">A function that produces a value of type T.</param>
    /// <returns>A <see cref="Result{T}" /> containing the produced value if successful, or the propagated error.</returns>
    /// <remarks>
    ///     <para>Use this to convert a Result (no value) into a Result&lt;T&gt; (with value).</para>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result&lt;string&gt; GenerateReport() =>
    ///         ValidatePermissions()           // Result (no value)
    ///             .Map(() => CreateReport())  // Result -> Result&lt;string&gt;
    ///             .Map(report => FormatReport(report)); // Result&lt;string&gt; -> Result&lt;string&gt;
    ///     </code>
    /// </remarks>
    public Result<T> Map<T>(Func<T> map) => IsSuccess ? Result<T>.Success(map()) : Result<T>.Failure(Error!);

    /// <summary>
    ///     Asynchronously transforms a successful result into a <see cref="Result{T}" /> by applying an async function.
    ///     This is the async version of <see cref="Map{T}(Func{T})" />.
    /// </summary>
    /// <typeparam name="T">The type of value to produce.</typeparam>
    /// <param name="map">An async function that produces a value of type T.</param>
    /// <returns>A task representing a <see cref="Result{T}" /> with the produced value or propagated error.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&lt;byte[]&gt;&gt; ProcessFileAsync() =>
    ///         await ValidateFileAccess()
    ///             .MapAsync(() => File.ReadAllBytesAsync("report.pdf")); // Result -> Result&lt;byte[]&gt;
    ///     </code>
    /// </remarks>
    public async Task<Result<T>> MapAsync<T>(Func<Task<T>> map) => IsSuccess ? Result<T>.Success(await map()) : Result<T>.Failure(Error!);

    /// <summary>
    ///     Provides safe, comprehensive handling of both success and failure cases for results without values.
    ///     This is often the best choice for consuming Results in application logic.
    ///     <strong>Strongly recommended over direct property access!</strong>
    /// </summary>
    /// <typeparam name="TResult">The type returned by both success and failure handlers.</typeparam>
    /// <param name="onSuccess">Function to execute if the result is successful.</param>
    /// <param name="onFailure">Function to execute if the result is a failure. Receives the error.</param>
    /// <returns>The result of either the success or failure function.</returns>
    /// <remarks>
    ///     <para>This is the non-generic version of Match, for Results that don't carry values.</para>
    ///     <para>
    ///         <strong>Example - Converting operation result to HTTP status:</strong>
    ///     </para>
    ///     <code>
    ///     public IActionResult DeleteUser(int id)
    ///     {
    ///         return userService.DeleteUser(id)
    ///             .Match(
    ///                 onSuccess: () => Ok("User deleted successfully"),    // Return 200 
    ///                 onFailure: error => BadRequest(error.Message)        // Return 400 with error
    ///             );
    ///     }
    ///     </code>
    ///     <para>
    ///         <strong>Example - Operation result to boolean:</strong>
    ///     </para>
    ///     <code>
    ///     bool WasOperationSuccessful() =>
    ///         PerformOperation()
    ///             .Match(
    ///                 onSuccess: () => true,           // Success case
    ///                 onFailure: error => false        // Failure case
    ///             );
    ///     </code>
    /// </remarks>
    public TResult Match<TResult>(Func<TResult> onSuccess, Func<Error, TResult> onFailure) => IsSuccess ? onSuccess() : onFailure(Error!);

    /// <summary>
    ///     Asynchronously provides safe, comprehensive handling of both success and failure cases.
    ///     This is the async version of <see cref=\"Match{TResult}(Func{TResult}, Func{Error, TResult})\" />.
    /// </summary>
    /// <typeparam name="TResult">The type returned by both success and failure handlers.</typeparam>
    /// <param name="onSuccess">Async function to execute if the result is successful.</param>
    /// <param name="onFailure">Async function to execute if the result is a failure. Receives the error.</param>
    /// <returns>A task representing the result of either the success or failure function.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     public async Task&lt;IActionResult&gt; ProcessDataAsync()
    ///     {
    ///         return await ValidateAndProcessData()
    ///             .MatchAsync(
    ///                 onSuccess: async () => {
    ///                     await notificationService.SendSuccessNotificationAsync();
    ///                     return Ok("Data processed successfully");
    ///                 },
    ///                 onFailure: async error => {
    ///                     await logger.LogErrorAsync(error.Message);
    ///                     return BadRequest(error.Message);
    ///                 }
    ///             );
    ///     }
    ///     </code>
    /// </remarks>
    public Task<TResult> MatchAsync<TResult>(Func<Task<TResult>> onSuccess, Func<Error, Task<TResult>> onFailure) =>
        IsSuccess ? onSuccess() : onFailure(Error!);

    /// <summary>
    ///     Validates that a condition is met, converting success to failure if the condition fails.
    ///     This allows adding validation steps to a processing pipeline.
    /// </summary>
    /// <param name="predicate">A function that returns true if the condition is valid.</param>
    /// <param name="error">The error to return if the predicate fails.</param>
    /// <returns>
    ///     The current result if it's already failed or if the predicate succeeds;
    ///     otherwise, a failure result with the specified error.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result ValidateSystemState() =>
    ///         Result.Success()
    ///             .Ensure(() => File.Exists("config.json"), "Configuration file missing")
    ///             .Ensure(() => DatabaseConnection.IsAlive, "Database not accessible")
    ///             .Ensure(() => ExternalApiAvailable(), "External API unavailable");
    ///     </code>
    /// </remarks>
    public Result Ensure(Func<bool> predicate, Error error) => IsSuccess ? predicate() ? this : Failure(error) : this;

    /// <summary>
    ///     Executes a side effect if the result is successful, without modifying the result.
    ///     Useful for logging, debugging, or other operations that don't affect the result.
    /// </summary>
    /// <param name="action">The action to execute if the result is successful.</param>
    /// <returns>The original result unchanged.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     Result ProcessDocument() =>
    ///         ValidateDocument()
    ///             .Tap(() => logger.LogInformation("Document validated")) // Log on success
    ///             .Bind(() => SaveDocument())
    ///             .Tap(() => logger.LogInformation("Document saved"));    // Log on success
    ///     </code>
    /// </remarks>
    public Result Tap(Action action)
    {
        if (IsSuccess) action();
        return this;
    }

    /// <summary>
    ///     Asynchronously executes a side effect if the result is successful, without modifying the result.
    ///     This is the async version of <see cref="Tap(Action)" />.
    /// </summary>
    /// <param name="action">The async action to execute if the result is successful.</param>
    /// <returns>A task representing the original result unchanged.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>Example:</strong>
    ///     </para>
    ///     <code>
    ///     async Task&lt;Result&gt; ProcessUserAsync() =>
    ///         await ValidateUser()
    ///             .TapAsync(() => auditService.LogSuccessAsync("User validated"))
    ///             .BindAsync(() => UpdateUserAsync());
    ///     </code>
    /// </remarks>
    public Task<Result> TapAsync(Func<Task> action)
    {
        var result = this;
        return !IsSuccess ? Task.FromResult(result) : action().ContinueWith(_ => result);
    }

    /// <summary>
    ///     Implicitly converts a tuple of error code and arguments to a failed Result.
    /// </summary>
    /// <param name="error">A tuple containing the error code and format arguments.</param>
    /// <returns>A failed Result containing the formatted error.</returns>
    /// <remarks>
    ///     <para>This allows concise error creation in operations that don't return values:</para>
    ///     <code>
    ///     Result DeleteUser(int id)
    ///     {
    ///         if (id <= 0)
    ///             return (UserErrorCode.InvalidId, new object[] { id }); // Implicit conversion
    ///         // ... rest of method
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result((Enum code, object[] args) error) => Failure(Error.Create(error.code, error.args));

    /// <summary>
    ///     Implicitly converts an enum error code to a failed Result.
    /// </summary>
    /// <param name="code">The error code enum value.</param>
    /// <returns>A failed Result containing the error.</returns>
    /// <remarks>
    ///     <para>This allows very concise error returns for operations without values:</para>
    ///     <code>
    ///     Result ValidateInput(string input)
    ///     {
    ///         if (string.IsNullOrEmpty(input))
    ///             return ValidationErrorCode.EmptyInput; // Implicit conversion
    ///         
    ///         return Result.Success(); // Explicit success
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result(Enum code) => Failure(Error.Create(code));

    /// <summary>
    ///     Implicitly converts an Error to a failed Result.
    /// </summary>
    /// <param name="error">The error instance.</param>
    /// <returns>A failed Result containing the error.</returns>
    /// <remarks>
    ///     <para>This allows direct assignment from Error instances:</para>
    ///     <code>
    ///     Result ProcessData()
    ///     {
    ///         var validationError = ValidateInput();
    ///         if (validationError != null)
    ///             return validationError; // Implicit conversion
    ///         
    ///         // ... process data
    ///         return Result.Success();
    ///     }
    ///     </code>
    /// </remarks>
    public static implicit operator Result(Error error) => Failure(error);

    /// <summary>
    ///     Implicitly converts a Result to a boolean indicating success.
    ///     <strong>Use with caution - prefer explicit pattern matching.</strong>
    /// </summary>
    /// <param name="result">The Result to convert.</param>
    /// <returns>True if the result is successful, false otherwise.</returns>
    /// <remarks>
    ///     <para>
    ///         <strong>⚠️ While convenient, this can lead to loss of error information:</strong>
    ///     </para>
    ///     <code>
    ///     // ❌ Discouraged - loses error information:
    ///     if (DeleteUser(id)) // Only tells you success/failure, not why it failed
    ///     {
    ///         // ...
    ///     }
    ///     
    ///     // ✅ Preferred - preserves all information:
    ///     DeleteUser(id).Match(
    ///         () => ShowSuccessMessage(),
    ///         error => ShowErrorMessage(error.Message)
    ///     );
    ///     </code>
    /// </remarks>
    public static implicit operator bool(Result result) => result.IsSuccess;


    /// <summary>
    ///     Attempts to get the error from the result.
    /// </summary>
    /// <param name="error">When this method returns, contains the error if the result is a failure; otherwise, null.</param>
    /// <returns>true if the result is a failure and has an error; otherwise, false.</returns>
    public bool TryGetError(out Error? error)
    {
        error = IsSuccess ? null : Error;
        return IsFailure;
    }

    #region Heterogeneous Combine

    /// <summary>
    /// Combines two Results of different types into a single Result containing a tuple.
    /// Short-circuits on first failure, returning the leftmost error.
    /// </summary>
    public static Result<(T1, T2)> Combine<T1, T2>(Result<T1> r1, Result<T2> r2)
    {
        if (r1.IsFailure) return Result<(T1, T2)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2)>.Failure(r2.Error!);
        return Result<(T1, T2)>.Success((r1.Value!, r2.Value!));
    }

    /// <summary>
    /// Combines three Results of different types into a single Result containing a tuple.
    /// </summary>
    public static Result<(T1, T2, T3)> Combine<T1, T2, T3>(Result<T1> r1, Result<T2> r2, Result<T3> r3)
    {
        if (r1.IsFailure) return Result<(T1, T2, T3)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3)>.Failure(r3.Error!);
        return Result<(T1, T2, T3)>.Success((r1.Value!, r2.Value!, r3.Value!));
    }

    /// <summary>
    /// Combines four Results of different types into a single Result containing a tuple.
    /// </summary>
    public static Result<(T1, T2, T3, T4)> Combine<T1, T2, T3, T4>(Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4)
    {
        if (r1.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r1.Error!);
        if (r2.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r2.Error!);
        if (r3.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r3.Error!);
        if (r4.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(r4.Error!);
        return Result<(T1, T2, T3, T4)>.Success((r1.Value!, r2.Value!, r3.Value!, r4.Value!));
    }

    /// <summary>
    /// Combines five Results of different types into a single Result containing a tuple.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5)> Combine<T1, T2, T3, T4, T5>(Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5)
    {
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
    public static Result<(T1, T2, T3, T4, T5, T6)> Combine<T1, T2, T3, T4, T5, T6>(Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5, Result<T6> r6)
    {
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
    public static Result<(T1, T2, T3, T4, T5, T6, T7)> Combine<T1, T2, T3, T4, T5, T6, T7>(Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5, Result<T6> r6, Result<T7> r7)
    {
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

    #region Gate

    /// <summary>
    /// Combines two Results with a validation gate. The validation Result is checked first,
    /// then the generic Results are combined. Short-circuits on first failure.
    /// </summary>
    public static Result<(T1, T2)> Gate<T1, T2>(Result validation, Result<T1> r1, Result<T2> r2)
    {
        if (validation.IsFailure) return Result<(T1, T2)>.Failure(validation.Error!);
        return Combine(r1, r2);
    }

    /// <summary>
    /// Combines three Results with a validation gate.
    /// </summary>
    public static Result<(T1, T2, T3)> Gate<T1, T2, T3>(Result validation, Result<T1> r1, Result<T2> r2, Result<T3> r3)
    {
        if (validation.IsFailure) return Result<(T1, T2, T3)>.Failure(validation.Error!);
        return Combine(r1, r2, r3);
    }

    /// <summary>
    /// Combines four Results with a validation gate.
    /// </summary>
    public static Result<(T1, T2, T3, T4)> Gate<T1, T2, T3, T4>(Result validation, Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4)
    {
        if (validation.IsFailure) return Result<(T1, T2, T3, T4)>.Failure(validation.Error!);
        return Combine(r1, r2, r3, r4);
    }

    /// <summary>
    /// Combines five Results with a validation gate.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5)> Gate<T1, T2, T3, T4, T5>(Result validation, Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5)
    {
        if (validation.IsFailure) return Result<(T1, T2, T3, T4, T5)>.Failure(validation.Error!);
        return Combine(r1, r2, r3, r4, r5);
    }

    /// <summary>
    /// Combines six Results with a validation gate.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5, T6)> Gate<T1, T2, T3, T4, T5, T6>(Result validation, Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5, Result<T6> r6)
    {
        if (validation.IsFailure) return Result<(T1, T2, T3, T4, T5, T6)>.Failure(validation.Error!);
        return Combine(r1, r2, r3, r4, r5, r6);
    }

    /// <summary>
    /// Combines seven Results with a validation gate.
    /// </summary>
    public static Result<(T1, T2, T3, T4, T5, T6, T7)> Gate<T1, T2, T3, T4, T5, T6, T7>(Result validation, Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4, Result<T5> r5, Result<T6> r6, Result<T7> r7)
    {
        if (validation.IsFailure) return Result<(T1, T2, T3, T4, T5, T6, T7)>.Failure(validation.Error!);
        return Combine(r1, r2, r3, r4, r5, r6, r7);
    }

    #endregion

    #region Non-Generic Combine

    /// <summary>
    /// Combines two non-generic Results. Returns success if both succeed, otherwise the first failure.
    /// </summary>
    public static Result Combine(Result r1, Result r2)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        return Result.Success();
    }

    /// <summary>
    /// Combines three non-generic Results.
    /// </summary>
    public static Result Combine(Result r1, Result r2, Result r3)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        if (r3.IsFailure) return Result.Failure(r3.Error!);
        return Result.Success();
    }

    /// <summary>
    /// Combines four non-generic Results.
    /// </summary>
    public static Result Combine(Result r1, Result r2, Result r3, Result r4)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        if (r3.IsFailure) return Result.Failure(r3.Error!);
        if (r4.IsFailure) return Result.Failure(r4.Error!);
        return Result.Success();
    }

    /// <summary>
    /// Combines five non-generic Results.
    /// </summary>
    public static Result Combine(Result r1, Result r2, Result r3, Result r4, Result r5)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        if (r3.IsFailure) return Result.Failure(r3.Error!);
        if (r4.IsFailure) return Result.Failure(r4.Error!);
        if (r5.IsFailure) return Result.Failure(r5.Error!);
        return Result.Success();
    }

    /// <summary>
    /// Combines six non-generic Results.
    /// </summary>
    public static Result Combine(Result r1, Result r2, Result r3, Result r4, Result r5, Result r6)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        if (r3.IsFailure) return Result.Failure(r3.Error!);
        if (r4.IsFailure) return Result.Failure(r4.Error!);
        if (r5.IsFailure) return Result.Failure(r5.Error!);
        if (r6.IsFailure) return Result.Failure(r6.Error!);
        return Result.Success();
    }

    /// <summary>
    /// Combines seven non-generic Results.
    /// </summary>
    public static Result Combine(Result r1, Result r2, Result r3, Result r4, Result r5, Result r6, Result r7)
    {
        if (r1.IsFailure) return Result.Failure(r1.Error!);
        if (r2.IsFailure) return Result.Failure(r2.Error!);
        if (r3.IsFailure) return Result.Failure(r3.Error!);
        if (r4.IsFailure) return Result.Failure(r4.Error!);
        if (r5.IsFailure) return Result.Failure(r5.Error!);
        if (r6.IsFailure) return Result.Failure(r6.Error!);
        if (r7.IsFailure) return Result.Failure(r7.Error!);
        return Result.Success();
    }

    #endregion
}
#pragma warning restore CS8604
