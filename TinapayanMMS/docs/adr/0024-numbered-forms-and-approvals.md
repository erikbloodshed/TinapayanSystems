# 0024. Numbered forms, and approval by someone other than the raiser

**Status:** Accepted, 2026-12-08. Numbering as TinapayanSMS's and TinapayanBMS's (`FormSeries`); approvals as
TinapayanBMS's procedure has them, with accounts (ADR 0004). Approvals superseded by ADR 0041, 2026-12-15: nothing waits for
an approval, and the Approve right is gone. Superseded for a purchase order's receiving and returns by ADR 0045,
2026-12-18: they are lines on the order, settled by Save, with no number of their own, so the RR and RTV series, "a
posted form never changes" for them, and the 2026-12-15 amendment below are gone. What this record says still holds for
every other form.

## Context

Every movement of stock in the warehouse comes from a form someone can be asked about: which delivery, which release.
The business's forms run XX-YYYY-#### without gaps, a draft taking no number. Some steps need a second person: a purchase
order before it's placed, a requisition before it's released, an adjustment before it's posted.

## Decision

- **A form is numbered `XX-YYYY-####`** from `form_series` (series, year, next), taken under the row's lock inside the
  transaction that saves the form, so numbers run without gaps and two saves at once never share one. A draft takes no
  number. The series: PO, RR, RTV, MRS, MIS, RTS, WR, ADJ, CS, ST.
- **A posted form never changes.** A mistake is corrected by a later form that names it: a return to the supplier, an
  adjustment, a count.
- **Approval needs the area's Approve right and someone other than whoever raised the form**
  (`ApprovalRules.EnsureNotRaiser`), checked by the server:
  - purchase orders: Submitted → Approved or Declined → Placed; a line's price after discount confirmed above the
    approved one goes back for approval (ADR 0027), and the order's receipts and returns are made on its own tabs;
  - requisitions: Submitted → Approved, with an approved quantity at most what was asked, or Rejected with a reason;
  - adjustments: Submitted → Approved or Declined → Posted;
  - wastage: Recorded → Confirmed, which posts it;
  - count sheets: completed by someone with StockControl's Approve right.
- **A form whose rest won't come can be closed short**: a purchase order not delivered in full, a requisition not
  released in full.

## Consequences

- Every movement names its form, and every form who raised and who approved it.

## Amended 2026-12-15: reopening a purchase order voids its RRs and RTVs

The owner, asked what Reopen should do with what was already received: "Undo the receipts". A posted RR or RTV made on a
purchase order is voided when the order is reopened (ADR 0027), and by nothing else. It isn't edited or deleted: it keeps
its number and lines, takes the step Voided with who voided it and when, and new movements under its number, remarked
"Voided: PO-… reopened", reverse what it moved. Its returns are put back first, then its receipts taken out, so StockPoster
refuses the whole reopening when some of what came has been used or moved since (ADR 0022). Its slip prints VOIDED.
A lot two receipts share (the same item, lot number and expiry: ADR 0023) is one stock, so reversing one receipt takes from
what's left of the lot, whichever delivery it came on: the check is the lot's, not the delivery's. A voided RR still names
its order's lines, so they stay as they are after a reopening, as after a posted one; only prices and the header change.

## Rejected

- **Editing a posted form.** Its movements would no longer match it.
- **Numbers the user types**, as TinapayanHub allows. Gaps and duplicates are the first questions an audit asks.

## Amended 2026-12-16: a receipt's supplier and price follow its purchase order

ADR 0043: a posted receipt or return made on a purchase order takes the order's supplier when the order's is changed, and
a posted receipt line its order line's price after discount when that's changed. Its lines, lots, quantities and places,
and the stock it moved, still never change.

## Amended 2026-12-17: a change of standard unit re-expresses a posted form's figures

ADR 0044: as an item's standard unit changes, a posted form's figures kept in it (a line's factor and standard quantity,
an adjustment's change, a count) are multiplied into the new unit, and the form marked saved. What it says moved doesn't
change, and a line keeps the unit and quantity typed.
