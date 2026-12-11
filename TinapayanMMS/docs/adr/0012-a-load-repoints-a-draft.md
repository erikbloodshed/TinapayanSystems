# 0012. A load re-points a draft; it doesn't merge saves made elsewhere

**Status:** Accepted, 2026-12-08, as TinapayanRMS's ADR 0007, with the live changes of ADR 0005.

## Context

Several people edit MMS's records from several PCs, and every PC hears of every save (ADR 0005). A form open on one PC
may be the record another PC just saved.

## Decision

- **A draft's `Rebase` re-points it at a load's fresh copies of what it refers to, by id, and changes nothing typed.**
- **A save made elsewhere is followed only while nothing is typed** in the form; the form reloads it.
- **Otherwise the form's Save is refused** by the saved-version check (the record's `UpdatedAt` as the form took it, compared by
  `SavedVersionRules` as TinapayanRMS's is; 409 over the wire): "Another
  PC changed this since you opened it. Reload it, then make your change again."
- There's no three-way merge.

## Consequences

- Nobody's save silently undoes another's, and nobody loses what they're typing to a reload.

## Rejected

- **A three-way merge of the two saves.** TinapayanRMS weighed it (its ADR 0002) and turned it down: complex, and for
  forms that are rarely edited by two people at once.
