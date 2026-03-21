using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Throwaway.CodeAnalysis.Analyzers.Tests;

public static class AnalyzerTestHelper
{
    public static CSharpAnalyzerTest<TAnalyzer, DefaultVerifier> CreateTest<TAnalyzer>(
        string source,
        params DiagnosticResult[] expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = Net10WithThrowaway,
        };
        test.ExpectedDiagnostics.AddRange(expected);
        return test;
    }

    public static ReferenceAssemblies Net10WithThrowaway { get; } =
        ReferenceAssemblies.Net.Net90 // closest available; analyzer tests don't need runtime
            .AddPackages([new PackageIdentity("FluentAssertions", "8.6.0")]);

    public const string ResultStub = """
        namespace Throwaway.Core
        {
            public readonly record struct Result
            {
                public bool IsSuccess { get; init; }
                public bool IsFailure => !IsSuccess;
                public Error? Error { get; init; }
                public static Result Success() => new() { IsSuccess = true };
                public static Result Failure(string message) => new() { IsSuccess = false, Error = new Error(message) };
                public static Result Failure(Error error) => new() { IsSuccess = false, Error = error };
                public static Result<(T1, T2)> Combine<T1, T2>(Result<T1> r1, Result<T2> r2) => default;
                public static Result<(T1, T2, T3)> Combine<T1, T2, T3>(Result<T1> r1, Result<T2> r2, Result<T3> r3) => default;
            }

            public readonly record struct Result<T>
            {
                public bool IsSuccess { get; init; }
                public bool IsFailure => !IsSuccess;
                public T? Value { get; init; }
                public Error? Error { get; init; }
                public static Result<T> Success(T value) => new() { IsSuccess = true, Value = value };
                public static Result<T> Failure(string message) => new() { IsSuccess = false, Error = new Error(message) };
                public static Result<T> Failure(Error error) => new() { IsSuccess = false, Error = error };
                public Result<TResult> Map<TResult>(System.Func<T, TResult> map) => default;
                public Result<TResult> Bind<TResult>(System.Func<T, Result<TResult>> bind) => default;
                public Result<T> Ensure(System.Func<T, bool> predicate, string error) => default;
                public Result<T> Tap(System.Action<T> action) => this;
                public Result<T> TapError(System.Action<Error> action) => this;
                public Result<TResult> ConvertFailure<TResult>() => default;
                public static implicit operator Result(Result<T> result) => default;
            }

            public record Error(string Message)
            {
                public string Code { get; init; } = "";
            }
        }

        namespace Throwaway.Core.Extensions
        {
            public static class ResultExtensions
            {
                public static Result<T> OrElse<T>(this Result<T> result, System.Func<Result<T>> fallback) => default;
                public static Result<T> TrySelect<T, TSource>(this System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, Result<T>> selector) => default;
            }
        }
        """;
}
