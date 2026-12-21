# Contributing to DjongNET

Thank you for your interest in contributing to DjongNET. DjongNET is built to stay zero-dependency, readable, and maintainable over decades.

## Core Principles

1. **Zero NuGet Dependencies**: `src/DjongNET`, `src/DjongNET.Cli`, and `tests/DjongNET.Tests` must rely exclusively on the .NET 9 Base Class Library (BCL).
2. **Zero Warnings**: All projects must compile cleanly with zero warnings and zero errors.
3. **XML Documentation**: Public types and members in `src/DjongNET` must include clear XML doc comments.
4. **No Emojis**: Keep source code, CLI output, tests, and documentation plain and readable without emojis.
5. **Bilingual Docs**: When adding or changing public APIs, update both `docs/*.md` (English) and `docs/id/*.md` (Bahasa Indonesia).

## Development Workflow

1. Fork the repository and create a feature branch from `main`.
2. Run the test suite:
   ```bash
   dotnet run --project tests/DjongNET.Tests
   ```
3. Build the documentation site to verify all links and pages render cleanly:
   ```bash
   dotnet run --project src/DjongNET.Cli -- build:docs
   ```
4. Open a pull request with a clear description of the change and test coverage.
