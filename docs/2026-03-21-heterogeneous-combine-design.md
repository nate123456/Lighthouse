# Design Spec: Heterogeneous Result Composition for Throwaway.Core

## Implementation Phases

This spec covers three independently shippable phases:

- **Phase 1**: Combine + Destructured Map/Bind/Tap + Gate + AsTask (core composition library)
- **Phase 2**: TrySelect (Traverse) + OrElse (complementary combinators)
- **Phase 3**: Analyzer Suite + Code Fix Providers (tooling that teaches idiomatic patterns)

## Problem Statement

Throwaway.Core's Result pattern forces users into anti-patterns when composing multiple independent fallible operations. A comprehensive audit of the Delta codebase reveals these are pervasive — not edge cases.

### The Transformation This Enables

Before diving into individual anti-patterns, here's what this spec makes possible. The BEFORE creates a 7-level staircase because each `.Bind` captures the previous variable in a closure, even though no step depends on the previous step's output. The AFTER flattens 6 independent steps into a single `Result.Combine` call, reducing nesting from 7 levels to 2 — the true dependency depth.

```csharp
// BEFORE: 7-level Bind staircase (Automation.Create, lines 489-544)
// Each .Bind exists only to keep the variable name in scope — not because
// the operations depend on each other.
return AutomationLifecycle.Create(effectivePolicy, now, AutomationStatus.Disabled, expiresAt)
    .Bind(lifecycle => AutomationTrigger.CreateEventTrigger()
        .Bind(trigger => ScriptAutomationModuleDescriptor.Create()
            .Bind(descriptor => AutomationAssetManifest.Create([])
                .Bind(assets => AutomationExecutionControls.Create(...)
                    .Bind(controls => AutomationRestartPolicy.Never()
                        .Bind(restart => AutomationDefinition.Create(
                            trigger, rt, descriptor, assets, controls, restart, ...)
                            .Bind(definition =>
                                AutomationTelemetry.Create(now, status)
                                    .Map(telemetry => new Automation(...)))))))));

// AFTER: Combine for independent parts, Bind only where there's genuine dependency.
// The 6 independent operations are composed flat. The 2 remaining Bind levels
// reflect actual data flow: definition depends on all 6 parts, and the final
// assembly needs both lifecycle (captured in outer closure) and definition.
return Result.Combine(
        AutomationLifecycle.Create(effectivePolicy, now, AutomationStatus.Disabled, expiresAt),
        AutomationTrigger.CreateEventTrigger(),
        ScriptAutomationModuleDescriptor.Create(),
        AutomationAssetManifest.Create([]),
        AutomationExecutionControls.Create(
            adapterHints: rt.AdapterHints,
            resourceProfile: rt.ResourceProfile,
            restartSettings: rt.RestartSettings),
        AutomationRestartPolicy.Never())
    .Bind((lifecycle, trigger, descriptor, assets, controls, restart) =>
        AutomationDefinition.Create(
                trigger, rt, descriptor, assets, controls, restart,
                [], null, ExecutionMode.EventDriven)
            .Bind(definition =>
                AutomationTelemetry.Create(now, AutomationStatus.Disabled)
                    .Map(telemetry =>
                    {
                        var automation = new Automation(
                            id, identity, lifecycle, definition,
                            telemetry, null, null, @namespace);
                        automation.RaiseMetaEvent(...);
                        automation.AddDomainEvent(...);
                        return automation;
                    })));
```

### Composition Anti-Patterns (solved by Combine, TrySelect)

**Bind Staircase** (~5 instances, up to 7 levels): Independent operations nested via `.Bind` solely to keep variable names in scope. Found in `Automation.Create`, `BuildLifecyclePolicy`, `AggregateSystemMetricsAsync`.

**Sequential if-IsFailure Guards** (~74 instances): Repetitive `var x = Op(); if (x.IsFailure) return Failure(x.Error);` blocks. Each block is structurally identical — the user wants "validate all, fail on first error, give me all values."

```csharp
var keyResult = EnvironmentVariableKey.Create(key);
if (keyResult is { IsFailure: true, Error: { } keyError })
    return Result<EnvironmentVariable>.Failure(keyError);
// ... 4 more identical blocks, then finally use .Value on each
```

**Bind+Map Tuple Assembly** (25+ instances): The `.Map(x => (a, x))` hack to carry multiple values forward through a pipeline. Readable at arity 2, unreadable at arity 4+.

**Result in Loops Without TrySelect** (~5 instances): `foreach + if-failure-return + list.Add` — this is the TrySelect pattern done manually.

### Hygiene Anti-Patterns (solved by Analyzers)

**Result Discards Without Intent** (27+ instances): `_ = someResult.TapError(...)` masks whether the discard is intentional fire-and-forget or accidental.

**Repeated ConvertFailure Chains** (38 instances): Using `.ConvertFailure<T>()` repeatedly in one handler signals that error types don't flow naturally across boundaries.

### Root Cause

Throwaway.Core has homogeneous `Combine` (`IEnumerable<Result<T>> → Result<IEnumerable<T>>`) but lacks:
1. **Heterogeneous Combine** — composing Results of different types
2. **TrySelect** — applying a fallible operation to a collection
3. **OrElse** — failure recovery/fallback chains
4. **Analyzers that teach** — guiding users toward idiomatic patterns

