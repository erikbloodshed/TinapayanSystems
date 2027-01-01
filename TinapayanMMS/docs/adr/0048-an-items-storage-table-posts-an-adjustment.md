# 0048. An item's Storage table posts an adjustment

**Status:** Accepted, 2026-12-19, the owner: "Always show a list or table of Items Location in TinapayanMMS with Location
and Stock Quantity column. Using Purchase Order LineGrid as reference i want the table to be initialize to 6 blank rows.
Each row can be edited to add the location and quantity of items." Asked what a saved change does: post an adjustment,
inFlow's way; which lots move: a lowered place's earliest expiry first, a raised one's in a new lot; and whether the
sublocation is its own column: yes. Amends ADR 0022 (stock changes only by a form) and ADR 0024 (numbered forms) in how
an adjustment can be made, not in what one is.

## Context

An item's Details tab showed how much was at each place, read only (2026-12-19). Changing it meant leaving the item for
Stock Control → Adjustments, picking the item again, then each lot. inFlow lets the quantity at each location be typed on
the product itself, and records the change as an adjustment. Stock still changes only through a numbered form that
StockPoster posts, never by writing a level.

## Decision

- **The Storage table is a LineGrid**, as a purchase order's lines are: a row a place (Location, Sublocation, Stock
  Quantity in the standard unit), read from stock, and six empty rows under them, the next opening once the row above
  has its location. Remove Line takes a place off, which is its quantity at 0; a quantity box left empty keeps what's
  there, so a number half retyped doesn't empty a place. It's always shown; it takes typing with
  Items' and Stock Control's Edit rights, for a stocked item, kept in the standard unit it was read in.
- **Save sends each place's change with the item** (`ItemSaveRequest.Storage`, a `StorageChange` a place: what the table
  showed on hand there and what's typed), and the item's save posts them in its own transaction, so both stand or
  neither does (`ItemStoragePosting`). Only the difference is posted, as a count sheet's is from its snapshot: what moved
  at the place since the table was read is left alone. Nothing is sent when nothing differs, so a save with no change to
  the table asks no Stock Control right.
- **One adjustment a save**, numbered ADJ-YYYY-#### and posted at once, remarks "Changed on the item's Storage table.".
  A place lowered gives up its lots earliest expiry first (undated last, then oldest), each what it has; what's left
  comes off the earliest, which StockPoster takes below 0 where the business allows it and refuses where it doesn't. A place
  raised takes a new lot named after the adjustment's number, its expiry the item's shelf life from today.
- **Refused**, each saying what to do, and nothing saved: a place on two rows; a row with a quantity and no location; a
  quantity below 0; a lot of an item that expires with no shelf life; lowering a place that has no lot; any change to a
  non-stocked item's (ADR 0047), the type changed in the same save included; a change of the standard unit in the same
  save.
- **Told to the other PCs once it's committed**: the adjustment is posted inside the item's save, which publishes it
  after its transaction, not the adjustment's own Post.
- **The table is read again with the Stock tab** until something is typed in it, each row kept where its place still is
  so a cell being typed into isn't taken away, and its undo steps take the fresh rows, so a delivery on another PC is no
  change to save. Once something is typed, undone or not, it isn't read again until the item is saved, reverted or
  opened again: what's typed, and what an undo or redo brings back, is posted against what it was typed over.

## Consequences

- Stock at a place is set where the item is looked at, and each change is still a numbered, posted form on the stock card,
  in Stock Control's Adjustments and in the reports.
- A raise always opens a new lot: the table can't add to a lot that's there, nor say which lot to take from. Stock
  Control → Adjustments still does both.
- `StockLotLine` carries its place's location and sublocation, and the app and MMS Server must be the same version: the
  item's save changes on the wire.

## Rejected

- **Writing the level itself.** It would break ADR 0022: stock moves only by a posted form.
- **Setting the place to what was typed, whatever it holds now.** A release posted while the table was open would be undone
  without anyone seeing it.
- **A row a lot, with its expiry.** Closer to stock as it's kept, but the owner asked for a place and its quantity; the
  Stock tab lists the lots.
- **A draft adjustment for someone to post.** Nothing waits for an approval (ADR 0041).

## Amended 2026-12-19 by ADR 0049: a change is posted to its place

With lots gone (ADR 0049), the adjustment the table posts raises or lowers each place itself: there's no earliest expiry
to take first and no new lot to open, so an item needs no shelf life for it.
