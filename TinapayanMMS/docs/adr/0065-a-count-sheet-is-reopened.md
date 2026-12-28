# 0065. A completed count sheet is reopened, and posts only what changed

**Status:** Accepted, 2026-12-28, the owner: "I'm not a fan on using a tile inside a form. Refactor the Count Sheets Form. Additionally, similar
to Purchase Order and Material Request, make the Count Sheets form reopenable." Amends ADR 0064, and ADR 0024's "a posted form never
changes" for a count sheet.

## Context

Complete was the end of a count sheet: a count typed wrong was put right by an adjustment or a second count. A material transfer and a
return are reopened (ADR 0050), and the next Transfer or Return moves only what changed; so is a purchase order.

## Decision

- **Complete locks a sheet; Reopen unlocks it** (it asks first; Stock Control's Edit right) and moves no stock. A cancelled sheet is reopened
  too, as a cancelled purchase order is (ADR 0041).
- **The next Complete posts only what changed**: at each place, what the lines say less what the sheet has posted there. A line taken
  off, or its count rubbed out, puts its stock back.
- **What a sheet has posted is read from its movements** (`ICountSheetRepository.PostedAsync`), not kept on its lines. They're written once
  and never changed but by a unit's conversion, which converts the sheet's lines too (ADR 0044) and makes a form open on it reload, and a save writes a sheet's lines anew.
- **A line added to a reopened sheet expects what's on hand but for what the sheet posted itself.** 30 expected and 28 counted took 2 out. If
  the line is taken off and added again, 28 is on hand: with 28 expected and 28 counted, Complete would put the 2 back. It expects 30, as it did.
- **Cancel Count on a reopened sheet puts back all it posted.** A cancelled sheet with stock still moved would be neither.
- **Posted is when it last posted**, and stays while the sheet is open again. Its Date Completed stays as typed, to be changed or left.
- **The form has no tiles.** Its number, status, when it was started and posted, and by whom are on the right of its header, as a
  purchase order's are, and its remarks are under its lines, as a material transfer's.

## Consequences

- A wrong count is corrected on its own sheet. The Stock Card shows each posting on its day, a correction marked as one.
- A correction can be refused: what it takes out must still be there, unless the shop allows negative stock (ADR 0022).
- Wastage, adjustments and stock transfers still never change once posted. Material transfers, returns, wastage, adjustments, stock transfers
  and items still have tiles.

## Rejected

- **Reopen putting back what was posted**, for Complete to post it all again: stock would be wrong for as long as the sheet is open, and
  could be refused for what was used since.
- **A posted quantity on each line**, as a transfer's `Settled…` columns: a line taken off would have to be kept, hidden, until the next Complete.
