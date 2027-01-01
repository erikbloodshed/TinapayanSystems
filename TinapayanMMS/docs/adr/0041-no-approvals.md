# 0041. Nothing waits for an approval: a purchase order is open once it's saved

**Status:** Accepted, 2026-12-15, the owner: "Simplify the process of receiving Raw Materials through purchase order. remove
the approval, it is not recommended here. the same should be done with the requisition. for context, the requisition is being
receive through a physical form and only entered to this app upon released", with inFlow's user manual as the reference. The
owner's answers, each asked: an order open once saved; a requisition one form, released at once; TinapayanBMS's requisitions
refused; wastage and adjustments without approval too. Supersedes ADR 0024's approvals, and ADR 0027's Submit, Approve and
Place. Done for purchase orders, and for requisitions, TinapayanBMS's, wastage, adjustments and count sheets (amended below,
superseding ADR 0038's filing).

## Context

ADR 0024 had every form that moves stock wait for someone other than its raiser to approve it, as TinapayanBMS's paper
procedure has it. A purchase order went Draft → Submitted → Approved → Placed before anything could come against it, and a
price confirmed above the one approved went back. In the business one person raises the orders and receives the goods, and the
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
  price or VAT. A save that changes only the remarks leaves the catalog to the orders since. (Since 2026-12-22 an item
  given free or with no price joins the catalog too, without a price; one that's there keeps its price. An item added to a
  completed order joins it as well, and no price there changes.)
- **A Receive-tab line goes with its order line**: taken away, or changed to another item, the line waiting on the Receive
  tab goes too.
- **The order and its tabs save together.** Save keeps the order first, then what's typed on its Receive and Return tabs over
  it; Receive and Return wait while the order itself has unsaved changes, so goods come against the order as it's saved.
- **An order from before, still a draft or waiting for approval, reads as open** (`PurchaseOrderRules.Now`), on the screens,
  in Reorder Stock and in Purchase Order Status, and is stored so at its next save; **a declined one reads as cancelled**: it
  was never sent. A draft never numbered takes nothing until it's saved, which numbers it. No migration changes the data:
  the business's one such order was waiting for approval.
- **An app from before still saves**: its Submit (`/purchase-orders/submit`) saves the order, open. Its Approve and Place
  find nothing: every PC is updated with the server.
- The folders are Open, Completed and Cancelled. A numbered order is still an administrator's to delete while nothing has
  come against it (ADR 0027).

## Consequences

- An order is a single step from typed to receivable, as inFlow's is. A mistaken order is cancelled, with why, or an
  administrator deletes it.
- Nobody checks a price before the goods come. The printed order keeps its "Approved by" signature line, for a paper
  approval where the business wants one.
- The Approve right goes with the last form that used it (amended below).

## Amendment, 2026-12-15: a requisition is typed in from its slip and released at once

The owner: "the requisition is being receive through a physical form and only entered to this app upon released", and,
asked, "One form, released at once" and, of TinapayanBMS's requisitions, "Stop taking them".

- **A requisition is the department's paper slip, typed in as it's released.** Its form holds the department, the slip's
  number (`SlipNumber`, new), the day, where it's issued from and its lines. Save keeps it a draft, unnumbered, to release
  later; it needs nobody else. `NeededOn` is kept, set to the slip's date or today, whichever is later, and the release is
  dated today to start with: a slip typed in late never lets out a lot that has expired since.
- **Release saves it, then posts every line in full** (`ReleaseEditor`): the lots are proposed earliest expiry first as
  before, the release (MIS) numbers the requisition (MRS) as it posts, and the requisition is Released. A line picked short
  is refused, saying to pick the rest or change the line to what's given: nothing is left waiting.
- **Submit, Approve and Reject are gone**, with their endpoints, `RequisitionApproval`, the approver's stamps and each line's
  approved quantities (`approved_by_user_id`, `approved_at`, `approved_quantity`, `approved_standard_quantity`, by migration
  `RequisitionsReleasedInOneGo`). The approvals counter no longer counts requisitions.
