# 0009. CI on GitHub again, the apps side by side

Accepted 2026-12-13, the owner: "can we create a ci workflow that is modular and can be run in parallel in the github?", then
"bring that back". Supersedes TinapayanRMS's ADR 0024 and TinapayanMMS's ADR 0032 where they say that nothing runs on GitHub.
The check on the PC before a push, which they set, stays.

## Why

Each app's workflow went on 2026-12-11, as runs of 8 to 15 minutes hampered the work. Since then a change to `Shared/` reaches
all four apps, one after another on one PC, and nothing builds a clean checkout: a file left out of a commit shows only on
another PC. A pull request, Dependabot's every week among them, shows nothing of whether it's safe to merge.

## Decision

- **One check, written once** (`scripts/Check-App.ps1`): the build with warnings as errors, the missing-migration check and the
  whole suite. `scripts/Check-BeforePush.ps1` runs it on the PC, GitHub runs the same script. Which apps a change reaches is
  one script's to say for both, `scripts/Get-ReachedApps.ps1`.
- **In parts that know nothing of each other**: `.github/workflows/ci.yml` finds the apps and gives the one answer;
  `check-app.yml` checks an app, whichever it's told; `.github/actions/dotnet` and `.github/actions/postgres` set a machine up.
  Another app is a name in the scripts.
- **Side by side**: every app reached at once, each as two jobs on machines of their own. *Window* builds the whole solution and
  runs the tests that read the window's assembly, which needs the MAUI workload; *Tests* is every other test project and the
  migration check, which don't, so only one job in two waits for that install.
- **It runs after each push to `main`, on each pull request, and by hand** from the Actions tab, for one app or all. A change to
  the workflow or its scripts checks every app.
- **Nothing waits for it.** Changes still go straight to `main`, which isn't protected. A run that fails is fixed next.

## Turned down

- **Building once and handing the output to the test jobs**: gigabytes to upload and download, for a build of a minute or two.
- **A job for each test project**: each would spend longer on its machine than on its tests.
- **The window's own check** (`Test-Window.ps1`) and **setup's** (`Test-Setup.ps1`): they need a desktop session and the PC as the
  business has it, so they stay runs by hand.

## Consequences

- The repository has to stay public for this to cost nothing: GitHub counts a private one's minutes, and a Windows minute as two.
- A test that leans on the PC's speed can fail there and not here. It's an open item of its app, as one that fails here is.
