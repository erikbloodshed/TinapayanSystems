# 0038. TinapayanBMS asks the warehouse with a key of its own

**Status:** Accepted, 2026-12-13, the owner choosing "Move the warehouse from BMS to MMS" and, for its requisitions, "Yes,
approve in MMS". The server's side of the hand-over ADR 0019 set out; TinapayanBMS's is in its PLAN.md. **Superseded in part,
2026-12-15, by ADR 0041**: a new requisition is refused, since the warehouse types production's paper slip in as it releases
it; one filed before is still told, cancelled and sent back against.

## Context

Each person signs in to MMS (ADR 0004), in an app that keeps their session. TinapayanBMS has one password for the business and
signs its forms with typed names, on several PCs. It needs to see what the warehouse has, file production's requisition, hear
what became of it, and say what never arrived: four things, and nothing else of MMS's.

## Decision

- **A key for each app**, made by an administrator in Settings → Server → Connected Apps: 256 random bits, shown once, kept as
  its SHA-256. It goes in an `X-Api-Key` header, over HTTPS, as the business's other services have it.
- **The key opens `/api/v1/production` and nothing else** (`AppKeyAuthentication`, the only scheme those endpoints take). A
  person's session doesn't open them, nor the key any other.
- **What comes in with it is raised by a user of the app's own**, with the Edit right in Requisitions and Returns alone. The
  forms' rules are then the screens' own (`RequisitionEditor`, `StoresReturnEditor`), and nobody is kept from approving a
  requisition because the app raised it under their name (ADR 0024). Who asked in TinapayanBMS is in its remarks.
- **A requisition arrives as Submitted**, like any department's, and is approved, cut or rejected in MMS.
- **The sender gives each form an id** (`source_id`, unique), and the calls name it: a request sent again after a lost answer
  files nothing more, and the sender can always ask after what it sent.
- **A material is TinapayanRMS's id** (ADR 0020), **and a quantity is in its grams** for an item kept in kilograms, as the import
  makes every ingredient (`ProductionUnits`): a kilogram is always 1,000 grams. What's asked for is rounded up to the next
  0.1 g. One MMS has no item for, or keeps in any other unit than TinapayanRMS, is named and refused: nothing is guessed.
- **What was released but never arrived comes back as a draft return**, for the warehouse to look into and post. Stock moves
  only when one of its own people says so.

## Consequences

- A lost PC's key is taken away by removing it, with no password to change.
- The records are copied by hand into TinapayanBMS (`ApplicationCore/Mms/MmsContracts.cs`), as TinapayanRMS's are here: change
  them together, and install MMS Server first.

## Rejected

- **TinapayanBMS signing in as a person.** A session ends, and a person's rights would open all they can.
- **TinapayanBMS reading MMS's section of the database.** MMS Server is the only way in (ADR 0008), and its rules would be passed by.
- **Posting the missing goods straight back.** A lot that never arrived may be on the road, spilled or miscounted: the warehouse knows.