- **One from before reads by `RequisitionRules.Now`**: Submitted, Approved or Rejected as a draft, to release or cancel (with
  why; a numbered one isn't deleted), kept with its reason. One partly released is released for the rest, or closed short.
  Only those count as promised in Reorder Stock and TinapayanBMS's stock. No migration changes the data: the business has none.
  An approver's cut isn't carried over, so one partly released before releases up to what was asked.
- **An app from before still saves**: its Submit (`/requisitions/submit`) saves the requisition, a draft.
- **TinapayanBMS's new requisitions are refused** (`ProductionDesk.FileAsync`, 422, saying production's slip is typed in at
  the warehouse); one it filed before is still told, cancelled and sent back against, as ADR 0038 has it.
- The folders are To Release, Released and Cancelled; the list shows the slip's number.

## Amendment, 2026-12-15: wastage, adjustments and count sheets are posted by whoever may change Stock Control

The owner, asked whether wastage and adjustments keep their approval: "Remove theirs too".

- **Post saves a wastage report or adjustment, numbers it and posts it at once** (`IStockAdjustmentEditor.PostAsync`), with
  Stock Control's Edit right; Save keeps a draft, unnumbered, and Delete takes one never posted. Submit, Approve and Decline
  are gone with their endpoints and `StockAdjustmentStep`; `/stock-adjustments/submit` saves a draft for an app from
  before. One submitted before is a draft, posted or changed as one; one declined before stays declined, listed under
  Posted with its step, Declined, on it. The folders are Drafts and Posted.
- **A count sheet is completed with Stock Control's Edit right.**
- **The Approve right is gone**, with nothing left to approve: `UserAccessRight.CanApprove` (`can_approve`, by migration
  `RemoveApprovals`), `AreaRight.CanApprove`, `AccessRules.CanApprove`/`EnsureCanApprove`/`HasApproval`, `ApprovalRules`,
  Settings → Users' Approve column, and the title bar's count of what waits (`IApprovalQueries`, `/api/v1/approvals`,
  `ApprovalsWaiting`, `ApprovalsState`, `ApprovalsBadge`). An Approve isn't turned into Edit: the business's database had no
  Approve right ticked, and no wastage, adjustment or count sheet.

## Rejected

- **A draft, then Place**: one more step for a check nobody makes; inFlow has none.
- **Keeping approval for prices above the catalog's**: the owner turned approval down for purchasing as a whole.
- **Keeping the requisition, dropping only its approval** (saved, numbered, released in part over days): the slip is already
  the request, and the warehouse enters it only when the goods go.

## Amended 2026-12-16: the rate is the order's taxing scheme's

ADR 0042: where this record says a save takes Settings → Stock and Purchasing' VAT rate, it takes the rate of the order's
taxing scheme, under the same rule: while its lines can change, then kept. A line's VAT is gone with the lines' VAT column.

## Amended 2026-12-16: an order goods have come against is still edited

ADR 0043: where this record says an order's lines, supplier and dates change until a receipt is posted, then only its
prices and header while it's open, an order is now edited at every step but cancelled, a line goods came against keeping
its item and unit and ordering no less than came.

## Amended 2026-12-20: a cancelled order is reopened

The owner: "Inflow can reopen cancelled purchase order. I need that feature in TinapayanMMS." Where this record has a
mistaken order cancelled, with why, cancelling no longer ends it: **Reopen**, which reopened a completed order (ADR 0045),
reopens a cancelled one too, a declined one from before among them (it reads as cancelled). It's open again, as it was
before it was cancelled, under its own number, and why it was cancelled goes: nothing came against it, or it couldn't have
been cancelled. It's edited and received against again, as any open order is. Reopen takes the order's own Edit right, as
Cancel Order does (`PurchaseOrderRules.CanReopen`).
