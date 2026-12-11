# 0010. Layers, use cases and drafts; the use cases are the wire's contract

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0002 as it stands after its migration (its ADR 0009), with
Server and Client added for ADR 0002.

## Context

TinapayanRMS's screens reach their data only through use cases, and each record screen is a draft, a form and a view.
That shape is what lets MMS's screens run over the network unchanged (ADR 0002): a use case's call is one request.

## Decision

```
Maui ─► Components ─► Presentation ─► UseCases (interfaces, records) ─► ApplicationCore ─► Domain
           │                              ▲                                   ▲
           └─► Client ─ HTTPS ─► Server ──┴─ UseCases (implementations) ─► Infrastructure
Components, the app's composition root, never references Infrastructure; Server, the server's, never Presentation.
```

- **`Domain`** holds the entities and has no dependencies. **`ApplicationCore`** holds the rules (static `*Rules`
  classes), the repository interfaces and the FluentValidation validators, and throws `BusinessRuleException`.
  **`Infrastructure`** holds EF Core, Dapper, the repositories and `StockPoster` (ADR 0022).
- **`UseCases`** holds what the screens do with the records: one editor per record for its commands, and query services
  for the lists and reports, each interface and its records public, each implementation `internal`, registered by
  `AddTinapayanMMSUseCases()`. They own the transaction (`IUnitOfWork`), validation, the rights (ADR 0004), the
  saved-version check and the change published (ADR 0005). A save takes a request and gives a result.
- **`Server`** maps each use-case method to an endpoint; **`Client`** implements each interface over HTTPS (ADR 0002).
- **Each record screen in `Presentation` is three pieces**: an `XDraft`, the editing model, mutable and observable, with
  no I/O; an `XForm`, the screen's tabs, picks, commands and undo over the draft; and an `XState`, the view's list and
  record tabs. `Presentation` holds no MAUI, Blazor or Syncfusion type.
- **Each folder is its own namespace, and files are grouped by kind**, a screen's by screen.

## Consequences

- The screens don't know where the use cases run, so `Presentation.Tests` runs them in process over a test database, as
  TinapayanRMS's do, and `Server.Tests` checks the wire separately.
- The layers are checked by `LayerTests.MayReference` (ADR 0013).

## Rejected

- **A separate contracts project** beside `UseCases`. The interfaces and their records are the use cases; keeping the
  implementations `internal` keeps the app from running one.
- **Screens over repositories**, as TinapayanBMS's are. Nothing would cross the network but the database itself.
