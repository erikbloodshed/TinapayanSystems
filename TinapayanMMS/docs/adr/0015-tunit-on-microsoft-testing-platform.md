# 0015. TUnit on Microsoft.Testing.Platform

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0016, at TUnit's latest release (1.90.6) at the start.

## Context

The business's apps test with TUnit on Microsoft.Testing.Platform, AwesomeAssertions for the assertions.

## Decision

- **Every test project runs on TUnit** (`TUnit.Engine`; `Tests.Common` takes `TUnit.Core`, so it stays a library), on
  Microsoft.Testing.Platform, which `global.json`'s `test.runner` makes `dotnet test`'s runner. VSTest-style flags
  don't work; tests are picked with `--treenode-filter`.
- **AwesomeAssertions**, an MIT-licensed fork of FluentAssertions' last free release, for the assertions.
- **Every test runs in parallel unless a `[NotInParallel]` key holds it apart**: each database test class carries
  `[NotInParallel(X)]` and a keyed `[ClassDataSource<DatabaseFixture>]`, one database per key.
- **`tests/TestRunSettings.cs` caps the tests running at once at the processor count** and turns off TUnit's reports;
  **`tests/HotReloadReruns.cs` works around TUnit's hot reload reruns**, as TinapayanRMS's do.

## Consequences

- The siblings' fixtures and scripts (`Test-Changed.ps1`, `Watch-Tests.ps1`) come over as they are.

## Rejected

- **xUnit or MSTest.** The siblings' fixtures are TUnit's.
