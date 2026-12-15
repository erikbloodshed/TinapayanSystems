# 0024. Numbered forms, and approval by someone other than the raiser

**Status:** Accepted, 2026-12-08. Numbering as TinapayanSMS's and TinapayanBMS's (`FormSeries`); approvals as
TinapayanBMS's procedure has them, with accounts (ADR 0004). Approvals superseded by ADR 0041, 2026-12-15: nothing waits for
an approval, and the Approve right is gone.

## Context

Every movement of stock in the warehouse comes from a form someone can be asked about: which delivery, which release.
The shop's forms run XX-YYYY-#### without gaps, a draft taking no number. Some steps need a second person: a purchase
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

## Rejected

- **Editing a posted form.** Its movements would no longer match it.
- **Numbers the user types**, as TinapayanHub allows. Gaps and duplicates are the first questions an audit asks.
