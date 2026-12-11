# 0013. Quality gates the build enforces, reading method bodies

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADRs 0004 and 0010 together, starting with every list empty.

## Context

TinapayanRMS's rules are enforced by the build and by tests that read the code, each a ratchet: what's over a limit is
listed with its count, which may only go down. MMS starts from nothing, so every list starts empty.

## Decision

- **The layers** (`LayerTests.MayReference`, Components.Tests' `Architecture/`): each project references only what ADR
  0010's table allows; a new project fails until it's given a place. No layer below Components uses Blazor, MAUI,
  Syncfusion or WinUI; Domain and UseCases don't use EF Core; Client and Components never reference Infrastructure.
- **Data access** (`DataAccessTests`): no type in Presentation, Components or Client holds or reaches a repository, the
  unit of work, the DbContext or a use case's implementation, read from the IL of its methods.
- **The wire** (`ContractTests`): every method of every use-case interface has an endpoint and a client.
- **Constructor size** (`ConstructorDependencyTests`): a screen's state takes at most six things.
- **File size** (`FileSizeTests`): a Presentation file is at most 700 lines.
- **Numbers** (`DecimalNumbersTests`, `RoundingModeTests`): nothing turns a `double` or `float` into a `decimal`, nothing
  below the screens holds a double, and every rounding names its `MidpointRounding`.
- **Banned APIs** (`BannedSymbols.txt`, RS0030): a decimal from a double or float, `Observable.Switch` but in
  `ScreenState.LoadLatest`, and every way to block on a task.
- **Code metrics** (`.editorconfig`, `.globalconfig`): CA1502 over 25 and CA1506 over 95 for a type or 40 for a member,
  as warnings, which CI refuses; a `.razor` file's code is read as the developer's.
- **Never raise a listed number, add to a list or add a suppression to pass**: split the class, or go through a use case.

## Consequences

- MMS starts with no debts; a list that gains an entry is a decision someone has to argue.

## Rejected

- **Review alone.** A rule a reviewer has to remember is a rule that slips.
