# 0050. Material transfers and one Returns view: drafts settled by Transfer and Return, locked until Reopen

**Status:** Accepted, 2026-12-20, the owner: "Honestly, requisition is not that right term but Material Transfer… I want
issuance of raw materials or packaging be as simple as receiving it. Returning raw materials to storage should be as
simple also." When asked, they settled the rest:
- "Save does not move stock but only a transfer button should do it… Save does save the form into draft."
- "Make the Material Transfer have an autonumbering similar to purchase order."
- "Separate the return tab from both Purchase and Materials request into its own view. Return view has a function which
  can return stocks to supplier or to the storage."
- "Material Transfer and Returns is lock for editing until reopen similar to purchase order."
- There are no old requisitions, releases or returns to keep, and TinapayanBMS's requisition link is retired.

This record supersedes:
- ADR 0045's Return tab: an order's returns are a return to its supplier now.
- The requisition, release and return-to-stores parts of ADRs 0024 and 0041.
- ADR 0038's requisition and return calls.

## Context

Issuing to a department was a requisition (MRS), typed from the department's paper slip. Release then opened a panel
proposing places, and posting it made a release (MIS). A requisition could be released in parts, closed short or
cancelled. What came back from a department was a separate form, the return to stores (RTS), posted at once. What went
back to a supplier was a row on its purchase order's Return tab, settled by the order's Save (ADR 0045).

The owner found this more than the business needs. MMS keeps the raw and packaging materials that become products; it sells
nothing. Handing materials over should be as simple as receiving them: one form a slip, its lines typed straight into a
table. A return is one thing whether it goes to the supplier or back to the shelf, so it should be one form.

## Decision

- **A Material Transfer (MT-2026-0001) is a department's slip.**
  - The header: the department, the slip's number, the date, the location its lines start at, who received them, and
    remarks.
  - The lines: the item, the quantity in one of its units (the issuing unit to start with), the place it's taken from,
    and the day.
  - It is numbered on its first Save, by its date's year.
- **A Return (RTN-2026-0001) goes to a supplier or to storage.**
  - It names one supplier, and each line takes back a received line of that supplier's purchase orders, out of stock
    (`SupplierReturn`).
  - Or it names one department, and each line brings back a line of that department's transfers into stock
    (`StoresReturn`, with the department).
  - A line counts in the item's standard unit, from or to a place, with a day and a reason. One series numbers both
    directions.
- **Save keeps a draft and moves no stock.**
  - **Transfer** or **Return** saves it, posts each line, and locks the form (status Transferred or Returned).
  - **Reopen** (asks first, with the area's Edit right) unlocks it and moves nothing.
  - The next Transfer or Return moves only the difference between each line and what it last moved:
    - a line lowered or taken off puts stock back;
    - a line raised takes more;
    - a line moved to another place moves its stock there.
  - A line taken off a reopened form is kept, flagged, until that settle undoes it.
  - **Delete** is only for a draft that never moved stock.
- **Each line keeps two snapshots**, what's typed and what was last settled. They are written once, in
  `SettledLines`, for both editors.
  - The form's row is locked first (`SELECT … FOR UPDATE`), then the saved-version check runs.
  - A return also locks the purchase orders or transfers its lines come from, in id order, and reads what's left of them
    again under the lock. Two returns at once can't both take the rest of a line.
  - A return to supplier recounts the order lines' `ReturnedStandardQuantity`, which the Purchase Order Status report
    still shows.
- **What a line takes back can't be undone under it.** Each refusal names the RTN:
  - a received row on an order can't be lowered or taken off below what has gone back of it;
  - a transfer's line can't be lowered below what has come back of it.

  Once something has gone back to it, an order keeps its supplier and a transfer its department. A return's direction
  and party are fixed once it has moved stock.
- **The rights**: Material Transfers replaces Requisitions and Releases, and Returns covers both directions. A return
  to supplier used to need Receiving's Edit.
  - Stored rights are names, so the area's value converter (`AccessAreaConverter`) reads "Requisitions" and "Releases"
    as Material Transfers.
  - `AccessRules` takes a user's rows for one area together.
  - No migration touches the rights.
- **Live changes**: `ChangeArea.MaterialTransfers` is sent. `Requisitions` and `Releases` stay in the enum for
  /api/v1, never sent.
- **TinapayanBMS keeps `/status` and `/stock`.** Nothing is promised before it's transferred, so Promised is 0, and
  Reorder Stock counts nothing promised either. Its requisition and return calls answer 404, and a key's user needs no
  right. BMS's code is left as it is; the owner will change it.
- **The old tables go**, by generated migrations (`MaterialTransfersAndReturns`, `RetireReturnedLines`,
  `RetireRequisitionsAndReleases`): requisitions, releases, returns to stores, and the order's returned lines. Nothing
  is carried over.

## Consequences

- Handing materials over is a slip typed in and Transfer, as receiving is a row typed in and Save. A correction is
  Reopen, change it, and Transfer again, with the stock following the difference.
- One Returns view lists everything that went back, both ways, and the Purchase Orders view has no Return tab.
- A draft transfer reserves nothing: two drafts can name the same stock, and the second Transfer is refused if the place
  runs short (unless the business allows negative stock).
- There is no approval and no partial release; a slip is what was handed over.
- TinapayanBMS's Promised figure is always 0, and its requisition calls fail until it's changed.

## Rejected

- **Issue and Return tabs on one transfer form.** The owner first chose this, then moved returns into a view of their
  own, so a supplier's return and a department's are one form.
- **Save posting straight away**, as an order's Receive tab does (ADR 0045). The owner wanted a draft that moves nothing
  until Transfer or Return.
- **Keeping the release step**, a panel that proposes places. Each line names its place, starting at the item's own
  shelf, which is what the panel proposed first.
- **Mapping the old rights by a data migration.** A converter keeps the stored names readable and needs no SQL written
  into a migration.
