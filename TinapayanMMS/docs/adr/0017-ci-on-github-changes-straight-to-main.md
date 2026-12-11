# 0017. CI on GitHub, changes straight to main

**Status:** Superseded by [ADR 0032](0032-no-ci-checks-on-the-developers-pc.md), 2026-12-11, where it makes GitHub's
workflow the check: there's no CI.
Accepted, 2026-12-08, as TinapayanRMS's ADR 0013. The repository is public on GitHub (the owner,
2026-12-08), so its runners cost nothing.

## Context

"Done" means the solution builds with no warnings, every test passes, and the model has no change a migration is
missing. TinapayanRMS checks that on GitHub on every push.

## Decision

- **GitHub CI is the one check** (`.github/workflows/build.yml`): on a Windows runner, the SDK `global.json` names with
  the MAUI workload, EDB's PostgreSQL 19 set up as the developer's (the `tinapayanmms` role, its password in
  `pgpass.conf`), the whole solution built with warnings as errors, `dotnet ef migrations has-pending-model-changes`,
  and the whole suite.
- **It runs on every push to `main` and every pull request**, the docs' included, since the suite checks the paths they
  name. Only a push of `.claude/` alone runs nothing.
- **Every change goes straight to `main`**, and is checked by the run its push starts. A run that fails is fixed before
  anything else is pushed. `main` isn't protected.
- **One structural change at a time** (a change ADR 0001 says needs a record), never in a commit with feature work, and
  reviewed with `/code-review` before it's committed; its row in the build plan's log says what the review found.
- **The window's check stays a script run by hand** (`scripts/Test-Window.ps1`), not a step of CI.

## Consequences

- Each commit on `main` has its own answer, and a failure is the next thing fixed.

## Rejected

- **Pull requests for every change.** One developer; the review that matters is `/code-review` before the commit, and
  CodeRabbit's on demand (ADR 0018).
