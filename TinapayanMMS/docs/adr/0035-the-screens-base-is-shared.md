# 0035. What the screens' states are built on is shared

**Status:** Accepted, 2026-12-13, the owner, with the plan to manage the business's four apps as one repository ("do the remaining
steps"). The repository's [ADR 0006](../../../docs/adr/0006-shared-screens.md) decides it for the four; this one gives the project its place in this app's layers.

## Context

`Presentation/Shared` and `Presentation/Trees` were copied into each of the four apps, and fixed in one at a time.

## Decision

- `Presentation` may reference `Tinapayan.Shared.Presentation` (`LayerTests.MayReference`), beside the layers it already does.
- This app's `RecordScreenState<TSnapshot>`, `RecordViewState<TForm>` and `IRecordListHost` stay as thin classes closing the
  shared ones with its own `SavedVersionCheck`: a record's version here is when it was last saved (`UpdatedAt`).
- The gates that read Presentation's assembly (the layers', the constructors', the data access, the decimals' and the rounding's)
  read the shared one too.

## Consequences

- Reading how undo, the record tabs or a tree works means opening `../Shared/src/Tinapayan.Shared.Presentation`.
- The shared project keeps the rules this app's Presentation does: no UI framework, and no more than six things through a
  constructor.

## Rejected

- **Leaving the copies, with a test that they match**: every fix would still be made four times.
