# 0032. No CI: the checks run on the developer's PC before a push

**Status:** Superseded by the repository's [ADR 0009](../../../docs/adr/0009-ci-in-parallel.md), 2026-12-13, where it says that
nothing runs on GitHub, and by its [ADR 0010](../../../docs/adr/0010-a-quick-check-before-a-push.md) on what the PC checks before a push.
Accepted, 2026-12-11, the owner, once TinapayanMMS had become a folder of TinapayanSystems beside the business's
other apps: "remove ci on TinapayanSystems. It hampers our development since we have tests and code review." As
TinapayanRMS's ADR 0024. Supersedes [ADR 0017](0017-ci-on-github-changes-straight-to-main.md) where it makes GitHub's
workflow the check. The rest of 0017 still stands (changes straight to `main`, one structural change at a time, reviewed
first, the window's check a script run by hand), as does [ADR 0018](0018-coderabbit-reviews-pull-requests-on-demand.md)'s
pull request for CodeRabbit on demand.

## Context

ADR 0017 ran the build, the missing-migration check and the whole suite on GitHub's Windows runner after every push:
about 11 minutes a run, 5 of them installing the MAUI workload. In TinapayanSystems the app's own
`.github/workflows/build.yml` no longer ran, as GitHub runs workflows only from the repository's root, and a root
workflow for the four apps was written the same day but not pushed. The owner judged CI a hindrance: the same checks
run on the PC, and `/code-review` (with CodeRabbit on demand) reads each change.

## Decision

- **No CI.** No workflow runs on GitHub; the app's `.github/workflows/build.yml` is gone.
- **The check before a push is the developer's**, on the PC, the three CI ran: the full rebuild with warnings as errors
  (`dotnet build TinapayanMMS.slnx --no-incremental -warnaserror`), `dotnet ef migrations has-pending-model-changes`
  finding nothing, and the whole suite passing (`dotnet test --solution TinapayanMMS.slnx`).
  `scripts/Test-Changed.ps1` runs what a change reaches while developing; the whole suite still decides when work is
  done.
- **Changes still go straight to `main`**, reviewed as ADR 0017 and ADR 0018 have it.

## Consequences

- A push waits on nothing, and nothing on GitHub says whether `main` builds: only the PC's checks do. A check skipped
  before a push reaches `main` unchecked.
- No clean checkout is built anywhere, so a file the build needs that git doesn't track (ignored, or left out of a
  commit) shows only on another PC.
- Dependabot's `.github/dependabot.yml` is left as it is: inside the app's folder GitHub doesn't read it either, a
  question of its own.

## Rejected

- **CI for only the apps a change reaches**: one workflow at the repository's root, a job per app, with the SDK, its
  MAUI workload and the NuGet packages cached. Still a run after each push, which the owner didn't want.