## Usage Guidance (Ship With Documentation)

These rules keep code readable as users adopt the new features.

**Name your destructured parameters.** The readability of `Combine` depends entirely on descriptive names in the destructured lambda. This is not a suggestion — it is the readability mechanism.

```csharp
// Good: names tell the story
.Bind((lifecycle, trigger, descriptor, assets, controls, restart) => ...)

// Bad: you are now counting
.Bind((x, y, z, a, b, c) => ...)
```

**Extract long Combine arguments to local variables.** If any argument wraps across two lines, the visual alignment between `Combine` arguments and destructured parameters breaks and the reader has to count.

```csharp
// Readable: each Combine argument is one line, matches the lambda parameter above it
return Result.Combine(
        ValidateName(command.Name),
        ValidateRuntime(command.Runtime),
        MapPolicy(command.Lifecycle))
    .Map((name, runtime, policy) => ...);

// Extract when arguments get complex
var timeoutArg = command.Timeout is null ? null : DurationContract.FromString(command.Timeout);
return Result.Combine(
        MapExecution(command.MaxExecutions),
        MapTtl(command.Ttl),
        MapTimeout(timeoutArg))
    .Map((maxExec, ttl, timeout) => ...);
```

**Don't nest Combine inside Bind inside Combine.** If you find yourself writing nested Combines, extract intermediate results into named local variables.

```csharp
// Bad: three levels of Combine/Bind
Result.Combine(a, b, c)
    .Bind((x, y, z) =>
        Result.Combine(Op1(x), Op2(y))
            .Bind((r1, r2) => FinalStep(r1, r2, z)));

// Good: named intermediates
var inputs = Result.Combine(a, b, c);
var ops = inputs.Bind((x, y, z) => Result.Combine(Op1(x), Op2(y)));
var final = ops.Bind((r1, r2) => FinalStep(r1, r2, /* need z? extract differently */));
```

**Combine is for independent operations. Bind is for dependencies.** If step B needs the output of step A, use `.Bind`. If they're independent, use `Combine`. The remaining nesting after adopting Combine should reflect the true dependency depth of your data flow.

## Non-Goals

These are explicitly out of scope for this spec:

- **Error accumulation** (collecting ALL errors, not just first) — different error model, use a dedicated validation library
- **LINQ query syntax (`SelectMany`)** — solves monadic (sequential dependency) composition; deferred to a separate spec since it modifies `Result<T>` itself
- **`IAsyncEnumerable` overloads** for TrySelect — not needed for current patterns
- **Concurrent `TrySelectParallelAsync`** — add later if I/O-bound collection processing demands it
- **`ValueTask` overloads** — Combine is not hot-path code; `Task` is sufficient
- **Raw `Apply` / Kleisli composition** — unusable without currying in C#; Combine is the right surface

---

## Design

### Heterogeneous Combine (Arities 2–7)

Static methods on `Result` that combine multiple Results of different types into a single Result containing a tuple. Short-circuits on first failure.

**Why arity 7, not 8**: C# `ValueTuple` with 8+ elements desugars to `ValueTuple<T1..T7, ValueTuple<T8>>` (nested TRest). Extension methods constraining on 8-element tuples won't resolve the nested representation. Arity 7 covers every real-world case found in Delta; anything beyond is a code smell.

#### Sync

```csharp
public static Result<(T1, T2)> Combine<T1, T2>(
    Result<T1> r1, Result<T2> r2)
// ... through arity 7
public static Result<(T1, T2, T3, T4, T5, T6, T7)> Combine<T1, T2, T3, T4, T5, T6, T7>(
    Result<T1> r1, Result<T2> r2, Result<T3> r3, Result<T4> r4,
    Result<T5> r5, Result<T6> r6, Result<T7> r7)
```

**Implementation pattern** (every arity follows this exactly):

```csharp
public static Result<(T1, T2, T3)> Combine<T1, T2, T3>(
    Result<T1> r1, Result<T2> r2, Result<T3> r3)
{
    // Check left-to-right. Return the FIRST failure found.
    // Do NOT check all and pick one — order matters for determinism.
    if (r1.IsFailure) return Result<(T1, T2, T3)>.Failure(r1.Error!);
    if (r2.IsFailure) return Result<(T1, T2, T3)>.Failure(r2.Error!);
    if (r3.IsFailure) return Result<(T1, T2, T3)>.Failure(r3.Error!);
    return Result<(T1, T2, T3)>.Success((r1.Value!, r2.Value!, r3.Value!));
}
```

The `!` (null-forgiving) on `.Value` is safe here because we've already confirmed `IsSuccess` by reaching that line. Do NOT use `.GetValueOrDefault()` — it returns `default(T)` which is wrong for value types (you'd get 0 instead of the actual value if `T` is `int` and the value is 0).

#### Async

Uses `Task.WhenAll` for true parallel execution, then checks results left-to-right for deterministic first-failure semantics. All tasks run to completion even if the first fails — cancellation is the caller's responsibility via CancellationToken on the tasks.

```csharp
public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
    Task<Result<T1>> r1, Task<Result<T2>> r2)
// Through arity 7
```

**Implementation pattern** (every arity follows this exactly):

