# Contributing to Throwaway

Thanks for your interest in contributing. This guide covers everything you need to get started.

## Getting Started

1. Fork the repo on GitHub
2. Clone your fork: `git clone https://github.com/<you>/throwaway.git`
3. Create a branch: `git checkout -b your-feature`
4. Make your changes, commit, and push
5. Open a pull request against `main`

## Build & Test

```bash
dotnet build Throwaway.sln
dotnet test Throwaway.sln
```

All tests must pass before submitting a PR.

## Code Style

The repo includes an `.editorconfig` that enforces formatting rules. Run `dotnet format` before committing:

```bash
dotnet format Throwaway.sln
```

PRs with formatting violations will be flagged by CI.

## Pull Request Expectations

- **Tests required** -- every behavioral change or new feature must include tests.
- **Clear description** -- explain what the PR does and why. Link related issues.
- **Small and focused** -- one concern per PR. Large PRs are harder to review and slower to merge.
- **No unrelated changes** -- keep formatting fixes, refactors, and features in separate PRs.

## Adding a New Analyzer Rule

Throwaway ships Roslyn analyzers under the `THR` prefix. To add a new rule:

1. Pick the next available `THR0XX` ID.
2. Add the `DiagnosticDescriptor` in `src/Throwaway.CodeAnalysis.Analyzers`.
3. Implement the `DiagnosticAnalyzer` and, if applicable, a `CodeFixProvider`.
4. Add unit tests covering both the diagnostic and the code fix.
5. Document the rule in `docs/analyzers/` with a description, examples of flagged code, and the suggested fix.
6. Update the analyzer rule table in `README.md`.

## Reporting Issues

- Use [GitHub Issues](https://github.com/sansiquay/throwaway/issues) to report bugs or request features.
- For bugs, include: Throwaway version, target framework, a minimal repro, and the expected vs actual behavior.
- For feature requests, describe the use case and what you'd like to see.

## License

By contributing, you agree that your contributions will be licensed under the MIT License.
