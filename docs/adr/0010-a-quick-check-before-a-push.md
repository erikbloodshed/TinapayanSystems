# 0010. Before a push, only what the change can affect

Accepted 2026-12-13, the owner, asked whether the PC's check should stay as it was now that GitHub makes the same one: "Test
only what changed". Replaces the whole check on the PC before every push, which [0001](0001-shared-core.md) and
[0009](0009-ci-in-parallel.md) kept.

## Why

The whole check of a change to `Shared/` took the PC 27 minutes, one app after another, and at times more memory than it had.
GitHub makes the same check after the push, on clean machines side by side, in 12.

## Decision

- **`scripts/Check-BeforePush.ps1` runs the tests a change can affect**, in every app it reaches: `Test-Changed.ps1`, against
  what's on GitHub. `-Full` still makes the whole check, for a large change or a day without a network.
- **GitHub's run is the whole check.** Whoever pushes looks at its answer. A red one is fixed before anything else is pushed.

## Consequences

- A build warning, a model change with no migration, or a failure in a project the change doesn't reach is found after the push.
  `main` can be red for a quarter of an hour: nobody installs from it without a green run.
- `Test-Changed.ps1` goes by what projects reference. What it can't see (a doc's path, a script) is GitHub's to find.
