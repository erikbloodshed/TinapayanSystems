# 0047. Stocked and non-stocked items

**Status:** Accepted, 2026-12-19, the owner: "in inflow, there are two types of materials being receive or accounted:
Non-stocked and Stocked inventory items. I want you to implement it here. Items will have a field for Inventory type
(stocked and non-stocked) in addition to its category." Asked what a non-stocked item does: received on its purchase
order with no stock; on requisitions and releases too, a release posting no stock; and its type changes at any time.
Amends ADR 0021's items, ADR 0022's stock and ADR 0045's receiving; ADR 0024's forms are otherwise untouched.

## Context

Every item MMS knew was a warehouse material: what came in on a purchase order became a lot at a place, and what a
department took went out of one. The business also purchases what it never puts on a shelf to count: LPG, cleaning supplies,
office paper. inFlow keeps these as non-stocked products, purchased and sold for the record with no quantity kept. Typed into
MMS as ordinary items they made lots nobody counted, ran low on Reorder Stock, and stood on every count sheet.

A received line and a release line both named a lot (`lot_id` not null): there was no way for either to say it took none.

## Decision

- **`Item.InventoryType`**, Stocked or NonStocked, stored by name (`inventory_type`, 20 characters), every item that was
  there before stocked (`NonStockedItems`). It sits beside the category on the Items screen and in the Items file, as
  the column `Inventory Type` ("Stocked" or "Non-stocked", case and spaces aside; empty is stocked). A window from before
  it sends none, which leaves it as saved.
- **A non-stocked item comes in on its purchase order with no stock.** Its Receive tab row counts against the order
  line, takes its price and sets the item's last supplier as any row does, but has no lot, expiry or sublocation
  (`received_lines.lot_id` null, checked by `CK_ReceivedLines_NoStock`) and posts no movement. The tab greys those
  cells and says "Non-stocked". Nothing of it can go back on the Return tab: there's no stock of it to take.
- **It's requisitioned and released for the record.** The Release panel proposes all of a non-stocked line, with no lot,
  from the requisition's issue-from location; the release line keeps no lot (`release_lines.lot_id` null,
  `CK_ReleaseLines_NoStock`) and posts no movement. Nothing of it comes back on a return to stores or on TinapayanBMS's
  production returns, which list only lots.
- **No new lot of it opens anywhere else**: an adjustment's new-lot line and the opening stock file refuse it, naming it.
  Reorder Stock and the Low Stock report leave it out. The Items list says "Non-stocked" in its Stock column.
- **Its type changes at any time.** A Receive tab row saved before keeps what it was saved as, stock or none
  (`PurchaseOrderReceivingRules.BringsStock`), so a later save of the tab never moves stock for a change made on Items;
  a new row, or one given another item, takes the item's type now. Stock a once-stocked item still holds stays where it
  is, shown in the Items list, and can be counted, transferred, wasted or adjusted down until it's gone.

## Consequences

- What the business purchases for use is ordered, received and handed out with the same forms, its spending on the orders, its
  shelves left to what's counted.
- The movement log and every report built on it know nothing of non-stocked items: Consumption doesn't count what a
  release of one gave a department. The purchase order reports do.
- The app and MMS Server must be the same version: the item's, the received line's and the release's records change on
  the wire.
- The `Down` migration makes `lot_id` required again, so it fails once a line with none is saved.

## Rejected

- **Refusing a non-stocked item on requisitions and releases.** The owner wants what departments take of it on the
  record, as their slips say.
- **Allowing the type to change only at 0 on hand.** The owner chose any time; keeping each saved row as it was makes
  that safe for what's already in stock.
- **A non-stocked lot with no place.** It would be stock in all but name, and every stock form would have to pass over it.

## Amended 2026-12-19 by ADR 0049: a non-stocked line is marked, not lot-less

With lots gone (ADR 0049), a received line and a release line say whether they brought or took stock with `BringsStock`,
where having no lot used to say so.
