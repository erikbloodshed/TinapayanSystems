# 0043. An order goods have come against is still edited, partly received or completed

**Status:** Accepted, 2026-12-16, the owner: "Add the ability to edit the Purchase Order of TinapayanMMS even if the order is
mark as complete or partial". The owner's answers, each asked: on a partly received order, add lines, change quantities,
take away or change a line nothing came against, and change its supplier, date and taxing scheme; a completed order the
same, back to Partly received when more is to come; a price changed after goods came reprices what came; the Purchase
Orders right's Edit, no reason asked; the supplier changed moves the receipts, lots and returns with it; an order isn't
completed by an edit; Reopen kept. After the install, the owner: "after reopening the Purchase Order on TinapayanMMS, i
couldn't edit the Item": what Reopen voided no longer holds a line. Amends ADR 0041's "its lines, supplier and dates change
until a receipt is posted", and ADR 0024's "a posted form never changes" for a receipt's and a return's supplier, a
receipt line's price, and a voided receipt line's order line.

## Context

ADR 0041 let an order's lines, supplier, date and taxing scheme change only until a receipt was posted against it, then
its prices and header while it was open, and nothing once it was completed: Reopen, which voids every receipt and return,
was the only way back in. In the business the order is the office's record of what was purchased, and it's corrected after the
goods come: the supplier's invoice has another price, an item was added on the truck, the wrong supplier was picked. A
completed order couldn't be corrected without undoing the stock that came, and Reopen refuses once any of it is used.

## Decision

- **An order is edited at every step but Cancelled** (`PurchaseOrderRules.CanEdit`): open, partly received or completed,
  with the Purchase Orders right's Edit, no reason asked. Its lines, supplier, date, taxing scheme, prices, discounts and
  header change as on an open order.
- **A line goods came against stays** (`PurchaseOrderRules.EnsureWhatCameKept`): a line a posted receipt names, rejected
  or not, keeps its item and unit, isn't taken away, and isn't lowered below what came; one more came against than it
  ordered (Receive takes it after a warning) saves as it is. A line nothing came against changes freely.
- **What Reopen voided holds no line**: a reopened order's lines change as on an order nothing came against, another item
  and Remove among them. A voided receipt's line lets go of an order line taken away or given another item
  (`IReceiptRepository.ReleaseOrderLinesAsync`), as its order line couldn't go while it was named; it keeps its item, what
  came and its lot, and still shows on the Receive tab, voided, under its own item, a voided return of it on the Return
  tab. Voided receipts still settle the order (its tax and units are kept) and move with its supplier.
- **Its date isn't moved after the first day goods came on it** (`PurchaseOrderRules.EnsureOrderedBeforeGoodsCame`): it
  would read as ordered after its goods came. A date left as it was saved passes.
- **A saved line keeps its unit's factor** once goods have come or the order is completed: a line still of the item and
  in the unit it was saved in keeps the factor it was saved at, whatever the item's units are now, so a correction
  doesn't move what's ordered or still to come under it. A line given another item or unit takes that item's factor, and
  an open order nothing has come against takes the item's units as they are.
- **A completed order goes back to open when an edit leaves more to come than before** (`PurchaseOrderRules.AfterEdit`):
  a line added or a quantity raised makes it Partly received, its reason for ending short let go of. One completed short
  whose edit leaves nothing short reads as completed in full. An open order is never completed by an edit: Complete
  Order still does it.
- **What came keeps up with the order.** A save that changes a line's price or discount gives each posted receipt line of
  it the line's price after discount, in its own unit, as the receipt would have been priced; a receipt line of a line
  whose price the save left keeps the price it came at. The stock movements, which have no cost, don't change. The supplier
  changed moves the order's receipts and returns (posted, voided and drafts) to the new one, each lot only this order's
  receipts brought in while it names the old supplier, and each item's last supplier while it's the old one and this
  order's receipt is the latest posted one to accept the item (a rejected line never sets it), so Reorder Stock turns to
  the right one (`IPurchaseOrderRepository.MoveToSupplierAsync`). Each receipt and return changed is stamped as changed
  now.
- **Changing what came takes Receiving's Edit right too**: another supplier or price for what came rewrites its receipts
  and returns, which is what posting them takes, as Reopen does. A save that leaves what came as it came takes only the
  order's own right, and one that would change it without Receiving's is refused whole, before anything is written.
- **The tax is kept once goods have come or the order is completed** unless another taxing scheme is picked, which takes
  that scheme's name and rate.
  Correcting a completed order's supplier leaves the scheme as it is. Until it's completed, goods come or not, another supplier
  puts it on theirs, or on No VAT with none (2026-12-23, the owner: "as long as the order is not yet complete switching supplier
  will switch the vat to the one set to the supplier"). One saved while its scheme charged nothing is put on VAT at the rate the
  scheme has since, when VAT is picked.
- **The supplier's catalog** followed the save of an open order, and not of a completed one; since ADR 0053 it follows what came.
- **Reopen stays** for undoing what came.

## Consequences

- An order is corrected in place at any step, and its receipts carry the price paid, without undoing stock.
- A posted receipt or return is no longer fixed: its supplier and a receipt line's price follow its order. Its lines,
  lots, quantities and places still never change. A voided receipt's line may name no order line: the one it named went,
  or took another item, after Reopen.
- A lot another order's receipt brought in too keeps the supplier it was first received from, while this order's
  returns of it move with the order: a return goes back to the supplier its order is with. A lot shared by two suppliers'
  deliveries already names only the first.

## Rejected

- **Prices and remarks only on a completed order**: the owner wanted the whole order corrected.
- **A received line's cost left as it came**: the invoice's price is the cost, and nothing else records it.
- **Asking why, or an administrator only**: the owner chose the Edit right, as for an open order. Receiving's is asked
  only of the part that changes receipts, as Reopen asks it.
- **The supplier kept once goods came**: the owner chose to correct a wrong supplier, receipts and lots with it.

## Amended 2026-12-17: a line in an item's old standard unit keeps its factor on an open order too

ADR 0044: once an item's standard unit has changed, a line in its old one, a unit the item no longer has, keeps the factor
it was converted to on an open order nothing has come against, as a settled order's line does, rather than being refused
at the order's next save. The order went to the supplier in that unit, at a price per it.
