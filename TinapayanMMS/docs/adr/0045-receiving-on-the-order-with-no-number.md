# 0045. Receiving and returns are lines on the purchase order, settled by Save, with no number of their own

**Status:** Accepted, 2026-12-18, the owner: "Inflow does not generate or use a separate number for Receiving Report, it
always refer to the Purchase Order number. Inflow has a simplified version of receiving which I observed such as deleting
a line in the Receive datagrid and saving it automatically reverses the number of items added to stock and the inverse is
also true for this." The owner's answers, each asked: Save alone brings goods in, so the per-row Receive goes; the Return
tab changes the same way; rejection is dropped; Print gives a slip per delivery date; Reopen only reopens, leaving what
came; the supplier's DR is a column on the row. Supersedes ADR 0024's "a posted form never changes" and its
`XX-YYYY-####` numbering for an order's receiving and returns, and its 2026-12-15 amendment "reopening a purchase order
voids its RRs and RTVs"; supersedes ADR 0027's Receive and Return tabs as drafts posted into numbered RRs and RTVs. ADR
0022 is untouched: `StockPoster` is still the only writer of levels and movements, and a movement is still never edited.

## Context

A purchase order's Receive tab was a draft receipt: Auto Fill, then Receive posted it as an RR numbered from `form_series`,
the tab starting empty again, and an order delivered three times carried three RRs. The Return tab was the same with RTVs.
Two numbers were minted per delivery — the order's and the receipt's — and a quantity typed wrong could only be put right
by a second form against it: a return, an adjustment, or Reopen, which voided every RR on the order at once and refused
when any of the goods had moved since.

The business reads its purchasing from inFlow, where a receipt is not a document: the order holds what came, the quantity
received is edited in place, and stock follows what the order says. Nothing in the warehouse needs a second number —
the supplier's own DR identifies the delivery, and every movement already names the order it came on. MMS is installed but
has received nothing yet (no orders, receipts, returns or movements in the business's database), so there is no history to
carry across.

## Decision

- **An order's receiving and returns are lines on the order**, `received_lines` and `returned_lines` (`ReceivedLine`,
  `ReturnedLine`), not forms. `Receipt`, `ReceiptLine`, `SupplierReturn` and `SupplierReturnLine`, their repositories,
  statuses, drafts and voiding are gone, and so are the `RR` and `RTV` series: `FormNumbers` keeps PO, MRS, MIS, RTS, WR,
  ADJ, CS and ST.
- **Each tab is one table of what happened**, typed as the Purchase tab's lines are (ADR 0027's rows, Insert Line, Remove
  Line, dragging). A received line is the order line it brings in, the quantity and unit, its lot, expiry, place,
  temperature, the day it came and the supplier's DR; a returned line is the lot it takes back, the place, quantity, day
  and reason. The columns Settings leaves out are still left out (Lot, Expiry, Sublocation, °C).
- **Save settles stock.** In the order's own transaction, under its row's lock, what the tabs now say is compared with
  what they said when last saved, line by line:
  - a line added, or its quantity raised, brings that much in (`Receipt`) or sends that much back (`SupplierReturn`);
  - a line removed, or its quantity lowered, reverses that much;
  - a line whose item, lot, expiry or place changed is reversed where it was and posted where it now is.
  Every posting names the order (`PO`, the order's id, `PO-2026-0001`), and the movements say what the change was. There
  is no Receive button, no Return button and no posting step: the tab is what the order says came, and stock agrees with
  it after every Save.
- **Movements are still append-only** (ADR 0022). A correction is new movements that reverse the old ones, never an
  edited movement, so the stock card reads as what happened: 60 kg in on the 18th, 10 kg back out on the 19th when the
  line was lowered.
- **Stock that has gone can't be taken back.** A Save that would put a level below 0 is refused whole, naming the item,
  lot and place, as `StockPoster` refuses any posting (ADR 0022): what was received and then released, returned,
  transferred or wasted stays received until those forms are undone themselves.
- **A line is kept only when it's complete**, as an order line is: Save refuses "Line 2: pick the item" rather than keep
  half a row. There is no draft of what came, and nothing waits on a tab between saves.
- **Rejection is gone.** A delivery turned away is not typed: nothing came, and the order still says it's to come.
  `is_rejected` and `reject_reason` go with the old tables.
- **The supplier's DR is a column on the received line**, each row taking the row above's as the date does, so an order
  delivered three times carries three DRs. The tab's footer box goes.
- **Print gives a slip per delivery date**: the order's received lines of one day, headed with the order's number, the
  day, the supplier and that day's DR. The Return tab prints the same way by the day goods went back. A date in the
  tab's Received column prints its own day's slip.
- **Reopen only reopens.** A completed order goes back to open so more can come; what came stays received and in stock.
  Undoing a delivery is deleting its rows and saving.
- **Quick Find and the Stock Card open the order.** A movement names `PO-2026-0001`, and following it opens that order on
  the tab the movement came from.
- **Auto Fill and Receive Everything stay as fillers**: Auto Fill puts in a row for each line still to come, and Receive
  Everything fills them all and saves, completing the order.
- The rights are unchanged: seeing the tabs needs Purchase Orders' View, changing them Receiving's Edit, and completing
  the order Purchase Orders' Edit.

## Consequences

- One number for a purchase from order to delivery to return, which is what the business says when it asks "what came on
  PO-2026-0001?".
- A quantity typed wrong is fixed where it was typed, in seconds, instead of by a second form. The audit is the movement
  log, which still holds every change with who made it and when; what it loses is a document number per delivery, which
  the supplier's DR replaces.
- Receiving is one transaction with the order's own save: a user who edits lines, receives and returns in one sitting
  presses Save once.
- `StockPoster`'s refusal is now what stops a careless edit, so its message is read by users far more often than before:
  it names the item, lot and place, and the tab keeps what was typed.
- Nothing migrates: the business's database holds no receipts, returns or movements, and the new tables start empty.

## Rejected

- **Keeping the RR number and editing the posted RR.** Two numbers for one delivery was the complaint; a number kept
  only to be edited is worse than none, since it names a document that no longer says what it said.
- **A reversing form made for each edit**, an RR-C or an adjustment per correction. It keeps "a posted form never
  changes" and the audit is the same, but the warehouse would raise a form to fix a typo, which is what the owner asked
  to be rid of.
- **Settling stock on each cell, as it's typed.** It reads as inFlow's grid, but a half-typed row would post, and every
  keystroke would take the order's lock.
- **Keeping rejection as a tick.** Offered and turned down: nothing came, so nothing is typed.

## Amended 2026-12-19 by ADR 0049: no lot on a received or returned line

A received line brings its goods into its place with no lot number or expiry. A row of the Return tab takes back what
came on a received line from a place the item is at: never more than came on the line and hasn't gone back, nor more than
the place has.

## Amended 2026-12-23: nothing is received on a day still to come

The owner: "make receiving refuse delivery dates in the future". A day mistyped ahead was the item's latest delivery until it came, so
it said the supplier's last price over whatever was delivered or imported meanwhile (ADR 0053). Save refuses a row dated after today,
by the server's clock and not the PC's, naming the row and both days. A row already saved on such a day, while the server's clock was ahead,
passes until it's given another day or another of the order's lines: refusing it would hold every other row of the order. A new row
starts on the day of the row above it, or today where that one's is past tomorrow: the server's day can be the one after the PC's, and
a row starting on the PC's would be saved a day early with nothing said. A PC whose clock is a day ahead is refused its own today, by
Receive Everything too: the refusal names both days, and it's the clock that's put right.
