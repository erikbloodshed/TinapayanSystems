# 0022. Stock levels and movements, per item, lot, location and sublocation, written only by StockPoster

**Status:** Accepted, 2026-12-08, the owner: "Stocks are stored in multiple locations". The model is TinapayanHub's
(`StockLevel`, `StockMovement`, `StockPoster`), with lots (ADR 0023) and no costing (ADR 0025).

## Context

The warehouse keeps stock in several locations (a dry store, a chiller, a freezer), each with shelves or bins, as
inFlow's locations and sublocations are. Many screens ask how much is where: a release's lot proposal, the stock views,
Low Stock, the count sheets. TinapayanBMS sums its stock cards on read under one advisory lock; TinapayanHub keeps a
level per product and place beside an append-only log, both written by one class that locks the products' rows.

## Decision

- **`Location`** is a place the warehouse keeps stock ("Warehouse" is seeded). **`Sublocation`** is a list of
  suggestions per location (a shelf, a bin); one typed on a line that isn't listed is added. A location that holds
  stock can't be taken out of use.
- **`StockLevel`** is the quantity of an item's lot at a location and sublocation (`''` for none), in standard units,
  **never below 0** (amended 2026-12-19: below 0 where the business allows it).
- **`StockMovement`** is the append-only log: when, the type (Receipt, SupplierReturn, Release, StoresReturn, Wastage,
  Adjustment, Count, Transfer, Opening), item, lot, quantity above 0, a From place (empty when stock came from outside)
  and a To place (empty when it left), the department on a Release or StoresReturn (ADR 0026), the form's type, id and
  number, the user, and remarks. Nothing changes or deletes a movement.
- **`StockPoster` (Infrastructure) is the only writer of levels and movements.** It runs in the saving use case's own
  transaction; locks the items' rows `FOR UPDATE` in id order, so two postings of one item wait for each other and two
  of different items don't; refuses a posting that would take a level below 0, naming the item, lot and place; remembers
  new sublocations; and publishes the change (ADR 0005).
- **Default places**: each user has a default location, each item a default location and sublocation, and a form's
  lines start from them.

## Consequences

- Every stock view reads levels, not a sum over the log. `StockPosterTests` check that the movements always add up to the
  levels, and that two postings at once both count.
- A wrong posting is corrected by a later form, never by editing a movement.

## Rejected

- **Balances summed on read**, as TinapayanBMS has them. Every lot proposal and stock view would sum the log, by lot and
  place.
- **TinapayanHub's negative-stock warning** that lets a posting through when the user agrees. Lots have to stay exact;
  what's really on the shelf is corrected by a count (ADR 0024). **Reversed 2026-12-19, below.**
- **One lock for all stock**, as TinapayanBMS's advisory lock is. Two releases of different items would wait for each
  other.

## Amended 2026-12-17: a change of standard unit rescales an item's levels and movements

ADR 0044: as an item's standard unit changes, `StockPoster.RescaleAsync` multiplies its levels and its movements by how
many of the new unit one of the old is, every figure checked first to convert exactly, so the levels still add up to the
movements. It's the only change to a movement, and it changes its figure, never what moved.

## Amended 2026-12-19: the business can allow a posting below 0

The owner: "Let's refactor TinapayanMMS to allow negative stocks. Sometimes a user posted a release before posting a
receive transaction. Inflow allows a stock to be negative and it has a setting for this to be disabled by default." This
reverses what's rejected above, inFlow's way: the warning TinapayanHub gives, under a setting, off as a new business starts.

- **`StoresSettings.AllowsNegativeStock`** (Settings → Stock and Purchasing) says whether a posting may take a level
  below 0. **Off as a new business starts**, and off for every business the migration finds, so nothing changes until an
  administrator turns it on.
- **`StockPoster` reads it in the posting's own transaction**, so a Settings save can't land between the check and the
  write. Off, it refuses a posting below 0 as before, in the same words (`StockRules.ShortText`). On, the level goes
  below 0 and the movement is written as any other: **a movement's own figure stays above 0**, its direction its From and
  To places', and the levels still add up to the log.
- **The table no longer checks it.** `CK_StockLevels_Quantity` (`quantity >= 0`) is dropped: a static constraint can't
  follow a setting an administrator changes at any time. The floor is `StockPoster`'s alone, which this record already
  makes the only writer of a level.
- **A lot at 0 is still something to pick** where negative stock is allowed: `IStockReads`' lot lists give every level
  row, 0 included, so a release can take the lot whose receipt isn't typed in yet. Where it's off, only a place with
  something at it. Either way **a level that isn't 0 always shows**, so stock that's gone negative is never out of sight,
  and a location holding a negative level stays in use.
- **A place at 0 is offered to pick, never brought in by the barrowload.** A level row stays once its place is emptied,
  so anything that adds a line per lot, or counts the items that have stock, asks `LotAtPlace.HoldsStock` first: Add by
  Location on a transfer and on a count sheet, the count sheet's items, and the Stock export. Without that a year of
  emptied places would land on one form.
- **Nothing is proposed from a place with nothing at it.** `ReleaseRules.ProposeLots` still proposes only real stock, so
  a release below 0 is always a lot the warehouse picked by hand.
- **The app warns, it doesn't refuse.** A form whose lines take a lot below 0 puts `StockRules.BelowZeroWarning` before
  its own question, naming each lot, place, what's on hand and what's left after, and posts it once that's confirmed:
  the Release panel, the stock adjustment and wastage forms, the transfer form, the count sheet's Complete and a purchase
  order's Return tab. As with the rights (ADR 0004), the warning is the screens' courtesy and the check is the server's:
  the figures a screen warns from are as it last read them, and where the business doesn't allow it there's no warning,
  because the server refuses it. **A screen carrying the setting reloads on `ChangeArea.StoresSettings`**, so one left
  open while an administrator turns it on doesn't go on posting unwarned.
- **A count sheet can go below 0 too**, though nothing on it is typed as a negative: it takes out the difference from
  what was expected as its line was added (ADR 0064), so a place emptied while the count was going on leaves its Complete taking
  out more than is there. Its warning names what's on hand now, which is the sign the sheet's figures are stale.

### Consequences of the amendment

- A release typed before its receipt posts, and the receipt typed in after takes the level back up. Nothing has to be
  posted in order.
- A level below 0 means a receipt is missing, not that stock is wrong: it's put right by typing the receipt, or by a
  count (ADR 0024).
- Turning the setting off again leaves the levels already below 0 as they are, and refuses the next posting that would
  go below theirs.
- `Down` on the migration re-adds the check constraint, so it fails while any level is below 0. The data has to be put
  right before the migration is undone.

### Rejected in the amendment

- **A release naming a lot that isn't in MMS at all**, which would cover an item whose delivery was never typed in. Lots
  would be created outside receiving, which ADR 0023 reserves to it. A release takes a lot the item already has, at 0 or
  below; for a lot MMS has never seen, the receipt is typed in first.
- **Posting below 0 with no warning.** Nothing would flag a quantity typed as 1,000 for 100, and a level below 0 is
  worth a second look even where the business expects it.
- **A right of its own to post below 0.** The business is small; Settings is the administrators' already.

## Amended 2026-12-19 by ADR 0049: a level is an item's at a place

Lots are gone (ADR 0049). A level and a movement are per item, location and sublocation, with no lot; StockPoster locks
and posts per place, and is still the only writer.
