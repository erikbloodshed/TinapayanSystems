# 0041. Nothing waits for an approval: a purchase order is open once it's saved

**Status:** Accepted, 2026-12-15, the owner: "Simplify the process of receiving Raw Materials through purchase order. remove
the approval, it is not recommended here. the same should be done with the requisition. for context, the requisition is being
receive through a physical form and only entered to this app upon released", with inFlow's user manual as the reference. The
owner's answers, each asked: an order open once saved; a requisition one form, released at once; TinapayanBMS's requisitions
refused; wastage and adjustments without approval too. Supersedes ADR 0024's approvals, and ADR 0027's Submit, Approve and
Place. Done for purchase orders; requisitions, TinapayanBMS's requisitions, wastage, adjustments and count sheets follow, each
as an amendment here.

## Context

ADR 0024 had every form that moves stock wait for someone other than its raiser to approve it, as TinapayanBMS's paper
procedure has it. A purchase order went Draft → Submitted → Approved → Placed before anything could come against it, and a
price confirmed above the one approved went back. In the shop one person raises the orders and receives the goods, and the
approval was a second click by the same office. inFlow has no approval: an order is open once it's saved, and its Receive tab
takes goods straight away.

## Decision

- **A purchase order is numbered and open at its first save** (stored `Placed`, shown "Open"). Submit, Approve, Decline and
  Place are gone, with their endpoints, the approver's stamps (`ApprovedByUserId`, `ApprovedAt`) and each line's
  `ApprovedUnitPrice`. Make Purchase Orders makes open orders too.
- **Its lines, supplier and dates change until a receipt is posted against it**, all rejected or not: a posted receipt names
  its lines (ADR 0024). Then only its prices, discounts, expected day, place, supplier's reference and remarks change, while
  it's open; a save that changes anything else is refused, never let go of. Each save takes Settings → Stock and Purchasing'
  VAT rate while its lines can change, then the order keeps it; the list totals every order at the rate it was saved at.
- **The supplier's catalog takes a line's price before discount when a save types it**: a new line, or a new item, unit,
  price or VAT. A save that changes only the remarks leaves the catalog to the orders since.
- **A Receive-tab line goes with its order line**: taken away, or changed to another item, the line waiting on the Receive
  tab goes too.
- **The order and its tabs save together.** Save keeps the order first, then what's typed on its Receive and Return tabs over
  it; Receive and Return wait while the order itself has unsaved changes, so goods come against the order as it's saved.
- **An order from before, still a draft or waiting for approval, reads as open** (`PurchaseOrderRules.Now`), on the screens,
  in Reorder Stock and in Purchase Order Status, and is stored so at its next save; **a declined one reads as cancelled**: it
  was never sent. A draft never numbered takes nothing until it's saved, which numbers it. No migration changes the data:
  the shop's one such order was waiting for approval.
- **An app from before still saves**: its Submit (`/purchase-orders/submit`) saves the order, open. Its Approve and Place
  find nothing: every PC is updated with the server.
- The folders are Open, Completed and Cancelled. A numbered order is still an administrator's to delete while nothing has
  come against it (ADR 0027).

## Consequences

- An order is a single step from typed to receivable, as inFlow's is. A mistaken order is cancelled, with why, or an
  administrator deletes it.
- Nobody checks a price before the goods come. The printed order keeps its "Approved by" signature line, for a paper
  approval where the shop wants one.
- Purchase Orders' Approve right no longer does anything; the right itself goes when nothing uses it.

## Rejected

- **A draft, then Place**: one more step for a check nobody makes; inFlow has none.
- **Keeping approval for prices above the catalog's**: the owner turned approval down for purchasing as a whole.