```csharp
public static async Task<Result<(T1, T2, T3)>> CombineAsync<T1, T2, T3>(
    Task<Result<T1>> t1, Task<Result<T2>> t2, Task<Result<T3>> t3)
{
    // IMPORTANT: Await ALL tasks first, THEN check results.
    // Do NOT await-and-check one at a time — that defeats parallelism.
    await Task.WhenAll(t1, t2, t3).ConfigureAwait(false);

    var r1 = t1.Result;  // Safe — task already completed
    var r2 = t2.Result;
    var r3 = t3.Result;

    // Same left-to-right check as sync Combine
    if (r1.IsFailure) return Result<(T1, T2, T3)>.Failure(r1.Error!);
    if (r2.IsFailure) return Result<(T1, T2, T3)>.Failure(r2.Error!);
    if (r3.IsFailure) return Result<(T1, T2, T3)>.Failure(r3.Error!);
    return Result<(T1, T2, T3)>.Success((r1.Value!, r2.Value!, r3.Value!));
}
```

**Common mistake**: Do NOT `try/catch` around `Task.WhenAll`. If a task throws (not returns `Result.Failure`, but actually throws an exception), the exception should propagate. `CombineAsync` is not `TryExecute` — it combines Results, it doesn't catch exceptions. If a task faults, the caller needs to see the exception.

**Another common mistake**: Do NOT use `await t1` then `await t2` sequentially. That runs them in series, not parallel. `Task.WhenAll` first, then access `.Result` on the already-completed tasks.

#### Mixed Sync/Async

Mixed overloads for arity 2 only (2 variants). For arities 3–7, use the `AsTask()` bridge extension.

```csharp
public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
    Result<T1> r1, Task<Result<T2>> r2)
public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(
    Task<Result<T1>> r1, Result<T2> r2)

// Arities 3-7: CombineAsync(asyncOp1, syncOp2.AsTask(), asyncOp3)
```

Higher-arity mixed overloads (6 for arity 3, 14 for arity 4) were considered but rejected as API surface bloat.

#### Non-Generic Combine

Fixed-arity overloads for combining non-generic `Result` values (validation-only operations that produce no value):

```csharp
public static Result Combine(Result r1, Result r2)
// ... through arity 7
```

#### Gate (Mixed Generic + Non-Generic)

Separates "these must pass" from "these produce values":

```csharp
public static Result<(T1, T2)> Gate<T1, T2>(
    Result validation, Result<T1> r1, Result<T2> r2)
// ... through arity 7 for the generic part

// Multiple validations: compose non-generic Combine with generic Combine
Result.Combine(validation1, validation2)
    .Bind(() => Result.Combine(creation1, creation2))
```

A `Result[]` array overload was rejected — `Result` has implicit conversions from `Result<T>`, which could silently bind `Gate(someResultOfT, r1, r2)` to the wrong overload.

**Implementation pattern:**

```csharp
public static Result<(T1, T2)> Gate<T1, T2>(
    Result validation, Result<T1> r1, Result<T2> r2)
{
    // Check the validation gate FIRST, then the generic results left-to-right.
    if (validation.IsFailure) return Result<(T1, T2)>.Failure(validation.Error!);
    return Combine(r1, r2);  // Reuse the existing Combine implementation
}
```

**Common mistake**: Do NOT check `r1` and `r2` before the `validation`. The validation is a gate — it blocks everything. Even if `r1` and `r2` are successes, a failed validation means the operation should not proceed.

