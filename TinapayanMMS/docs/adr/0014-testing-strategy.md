# 0014. Testing strategy

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0006, with a level for the wire (ADR 0002).

## Context

TinapayanRMS tests each layer where it's lowest-priced to test it well, on a real PostgreSQL and with nothing mocked but what
only a window has. MMS adds a network between the screens and the use cases, which needs its own check.

## Decision

| Level | What | How |
|---|---|---|
| Rules | `*Rules`, validators, unit conversions, lot proposals | Plain unit tests (ApplicationCore.Tests); decimal data in `[MethodDataSource]` methods as `m` literals |
| Drafts' invariants | Random sequences of edits, loads, undos and saves | CsCheck model-based tests (Presentation.Tests): undoing every step gives back the record as loaded; the dirty check equals "differs from what was saved"; every figure equals a fresh working-out |
| Persistence and stock | Repositories, `StockPoster`, numbering, two PCs at once | On PostgreSQL (Infrastructure.Tests), with concurrency tests that run two saves side by side |
| Use cases | Every editor and query, its rules, rights and changes published | On PostgreSQL (UseCases.Tests), with a test user and a recording change feed |
| The wire | Every use case through `Client` to MMS Server | `Microsoft.AspNetCore.TestHost` over PostgreSQL (Server.Tests): each method's round trip, 401, 403, 409, 422, the pinned certificate |
| Screens | A view or form over the use cases in process | Presentation.Tests, on `UiThread`, over PostgreSQL |
| Components | Drawing, binding, keys | bUnit (Components.Tests) |
| Page scripts | `app.js` and `vim.js` | Headless Edge (Tinapayan.Shared.PageScripts.Tests, ADR 0016 and 0036) |
| The architecture | Layers, data access, the wire, sizes, numbers | Components.Tests' `Architecture/` (ADR 0013) |
| The window | Focus, typing, printing, dialogs, the title bar | The `run-tinapayanmms` driver, by hand for each screen a change reaches |

- **Tests use a real database, never the dev `tinapayanmms` one**: each database test project has its own
  (`tinapayanmms_test_<project>`), reset by Respawn before each test.
- **A bug fixed gets the test that would have caught it**, at the lowest level that can show it.

## Consequences

- The suite needs PostgreSQL, on the PC and in CI (ADR 0017).

## Amended 2026-12-10: setup's tests fake what needs an administrator

Setup (ADR 0031) changes the PC itself: a Windows service, firewall rules, an MSI's removal and a startup task, each
needing an administrator and each leaving the PC changed. `Setup.Tests` fakes those four, and only those, as only a
window is faked elsewhere. Folders, the registry (under the test's own `HKEY_CURRENT_USER` key) and PostgreSQL (the
project's own database) are real. The rollback is tested by failing each step in turn and comparing what's left with
what was there before. The four fakes are checked against the real thing on a test copy of the server on a developer's
PC (`--test-instance`), never the business's.

## Rejected

- **Mocking the use cases under the screens.** A mock agrees with whatever the screen expects; the real ones on a real
  database don't.
