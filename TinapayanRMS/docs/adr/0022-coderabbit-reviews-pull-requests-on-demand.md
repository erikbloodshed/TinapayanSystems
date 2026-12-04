# 0022. CodeRabbit reviews pull requests opened on demand

**Status:** Accepted, 2026-12-05, the owner asking "i want to use coderabbit on my github repository to help in reviewing
the codebase" and choosing "PRs on demand" over a pull request for every change, one for each structural change, and
CodeRabbit's CLI on the PC. Narrows [ADR 0013](0013-ci-on-github-changes-straight-to-main.md): a change may go to `main`
through a pull request when the owner wants it reviewed; everything else 0013 decided stands.

## Context

CodeRabbit is a hosted AI reviewer, installed as a GitHub App. It reviews a pull request's diff, comments on its lines,
and answers questions asked of it there; it reviews nothing pushed straight to a branch. It reviews a pull request when
it's opened and on each push to it, and again when asked by a comment of `@coderabbitai review`. Its plans page said a
public repository with fewer than 10 stars is reviewed only when asked, but the owner's installation is on its Advanced
plan (10 reviews an hour included) and reviewed this ADR's own pull request, #29, unasked on 2026-12-05.

ADR 0013 sends every change straight to `main`, checked by the CI run its push starts, a structural one reviewed first
by `/code-review` of the working tree. The only pull requests are Dependabot's. Installed on its own, CodeRabbit would
review those and nothing else.

The repository has been public since 2026-11-25 (ADR 0013), so CodeRabbit sees nothing that isn't already published, and
no secret has ever reached a commit. Its comments, and what it learns from the owner's answers, are kept by CodeRabbit.

## Decision

- **CodeRabbit is installed on the repository and reviews pull requests into `main`** (`.coderabbit.yaml`): a draft
  isn't reviewed until it's marked ready. Its profile is the balanced one (`chill`), it keeps reviewing however many
  pushes a pull request takes, and it doesn't review the migrations' generated Designer files and model snapshot, the
  compiled model or the golden master's backup. A migration's own file and the golden master's approved figures stay in
  review: a hand edit to the one, and what a change moved in the other, are what a reviewer should see. It reads
  `CLAUDE.md` and `tests/CLAUDE.md` as the repository's guidelines, with a few of their rules restated per folder.
- **A change goes through a pull request when the owner wants it reviewed**: a branch, a pull request into `main`,
  CodeRabbit's review and CI's run on it, the findings fixed or answered there, then a squash merge, so `main` keeps one commit per piece of work. Every other
  change still goes straight to `main`.
- **Dependabot's pull requests are reviewed too**, and still merged each on its own once CI passes
  (ADR 0013).
- **It's advisory, never a gate.** No ruleset requires its review or its status, and `main` stays unprotected (ADR 0013).
  It doesn't take the place of `/code-review`: a structural change is still reviewed that way before it's committed, and
  its row in the build plan's log says what that review found, and what CodeRabbit's did if it had one.

## Consequences

- A change the owner is unsure of gets a second reviewer that reads the whole pull request on GitHub, with no setup on
  the PC.
- A change sent through a pull request reaches `main` later: after CI's run on the pull request (12 to 20 minutes, ADR
  0013) and the review, where a straight push reaches it at once.
- CodeRabbit sees only the pull request and the repository: it can't build the solution, run the suite or open the
  window, so CI and the checks in the window (ADR 0006) still decide whether a change works.
- Its review is free while the repository is public; were it made private again, CodeRabbit would need a paid plan, as
  GitHub's runners would (ADR 0013).
- A review nobody asked for is left out silently, as ADR 0013 found of `/code-review`. A pull request with no CodeRabbit
  summary hasn't been reviewed: its absence isn't a clean review ("No actionable comments" in its summary is one).

## Rejected

- **A pull request for every change, each reviewed.** Rejected in ADR 0013 for the wait on each merge; CodeRabbit's
  review would add to that wait.
- **A pull request for each structural change only**, as ADR 0005 had it. Also rejected in ADR 0013; the owner chose to
  open one when wanted instead.
- **CodeRabbit's CLI on the PC, reviewing the working tree before a push.** Nothing would change on GitHub, but it's a
  second local reviewer beside `/code-review`, and it ran only on macOS and Linux (WSL on Windows) when last checked.
- **CodeRabbit in place of `/code-review`.** It sees only what a pull request holds, and a change pushed straight to
  `main` has none.