**Common mistake with implicit conversions**: `Result` has `implicit operator Result(Result<T>)`. This means if you write `Result.Gate(someResultOfString, r1, r2)`, the `Result<string>` will silently convert to `Result`, losing the string value, and bind to the Gate overload. This is usually what you want (you're using it as a validation), but it can be surprising if you intended to Combine three generic Results. When all your Results are generic, use `Result.Combine`, not `Gate`.

#### Semantics

- **Short-circuit on first failure**: Left-to-right, return first error.
- **No error accumulation**: This is not a validation library.
- **Deterministic ordering**: Even in async overloads, leftmost failure wins regardless of completion order.

### Destructured Map, Bind, and Tap

Multi-parameter lambda overloads on tuple Results. Eliminates `.Item1`/`.Item2` noise.

**No overload ambiguity**: C# distinguishes by lambda parameter count. `.Map(tuple => ...)` (1-param) resolves to the existing instance method. `.Map((a, b) => ...)` (2-param) resolves to the new extension method. C# does not implicitly destructure tuple parameters in lambdas.

```csharp
// Map: transform combined values
public static Result<TResult> Map<T1, T2, TResult>(
    this Result<(T1, T2)> result, Func<T1, T2, TResult> map)
// Through arity 7, sync and async (on Task<Result<(T1,T2)>>)

// Bind: chain a fallible operation on combined values
public static Result<TResult> Bind<T1, T2, TResult>(
    this Result<(T1, T2)> result, Func<T1, T2, Result<TResult>> bind)
// Non-generic return, through arity 7, sync and async

// Tap: side effect on combined values
public static Result<(T1, T2)> Tap<T1, T2>(
    this Result<(T1, T2)> result, Action<T1, T2> action)
// Through arity 7, sync and async
```

**Implementation pattern** (Map shown — Bind and Tap follow the same shape):

```csharp
public static Result<TResult> Map<T1, T2, TResult>(
    this Result<(T1, T2)> result,
    Func<T1, T2, TResult> map)
{
    if (result.IsFailure) return Result<TResult>.Failure(result.Error!);
    var (v1, v2) = result.Value!;  // Tuple destructuring — safe after IsSuccess check
    return Result<TResult>.Success(map(v1, v2));
}
```

**Common mistake**: Do NOT write `map(result.Value!.Item1, result.Value!.Item2)`. Destructure the tuple into a local `var (v1, v2) = result.Value!` first. It's cleaner and avoids double-evaluation of the property getter.

**Critical constraint for these extension methods**: They must constrain on `Result<(T1, T2)>`, not `Result<ValueTuple<T1, T2>>`. Both are the same type in C#, but the parenthesized form is what the compiler matches when users write `Result.Combine(a, b).Map((x, y) => ...)`. Always use the parenthesized tuple syntax in the `this` parameter.

### TrySelect (aka Traverse)

Applies a fallible operation to each item in a collection, returning either all successes or the first failure. Short-circuits: items after the first failure are never evaluated.

The name `TrySelect` mirrors LINQ's `Select` while the `Try` prefix signals fallibility — a C# developer who knows `Select` immediately understands this takes a function and returns a collection, and `Try` tells them it can fail. `Traverse` is provided as an alias for developers familiar with the FP term.

More efficient than `.Select(f).Combine()` — avoids materializing intermediate Results for items past the failure point.

```csharp
// Sync
public static Result<IReadOnlyList<TResult>> TrySelect<T, TResult>(
    this IEnumerable<T> items, Func<T, Result<TResult>> map)

// With index (for error context: "item 3 is invalid")
public static Result<IReadOnlyList<TResult>> TrySelect<T, TResult>(
    this IEnumerable<T> items, Func<T, int, Result<TResult>> map)

// Async (sequential processing)
public static async Task<Result<IReadOnlyList<TResult>>> TrySelectAsync<T, TResult>(
    this IEnumerable<T> items, Func<T, Task<Result<TResult>>> map)

// Async with index
public static async Task<Result<IReadOnlyList<TResult>>> TrySelectAsync<T, TResult>(
    this IEnumerable<T> items, Func<T, int, Task<Result<TResult>>> map)

// Aliases for FP-literate users
public static Result<IReadOnlyList<TResult>> Traverse<T, TResult>(...) => TrySelect(...)
public static async Task<Result<IReadOnlyList<TResult>>> TraverseAsync<T, TResult>(...) => TrySelectAsync(...)
```

The existing homogeneous `Combine<T>(IEnumerable<Result<T>>)` is the same concept applied to pre-computed Results (called `Sequence` in functional programming). Both coexist; `Combine` is established and renaming would be a breaking change.

**Implementation pattern:**

```csharp
public static Result<IReadOnlyList<TResult>> TrySelect<T, TResult>(
    this IEnumerable<T> items,
    Func<T, Result<TResult>> map)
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
```

**Common mistake**: Do NOT materialize the `IEnumerable` upfront with `.ToList()`. The point is lazy evaluation — if item 2 of 1000 fails, items 3–1000 are never enumerated. Calling `.ToList()` would enumerate all items before checking any Results.

**Common mistake**: Do NOT pre-allocate the list with `new List<TResult>(items.Count())`. Calling `.Count()` enumerates the entire sequence. Use a plain `new List<TResult>()` and let it grow. If the caller knows the count, they can pass an `ICollection<T>` which has `.Count` as a property, but do not call a LINQ method that forces enumeration.

**Return type**: Use `IReadOnlyList<T>`, not `IEnumerable<T>`. The caller has paid the cost of building the list — give them random access. Do not return `List<T>` directly (leaks mutability).

**Before/After**:
```csharp
// BEFORE: 7 lines of loop boilerplate
var seeds = new List<ContractSeed>();
foreach (var contract in contracts) {
    var seedResult = EventPattern.Create(contract.Pattern)
        .Bind(pattern => BuildSpecification(contract.Specification)
            .Map(spec => new ContractSeed(pattern, spec)));
    if (!seedResult.TryGetValue(out var seed))
        return seedResult.ConvertFailure<IReadOnlyList<ContractSeed>>();
    seeds.Add(seed!);
}
return Result<IReadOnlyList<ContractSeed>>.Success(seeds);

// AFTER: 3 lines
return contracts.TrySelect(contract =>
    EventPattern.Create(contract.Pattern)
        .Bind(pattern => BuildSpecification(contract.Specification)
            .Map(spec => new ContractSeed(pattern, spec))));
```

### OrElse

The counterpart to `Bind`. Where `Bind` chains on success, `OrElse` provides a fallback on failure.

```csharp
GetFromCache(key)
    .OrElse(() => GetFromDatabase(key))
    .OrElse(() => Result<Config>.Success(Config.Default))
```

**Implementation pattern:**

```csharp
public static Result<T> OrElse<T>(
    this Result<T> result,
    Func<Error, Result<T>> fallback)
{
    // Only call fallback on failure. On success, return the original result untouched.
    return result.IsSuccess ? result : fallback(result.Error!);
}
```

**Common mistake**: Do NOT evaluate the fallback eagerly. The fallback is a `Func`, not a value. It must only execute when the primary fails. If someone writes `result.OrElse(GetFromDb(key))` (without the `() =>`), they'll get a compile error because `GetFromDb` returns `Result<T>`, not `Func<Result<T>>`. The lambda wrapper is mandatory: `result.OrElse(() => GetFromDb(key))`.

**Common mistake**: Do NOT swallow the error. `OrElse` replaces the result, not the error handling. If the fallback also fails, the fallback's error is what the caller sees. The original error is gone (it was passed to the fallback lambda if the caller needs it).

#### Sync overloads (on `Result<T>`)

```csharp
public static Result<T> OrElse<T>(this Result<T> result, Func<Result<T>> fallback)
public static Result<T> OrElse<T>(this Result<T> result, Func<Error, Result<T>> fallback)
```

#### Async overloads (on `Result<T>`)

```csharp
public static Task<Result<T>> OrElseAsync<T>(this Result<T> result, Func<Task<Result<T>>> fallback)
public static Task<Result<T>> OrElseAsync<T>(this Result<T> result, Func<Error, Task<Result<T>>> fallback)

// Convenience aliases matching the Bind/BindAsync pattern
public static Task<Result<T>> OrElse<T>(this Result<T> result, Func<Task<Result<T>>> fallback)
public static Task<Result<T>> OrElse<T>(this Result<T> result, Func<Error, Task<Result<T>>> fallback)
```

#### On `Task<Result<T>>` (sync and async fallbacks)

```csharp
public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Result<T>> fallback)
public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Error, Result<T>> fallback)
public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Task<Result<T>>> fallback)
public static async Task<Result<T>> OrElse<T>(this Task<Result<T>> result, Func<Error, Task<Result<T>>> fallback)
```

#### Non-generic variants

```csharp
public static Result OrElse(this Result result, Func<Result> fallback)
public static Result OrElse(this Result result, Func<Error, Result> fallback)
public static Task<Result> OrElseAsync(this Result result, Func<Task<Result>> fallback)
public static Task<Result> OrElse(this Task<Result> result, Func<Task<Result>> fallback)
```

### AsTask Bridge

```csharp
public static Task<Result<T>> AsTask<T>(this Result<T> result) => Task.FromResult(result);
public static Task<Result> AsTask(this Result result) => Task.FromResult(result);
```

Bridges sync Results into async Combine at arities 3–7: `CombineAsync(asyncOp, syncOp.AsTask(), asyncOp)`.

### Analyzer Suite (Phase 3)

Every diagnostic message follows the pattern: **[What you wrote] + [What to write instead]**. A developer who gets a squiggly should know exactly what to type. All analyzers suppress in test projects (via existing `TestProjectDetector`).

| ID | Name | Severity | Code Fix? | Detects |
|---|---|---|---|---|
| THR0060 | Combine over Bind staircase | Info | Yes | Nested `.Bind()` where inner op doesn't use outer parameter |
| THR0061 | Combine over sequential guards | Info | Yes | 2+ sequential `if (result.IsFailure) return` blocks |
| THR0062 | Destructured lambda | Info | Yes | `.Map(t => t.Item1)` on tuple Results |
| THR0063 | Excessive Combine arity | Warning | No | Nested `Combine(Combine(...), ...)` patterns (8+ total) |
| THR0064 | Undocumented Result discard | Info | No | `_ = result` without `.TapError()` in the chain |
| THR0065 | Repeated ConvertFailure | Info | No | 3+ `.ConvertFailure<T>()` calls in same method |
| THR0066 | Deep Bind nesting | Info | No | `.Bind()` chains 5+ levels deep (suppressed when THR0060 fires) |
| THR0067 | Empty TapError | Warning | No | `.TapError(error => { })` with empty body |
| THR0068 | Redundant IsSuccess check | Info | No | `if (result.IsSuccess) { result.Value... }` (suppressed in tests) |
| THR0069 | TrySelect over loop | Info | Yes | `foreach + if-failure-return + list.Add` pattern |
| THR0070 | OrElse over fallback | Info | Yes | `if (result.IsFailure) result = fallback()` pattern |
| THR0071 | Combine over tuple assembly | Info | Yes | `a.Bind(x => b.Map(y => (x, y)))` where `b` doesn't use `x` |

#### Analyzer heuristic notes

**THR0060**: Checks whether the immediate child expression of the Bind lambda references the lambda parameter. If not, the operation is independent.
- `x.Bind(a => IndependentOp().Bind(b => Use(a, b)))` → fires
- `x.Bind(a => DependentOp(a).Bind(b => Use(a, b)))` → does NOT fire

**THR0061**: Must NOT fire inside `foreach` loops (that's THR0069's territory).

**THR0064**: Fires on `_ = resultExpr` only when the expression chain does NOT contain `.TapError(...)`. If TapError is present, intent is clear.

**THR0069**: Only fires when the loop body matches the exact 3-statement pattern (create Result, check failure, add to list) with no interleaved statements.

---

## Testing Strategy

Group by feature, not by arity. Use `[Theory]` with `MemberData` for arity variations.

### Test Matrix

Every feature needs these base scenarios: all-succeed, first-fails, middle-fails, last-fails, multiple-fail (leftmost wins), error preservation, null-valued success (`Result<string?>.Success(null)`), and same-type Combine (`Combine(Result<int>, Result<int>)`).

Async variants add: deterministic error ordering with delayed tasks, exception propagation (not caught), already-completed task handling.

Destructured Map/Bind/Tap add: lambda receives values in correct order, lambda never invoked on failure, Tap preserves original result unchanged.

#### Feature-specific scenarios

**Combine**: Verify `Result.Combine(Result<int>.Success(1), Result<string>.Success("x"))` resolves to the generic overload, NOT the non-generic one via implicit conversion.

**TrySelect**: Empty collection → empty success list. Lazy `IEnumerable` (generator) — items after failure are never enumerated. Indexed overload — correct 0-based indexes.

**OrElse**: Primary succeeds → fallback never called. Chained `a.OrElse(b).OrElse(c)` — first success wins. Error-inspecting variant receives original error.

**Integration** (feature combinations): Combine→Map→Bind, Combine→Ensure→Map, Combine→TapError, Combine→Match, Combine inside Bind, TrySelect→Combine, OrElse→Combine, Combine→OrElse, TrySelect→OrElse.

**Analyzers** (per analyzer): Positive detection, negative detection, false positive guards, code fix produces compilable code, suppressed in test projects.

### Test Project Structure

```
tests/
├── Throwaway.Core.Tests/
│   ├── Combine/         # Sync, async, mixed, non-generic, Gate
│   ├── Destructure/     # Map, Bind, Tap (sync + async)
│   ├── TrySelect/       # Sync, async, indexed (+ Traverse aliases)
│   ├── OrElse/          # Sync, async
│   ├── Integration/     # Feature combinations
│   └── AsTask/
└── Throwaway.CodeAnalysis.Analyzers.Tests/
    └── THR0060–THR0071 test files
```

---

## File Organization

### Throwaway.Core

```
src/Core/Throwaway.Core/
├── Result.cs                              # Add static Combine + Gate methods
├── Extensions/
│   ├── ResultCombineExtensions.cs         # NEW: Async Combine, mixed, AsTask
│   ├── ResultDestructureExtensions.cs     # NEW: Destructured Map/Bind/Tap
│   ├── ResultTrySelectExtensions.cs       # NEW: TrySelect, TrySelectAsync (+ Traverse aliases)
│   ├── ResultOrElseExtensions.cs          # NEW: OrElse, OrElseAsync
│   └── ResultExtensions.cs               # Existing (unchanged)
```

### Analyzers

```
src/Analyzers/Throwaway.CodeAnalysis.Analyzers/
├── PreferCombineOverBindStaircaseAnalyzer.cs           # THR0060 + CodeFix
├── PreferCombineOverSequentialGuardsAnalyzer.cs         # THR0061 + CodeFix
├── PreferDestructuredLambdaAnalyzer.cs                  # THR0062 + CodeFix
├── CombineArityAnalyzer.cs                              # THR0063 (no fix)
├── UndocumentedResultDiscardAnalyzer.cs                 # THR0064 (no fix)
├── RepeatedConvertFailureAnalyzer.cs                    # THR0065 (no fix)
├── DeepBindNestingAnalyzer.cs                           # THR0066 (no fix)
├── EmptyTapErrorAnalyzer.cs                             # THR0067 (no fix)
├── RedundantIsSuccessCheckAnalyzer.cs                   # THR0068 (no fix)
├── PreferTrySelectOverLoopAnalyzer.cs                    # THR0069 + CodeFix
├── PreferOrElseOverFallbackAnalyzer.cs                  # THR0070 + CodeFix
└── PreferCombineOverTupleAssemblyAnalyzer.cs             # THR0071 + CodeFix
```

---

## Resolved Questions

These capture decisions not already stated inline:

1. **No wrapper types**: ValueTuple directly. Well-supported in modern C#.
2. **Naming**: `Combine` (established), `TrySelect` (mirrors LINQ `Select` + `Try` prefix; `Traverse` alias for FP users), `OrElse` (symmetric with Bind), `Gate` (clear intent), `AsTask` (mirrors BCL `ValueTask.AsTask()`).
3. **Nullable TapError delegates**: New overloads use non-nullable conventions. The error is always present when TapError executes.
4. **Thread safety**: All methods are pure functions with no shared mutable state. No concerns.
5. **CombineAsync naming**: Coexists with existing `IEnumerable<Task<Result<T>>>.CombineAsync()` — static vs extension method resolution is unambiguous.

## Deferred (Future Spec)

**LINQ Query Syntax (`SelectMany`)**: Solves sequential-dependency composition where each step needs access to all prior results. Complementary to Combine (which solves independent composition). Requires modifying `Result<T>` itself:

```csharp
public Result<TResult> Select<TResult>(Func<T, TResult> selector) => Map(selector);
public Result<TResult> SelectMany<TIntermediate, TResult>(
    Func<T, Result<TIntermediate>> bind,
    Func<T, TIntermediate, TResult> project);
```

## Implementation Conventions

**ConfigureAwait**: All new async methods use `ConfigureAwait(false)`, consistent with existing `ResultExtensions.cs`. Throwaway.Core is a library (not application code) and must avoid deadlocks in synchronization-context-bearing consumers.

**Null annotations**: New files use proper `#nullable enable` annotations. Do NOT follow the `#pragma warning disable CS8604` pattern in existing `ResultExtensions.cs`.

**Source generators vs hand-written**: ~48 arity overloads are repetitive but simple. Hand-write them with careful review. Introduce T4/generators later if maintenance becomes painful.

**Copy-paste arity bugs (the #1 risk)**: When writing arity-N by copying arity-(N-1), these are the mistakes that WILL happen:

1. **Forgetting to add the new parameter to the tuple**: You copy the arity-4 method, add `T5` to the generic parameters and the parameter list, but forget to add `r5.Value!` to the `Success((...))` tuple. The method compiles (fewer tuple elements is still valid C#) but returns wrong results. **Mitigation**: every arity test must verify the tuple has exactly N elements with the correct values.

2. **Forgetting to add the failure check for the new parameter**: You add `r5` to the tuple but forget to add `if (r5.IsFailure) return ...` before the success line. The method compiles, and works for the success case, but silently ignores failures in the last argument. **Mitigation**: every arity test must include a "last-fails" scenario.

3. **Wrong generic parameter count in `Result<(T1, T2, T3, T4)>.Failure(...)` return type**: You copy the return type from arity-4 but you're writing arity-5. The compiler catches this one, but the error message is confusing ("cannot convert Result<(T1,T2,T3,T4)> to Result<(T1,T2,T3,T4,T5)>").

4. **Async Combine: forgetting to add the new task to `Task.WhenAll`**: You add `t5` as a parameter and check `t5.Result` below, but forget to include it in the `Task.WhenAll(t1, t2, t3, t4)` call. The code compiles, but `t5.Result` will throw `InvalidOperationException` at runtime because the task hasn't been awaited. **Mitigation**: async tests must use delayed tasks to catch this — if a task isn't awaited, the test hangs or throws.

5. **Destructured extension methods: wrong `this` constraint**: You write `this Result<(T1, T2, T3, T4, T5)>` but the generic parameters only list `T1, T2, T3, T4`. This is a compile error, but easy to miss during review.

**Review checklist for each arity overload**:
- [ ] Generic parameter list has exactly N type parameters
- [ ] Method parameter list has exactly N Result parameters
- [ ] Failure checks: exactly N `if` checks, one per parameter, in left-to-right order
- [ ] Success tuple: exactly N `.Value!` accesses, in left-to-right order
- [ ] Return type tuple: exactly N type parameters
- [ ] (Async only) `Task.WhenAll` includes all N tasks
- [ ] (Destructure only) `this` parameter constraint matches the N-tuple

**Existing bugs found during review**: `Race<T>` in `ResultExtensions.cs` has dead code (both branches return immediately, making the while loop unreachable). Fix separately.

---

## Phase 1 Implementation Plan

### Dependencies
- None (all features are self-contained)

### Order of Implementation (within Phase 1)

1. **AsTask** (5 minutes) — Single extension method, no dependencies
2. **Sync Combine** (2–3 hours) — All 7 arities + non-generic overloads
3. **Async Combine** (2–3 hours) — All 7 arities, reuses sync patterns
4. **Mixed Combine** (30 minutes) — 2 overloads for arity 2
5. **Gate** (1 hour) — All 7 arities, calls through to Combine
6. **Destructured Map/Bind/Tap** (3–4 hours) — 7 arities × 3 operations × 2 (sync/async for Bind/Map, sync-only for Tap)
7. **Tests for all above** (4–6 hours) — Comprehensive coverage per test matrix

### Verification Checklist per Feature

- [ ] All arities 2–7 have both sync and async variants (where applicable)
- [ ] Left-to-right short-circuit behavior verified
- [ ] Null-valued success (`Result<string?>.Success(null)`) handled correctly
- [ ] `.Value!` null-forgiving operators only used after `IsSuccess` check
- [ ] `ConfigureAwait(false)` on all async methods
- [ ] Generic vs non-generic overload resolution tested
- [ ] Same-type Combine resolves correctly (`Combine(Result<int>, Result<int>)`)
- [ ] Integration tests: Combine→Map→Bind chains

---

## Phase 2 Implementation Plan

### Dependencies
- Phase 1 complete

### Order of Implementation

1. **TrySelect/TrySelectAsync** (2 hours) — Core implementation with indexed overload
2. **Traverse aliases** (15 minutes) — Forwarding methods
3. **Tests** (2–3 hours) — Including lazy enumeration verification

### Verification Checklist

- [ ] Empty collection returns empty success list
- [ ] Lazy `IEnumerable` never enumerates past first failure
- [ ] Indexed overload provides correct 0-based indexes
- [ ] Return type is `IReadOnlyList<T>`, not `List<T>` or `IEnumerable<T>`

---

## Phase 3 Implementation Plan

### Dependencies
- Phase 1 complete (analyzers need to detect patterns that Combine solves)

### Order of Implementation (by complexity)

1. **THR0062 (Destructured lambda)** — Simple pattern match on `.Map(t => t.Item1)`
2. **THR0064 (Undocumented discard)** — Detect `_ = result` without `.TapError()`
3. **THR0067 (Empty TapError)** — Detect empty lambda body
4. **THR0068 (Redundant IsSuccess check)** — Detect `if (result.IsSuccess) { use result.Value }`
5. **THR0060 (Combine over Bind staircase)** — Detect independent nested Bind
6. **THR0071 (Combine over tuple assembly)** — Detect `a.Bind(x => b.Map(y => (x, y)))` where inner doesn't use `x`
7. **THR0061 (Combine over sequential guards)** — Detect sequential `if (result.IsFailure) return` blocks
8. **THR0069 (TrySelect over loop)** — Detect `foreach + if-failure-return + list.Add` pattern
9. **THR0070 (OrElse over fallback)** — Detect `if (result.IsFailure) result = fallback()` pattern
10. **THR0063 (Excessive Combine arity)** — Detect 8+ arity nested Combine
11. **THR0065 (Repeated ConvertFailure)** — Count `.ConvertFailure<T>()` calls in method
12. **THR0066 (Deep Bind nesting)** — Count Bind depth, suppress when THR0060 fires

### Code Fix Providers

Analyzers marked "Code Fix? Yes" need a code fix provider:
- THR0060, THR0061, THR0062, THR0069, THR0070, THR0071

### Verification Checklist per Analyzer

- [ ] Fires on intended pattern
- [ ] Does NOT fire on similar but valid patterns (false positive guards)
- [ ] Suppressed in test projects (via `TestProjectDetector`)
- [ ] Code fix produces compilable code
- [ ] Code fix preserves formatting where possible
- [ ] Diagnostic message includes [what you wrote] + [what to write instead]

---

## Delta Migration Strategy

This is NOT part of the Throwaway.Core implementation but documents how Delta should adopt these features once shipped.

### Target Areas (from codebase audit)

1. **Bind Staircases** (~5 instances) — `Automation.Create`, `BuildLifecyclePolicy`, `AggregateSystemMetricsAsync`
2. **Sequential Guards** (~74 instances) — Scattered across handlers, especially validation-heavy code
3. **Tuple Assembly** (~25 instances) — `X.Map(x => Y.Map(y => (x, y)))` patterns
4. **Loop → TrySelect** (~5 instances) — `foreach + if-failure-return + list.Add` patterns
5. **Result Discards** (27+ instances) — `_ = result.TapError(...)` to validate intent

### Migration Order

1. **Enable analyzers first** — Let the codebase tell you what needs attention
2. **Apply code fixes** — Start with non-controversial automatic fixes (THR0062, THR0069)
3. **Manual refactors** — Review THR0060/THR0061/THR0071 suggestions and apply where helpful
4. **Validate** — Run full test suite after each batch of changes

### What NOT to Change

- Deep Bind nesting where operations genuinely depend on each other (THR0066 should fire in these cases — evaluate case-by-case)
- Code that's already clear and readable — Combine is a tool, not a mandate
- Single-operation chains — `.Bind()` is perfectly fine for one or two steps

---

## Performance Considerations

### Combine

- **Sync**: O(N) where N is arity, with early exit on first failure
- **Async**: O(N) parallel execution cost + O(N) serial checking, tasks run concurrently via `Task.WhenAll`
- **Allocation**: One `Result<T>` instance for the combined result, no intermediate allocations

### TrySelect

- **Best case**: Fails on first item, O(1) items evaluated
- **Worst case**: All items succeed, O(N) with one List allocation
- **Lazy enumeration**: No upfront cost, items after failure are never evaluated

### OrElse

- **Success case**: Fallback lambda is never allocated or executed
- **Failure case**: One additional allocation for the fallback result

### Analyzer Performance

- All analyzers use syntactic analysis (no semantic model where possible)
- O(nodes) where nodes is the number of relevant statements in the method
- No inter-procedural analysis

---

## Success Criteria

Each phase is complete when:

### Phase 1
- [ ] All Combine overloads (sync/async/mixed/non-generic/Gate) implemented
- [ ] All destructured Map/Bind/Tap overloads implemented
- [ ] `AsTask` bridge implemented
- [ ] All tests pass (≥95% coverage on new code)
- [ ] No compiler warnings in Throwaway.Core
- [ ] Delta codebase can compile and run with new Throwaway.Core package

### Phase 2
- [ ] TrySelect/TrySelectAsync implemented with indexed overloads
- [ ] Traverse aliases implemented
- [ ] All tests pass including lazy enumeration verification
- [ ] Delta codebase compiles

### Phase 3
- [ ] All 12 analyzers implemented
- [ ] Code fix providers implemented for THR0060/THR0061/THR0062/THR0069/THR0070/THR0071
- [ ] All analyzer tests pass (positive + negative cases)
- [ ] Running analyzers on Delta produces expected diagnostics
- [ ] Code fixes produce compilable C# when applied

---

## Versioning Strategy

- **Phase 1**: `Throwaway.Core` 3.0.0 (breaking change via new static methods, though source-compatible)
- **Phase 2**: `Throwaway.Core` 3.1.0 (feature addition)
- **Phase 3**: `Throwaway.CodeAnalysis.Analyzers` 2.0.0 (new analyzer IDs)

All phases are independently shippable. If Phase 2 is delayed, Phase 1 can ship first. Phase 3 depends on Phase 1 but not Phase 2.
