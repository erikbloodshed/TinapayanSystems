# 0064. A count sheet is one form, from its first line to its last count

**Status:** Accepted, 2026-12-28, the owner: "Count Sheets has two forms. Let's remove the first where I need to enter a list of Materials first.
I want the second form. The form should use a writeable LineGrid. Also, modify the second form to retain the Location field of the first form.
Adding a location shall populate the form with the material and the expected count." Amends ADR 0022 and 0060.

## Context

A sheet was open first: its items and places were listed, by Add by Item and Add by Location, with nothing to type in the table. Start Count
then took what was on hand for each (the snapshot), fixed the lines, and showed the other form, with Expected and Counted. Whoever counted a
shelf filled in two forms, and an item found missing from the list couldn't be added once the count had started.

## Decision

- **A new sheet is the counting form**: Item, Place, Expected, Counted (with Loose and Total, ADR 0060), Difference and Unit. It's in progress
  from its first save; Start Count and its step are gone, from the screen and the wire.
- **Its lines are typed as every other form's**, until it's completed: an item, one of its places, Insert Line, Remove Line. An item at a place
  is on one line: the pickers leave out what's on another, and the server refuses a second.
- **Location is in the header, with Add by Location**: a line for each item with stock there, with what's expected. It can be used for one
  location after another, and brings nothing that's on the sheet already. It isn't saved.
- **Expected is what's on hand as the line is added, and stays so** (`CountSheetLine.Snapshot`), with the unit the item is counted in. Stock can
  move while the shelf is counted, as before: the difference from that moment is what's posted. It's read from the server as the line is added,
  so it's never what this PC read earlier; with no answer, nothing is added. Removing a line and adding it again takes it anew, at a place with
  nothing left too.
- **The form sends what it shows as expected, and the server posts against that.** So what's posted is the difference that was on the screen.
  The server refuses a line whose item's units were changed since it was added, unless they're the saved line's own (ADR 0044).
- **A sheet can be completed without being saved first**; its save key makes it once (ADR 0054).
- **A place below 0 can be counted.** The table's check refused a snapshot below 0, so a sheet holding such a place couldn't start, though a
  count is what puts it right (ADR 0022). `CountFromBelowZero` takes the check off.

**Amended 2026-12-28**, the owner: "allow the user to enter the Date Completed."

- **Date Completed is typed** (`CountSheet.CompletedOn`, the `CountSheetCompletedOn` migration), beside Counted: from that day to today, and
  today if it's blank as the sheet is completed. It's saved with the sheet while it's counted, and fixed with it once it's completed, until it's reopened (ADR 0065). A sheet
  completed before there was one shows the day it was posted.
- **Stock still moves as Complete is pressed** (`CompletedAt`, which the form shows as Posted), as every form's does (ADR 0022). Movements put
  back to an earlier day would change the balances already shown for the days since.

## Consequences

- An app that isn't updated can't start a count: the app and MMS Server must be the same version.
- A sheet left open by an earlier version takes its Expected as it's opened in this one, to be saved so, and is in progress from then. `CountSheetStatus.Open`
  stays for those alone.
- The lines of one sheet can have been added at different moments. Its Started is its first save.

## Rejected

- **The server working out Expected as the sheet is saved or completed**: someone adds the lines, counts for an hour and saves. What was issued
  meanwhile would be missing from Expected, and the count would put it back into stock.
- **Lines filled in as Location is picked, with no button**: the arrow keys go through a picker's list, and each location passed would be added.
- **Keeping Add by Item**: a line typed in does it.
