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
  **never below 0**.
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
  what's really on the shelf is corrected by a count (ADR 0024).
- **One lock for all stock**, as TinapayanBMS's advisory lock is. Two releases of different items would wait for each
  other.

## Amended 2026-12-17: a change of standard unit rescales an item's levels and movements

ADR 0044: as an item's standard unit changes, `StockPoster.RescaleAsync` multiplies its levels and its movements by how
many of the new unit one of the old is, every figure checked first to convert exactly, so the levels still add up to the
movements. It's the only change to a movement, and it changes its figure, never what moved.
