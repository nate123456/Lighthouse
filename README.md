# Throwaway

Exception-free error handling for C#. A lightweight Result pattern library with Roslyn analyzers that guide you toward explicit, composable error handling.

[![NuGet](https://img.shields.io/nuget/v/Throwaway.Core.svg)](https://www.nuget.org/packages/Throwaway.Core/)
[![NuGet](https://img.shields.io/nuget/v/Throwaway.CodeAnalysis.Analyzers.svg)](https://www.nuget.org/packages/Throwaway.CodeAnalysis.Analyzers/)

## Overview

Throwaway provides:

- **`Result<T>` and `Result` types** - Explicit success/failure containers that replace exceptions for business logic
- **Rich composition operators** - `Bind`, `Map`, `Match`, `Tap`, `Combine`, `TrySelect`, `OrElse`, and more
- **Heterogeneous Combine** - Compose Results of different types into tuples
- **Roslyn analyzers with code fixes** - Detect anti-patterns and guide refactors in real-time

## Installation

```bash
dotnet add package Throwaway.Core
dotnet add package Throwaway.CodeAnalysis.Analyzers
```

## Quick Start

```csharp
using Throwaway.Core;

public Result<User> GetUser(string id)
{
    // Explicit success or failure
    var userResult = await _db.GetUserAsync(id);
    if (userResult == null)
        return Result<User>.Failure(Error.NotFound("User not found"));

    return Result<User>.Success(userResult);
}

// Consume with explicit handling
userResult.Match(
    user => Console.WriteLine($"Hello {user.Name}"),
    error => Console.WriteLine($"Error: {error.Message}")
);

// Or pipeline operations
userResult
    .Bind(user => LoadPreferences(user.Id))
    .Tap(prefs => Console.WriteLine($"Loaded {prefs.Count} preferences"))
    .MapError(error => Error.Internal("Failed to load user"));
```

## Heterogeneous Combine

Combine independent Results of different types into a single tuple Result:

```csharp
using Throwaway.Core;
using static Throwaway.Core.Result;

var nameResult = ValidateName(input.Name);
var emailResult = ValidateEmail(input.Email);
var ageResult = ValidateAge(input.Age);

var combined = Result.Combine(nameResult, emailResult, ageResult);

combined.Match(
    (name, email, age) => CreateUser(name, email, age),
    error => HandleError(error)
);
```

Async version with parallel execution:

```csharp
var combined = await Result.CombineAsync(
    ValidateNameAsync(input.Name),
    ValidateEmailAsync(input.Email),
    ValidateAgeAsync(input.Age)
);
```

## Result Patterns

### Bind (chain fallible operations)

```csharp
userResult
    .Bind(user => LoadPreferences(user.Id))
    .Bind(prefs => ApplyTheme(prefs.SelectedTheme));
```

### Map (transform success values)

```csharp
userResult.Map(user => user.Name.ToUpper());
```

### Match (handle both branches)

```csharp
userResult.Match(
    user => $"Hello {user.Name}",
    error => $"Error: {error.Message}"
);
```

### Tap (side effects)

```csharp
userResult.Tap(user => _logger.LogInformation("Got user {UserId}", user.Id));
```

### TrySelect (apply fallible operations to collections)

```csharp
var userIds = new[] { 1, 2, 3 };
var results = await userIds.TrySelectAsync(id => GetUserAsync(id));

// Returns all successes OR first failure
```

### OrElse (fallback on failure)

```csharp
var result = await GetFromCacheAsync(key)
    .OrElse(() => GetFromDatabaseAsync(key))
    .OrElse(() => Result<User>.Success(DefaultUser));
```

## Destructured Binding on Combined Results

```csharp
Result.Combine(
    ValidateName(name),
    ValidateEmail(email),
    ValidateAge(age)
).Bind((validName, validEmail, validAge) =>
    CreateUser(validName, validEmail, validAge)
);
```

## Analyzer Diagnostics

The analyzer package detects and helps fix common anti-patterns:

| ID | Name | Severity | Fix? |
|----|------|----------|-----|
| THR001 | Unhandled Result | Warning | No |
| THR003 | Result<T> creation not assigned | Info | No |
| THR006 | Unchecked Error access | Warning | No |
| THR300 | Missing failure branch | Warning | No |
| THR306 | Discarded Error in Match | Warning | No |
| THR060 | Combine over Bind staircase | Info | Yes |
| THR061 | Combine over sequential guards | Info | Yes |
| THR062 | Destructured lambda | Info | Yes |
| THR069 | TrySelect over loop | Info | Yes |
| THR070 | OrElse over fallback pattern | Info | Yes |
| THR071 | Combine over tuple assembly | Info | Yes |

## Documentation

- [Design Spec: Heterogeneous Combine](docs/2026-03-21-heterogeneous-combine-design.md)

## License

MIT
