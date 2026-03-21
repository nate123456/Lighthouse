# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-03-21

### Added

- `Result` and `Result<T>` types with success/failure semantics and structured error propagation.
- Functional composition extensions: `Bind`, `Map`, `Ensure`, `Tap`, `Match`, `OrElse`, `TrySelect`, `Destructure`, and `AsTask`.
- `Combine` for aggregating multiple results, including heterogeneous overloads for arities 2 through 6.
- 20+ Roslyn analyzers and code fixes (THR001--THR026) covering common Result pattern misuse, unreachable code paths, and API guidance.
- `Throwaway.TestHelpers` package with assertion utilities for unit testing Result-returning code.
- `Throwaway.TestHelpers.FluentAssertions` package integrating Result assertions into the FluentAssertions API.

[1.0.0]: https://github.com/sansiquay/throwaway/releases/tag/v1.0.0
