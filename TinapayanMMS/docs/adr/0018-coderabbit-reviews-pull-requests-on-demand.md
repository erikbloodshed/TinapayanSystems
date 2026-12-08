# 0018. CodeRabbit reviews pull requests opened on demand

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0022.

## Context

A second reader catches what the first misses. TinapayanRMS has CodeRabbit review pull requests when the owner wants a
change reviewed, and Dependabot's.

## Decision

- **CodeRabbit reviews pull requests into `main`** (`.coderabbit.yaml`), profile `chill`, leaving out the migrations'
  generated Designer files, the model snapshot and the compiled model. It reads `CLAUDE.md` and `tests/CLAUDE.md`.
- **A change goes through a pull request when the owner wants it reviewed**: a branch, a pull request, CodeRabbit's
  review and CI's run, the findings fixed or answered, then a squash merge. Every other change goes straight to `main`.
- **Dependabot's pull requests are reviewed too**, and merged each on its own once CI passes.
- **It's advisory, never a gate**, and doesn't take the place of `/code-review` for a structural change (ADR 0017).

## Consequences

- A review when one is wanted, at no cost to the changes that don't need one.

## Rejected

- **Requiring its review.** A required check would refuse the pushes straight to `main` that ADR 0017 makes the rule.
