# 0049. Stock is kept by place, with no lots or expiry

**Status:** Accepted, 2026-12-19, the owner: "Let's remove the receiving by lot, it complicates the process, inflow
doesn't have a notion of a lot". Asked how far, they chose to remove lots and expiry both, inFlow's way. Supersedes ADR
0023. Amends ADR 0022 (a level is per item and place, not per lot), 0045 (a return takes from a place, not a lot), 0047
(a non-stocked line is marked as such, not by having no lot) and 0048 (the Storage table posts to a place, and opens no
lot).

## Context

Stock was kept per item, lot, location and sublocation (ADR 0023). Every form that moves stock asked for a lot: the
Receive tab a lot number and expiry, the Return tab a lot, the Release panel a lot at a place, and each Stock Control
form a lot. An item said whether it tracks expiry and its shelf life, and Settings said whether the Receive tab asks for
the lot and the expiry, and how many days before its date a lot is near expiry. Releases took the earliest expiry first
and refused what was past its date, and a report listed what was expiring.

In use it was more than the business wanted. A delivery's lot and expiry had to be read off the sacks and typed in, and every
form after that asked which lot again. inFlow, which the business's way of working follows, keeps a product's quantity at
each location and nothing finer.

## Decision

- **Stock is an item's quantity at a place**, a location and its sublocation, in the standard unit. `StockLevel` and
  `StockMovement` lose their lot, and a level is unique by item, location and sublocation, compared without case as every
  name is. `StockPoster` is still the only writer (ADR 0022), locking and posting per place; the negative-stock setting
  is kept.
- **No form asks for a lot or an expiry**:
  - The Receive tab settles each row into its place.
  - A row of the Return tab takes back what came on a received line from a place the item is at. That is never more
    than came on the line and hasn't gone back, nor more than the place has.
  - A release picks places, proposed from where the requisition is issued from first, the item's own sublocation first
    there, then elsewhere (marked so).
  - A return to stores goes back to the place the release took from.
  - An adjustment, a wastage, a count sheet and a transfer each name an item at a place. A count sheet snapshots per place.
  - The Storage table (ADR 0048) posts each change straight to its place.
- **Expiry is gone with the lots**: no earliest-expiry-first, no refusal of what's past its date, no Expiring report, and
  an item has no Tracks Expiry or Shelf Life. Settings → Stock and Purchasing keeps the Receive tab's Sublocation and
  Temperature columns and negative stock, and drops Lot, Expiry and the near-expiry days. (Since 2026-12-20 the
  temperature is gone too, and Sublocation starts off: the build plan's log.)
- **A non-stocked item's lines (ADR 0047) carry `BringsStock`** on a received line and a release line, where a line with
  no lot used to say so.
- **TinapayanBMS's wire is kept as it is**: `ProductionLot` still has its lot number (empty) and expiry (none), and the
  stock it asks about on a day is all the stock, so BMS reads MMS unchanged.
- **The data in use is carried over by SQL written into the migration** (`RemoveLots`), as ADR 0042's was. It is the
  second exception to migrations coming only from `dotnet ef migrations add`. The generator can drop a table but not
  merge what was in it. The step does three things:
  - It adds up the levels of each item at each place into one.
  - It marks the received and release lines that brought stock.
  - It merges an open count sheet's lines per place.

  The lot numbers and expiry dates are then dropped with their columns.

## Consequences

- Receiving is a quantity and a place, and every form after it picks a place, as in inFlow.
- **The lots and expiry dates in the database are lost on the update**, and the migration's `Down` refuses, saying so:
  put back empty, every level would name a lot that isn't there. A backup taken before the update (Settings → Backups)
  is the only way back. The apps only ever migrate up, so only a developer's `dotnet ef database update` meets it.
- What's near or past its date is no longer shown anywhere: the warehouse checks dates on the shelf. A recall can't be
  traced to the department a lot went to.
- A release no longer refuses an expired sack, and proposes no order by date.
- MMS Server and every PC's app update together, as the wire's records changed.

## Rejected

- **Keeping lots but not asking for them** (every receipt a lot named after its order, expiry kept): the forms still
  picked lots, which is what the owner found too much, and the expiry would still be typed in.
- **Keeping expiry per place without lots**: one place holds sacks of several dates, so a place has no one expiry, and
  earliest-expiry-first needs the lots it was built on.
- **Leaving the old lots' levels as they were, one row each**: a place would show several rows for one item with nothing
  to tell them apart.
