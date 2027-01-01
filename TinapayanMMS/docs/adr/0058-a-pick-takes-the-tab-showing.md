# 0058. What's picked takes the tab showing, and only the + adds one

**Status:** Accepted, 2026-12-27, the owner: "as long as you didn't add a tab using the "+" tab. All other views will reuse the open tab.
If you use the navigation to select the item you want to open it will reuse the active open tab … I want it to be similar to how inflow tabs
work." Amends ADR 0056 (which tab a thing opens in, the preview tab, Back and Forward) and ADR 0057 (what's refused with nine open).
Amended the same day (below). Twenty can be open, not nine, by ADR 0059.

## Context

Each screen and record had a tab of its own, so a few minutes' work filled the strip. inFlow, looked at on the business's PC on 2026-12-27:
what's picked, in its menu or in a list, takes the tab showing, and asks first about changes not saved; + adds a tab, at the end; going from tab
to tab asks nothing; each tab has its own Back and Forward; closing one shows the one after it; the only one has no ✕. One thing opens a tab
without the +: an order opened from inside a product, in a tab beside it.

## Decision

- **A tab is a place, not a screen or a record** (`WorkspaceState.Tab`): it shows a screen, has a record of its own there, and a history of its own.
- **What's picked takes the tab showing**: the Menu, Find, a Home, a list's row, New, Copy, Back and Forward. Changes not saved are asked
  about first (Save, Don't Save, Cancel); Cancel stays.
- **A tab is added by the +**, a Home after the rest, **by a record opened from inside a screen** (an order's item, an item's order, a report's
  row), beside the one showing, and by the orders Reorder Stock makes.
- **There's no preview tab**: the eye, and the double-click that kept one, are gone.
- **A record, or a screen that opens none, is in one tab.** Picked while another tab has it, that tab shows, and the Home it was picked on closes.
  inFlow opens it twice; here each has one state, and one order edited in two tabs would be saved over itself. A record screen can be in several
  tabs, each with its own record. Its list, with its search and filter, is one.
- **Back and Forward go through the tab showing** (`WorkspaceState.StepHistoryAsync`), as do Alt+Left, Alt+Right, a mouse's own buttons and the Vim keys'
  H and L (`window.tinapayanHistory`). They pass over what another tab has, and new records: neither is there to come back to. The web view
  keeps no history (`beforeStart` in the JS initializer), as it would go through every tab's together.
- **With nine open, only what adds a tab is refused**: the + and a record from inside a screen.
- **Closing the one showing shows the one after it**, or else the one before.

## Consequences

- `RecordViewState` has a second way to work, `OpensInPlace`, which `RecordWorkspaceView` turns on. The other apps, whose strips are in each record screen,
  work as before.
- To compare two records, the second is opened with the + first.

## Rejected

- **The same record in two tabs**, as inFlow has it: above.
- **Asking nothing, and keeping a tab with changes by adding another**, as until now: tabs would come without the +.

## Amended 2026-12-27: a tab keeps its screen's name

The owner: "Make the name of the tabs static, it does not change the name especially for Purchase Order, Raw Materials, or wherever it
may applies." A tab had the number or name of the record in it, so its name, and its width, changed at every pick.

- **A tab has its screen's name, whichever record it shows**: Purchase Orders, Items. It's the Menu's label, or the screen's own heading
  where the label says List (`MenuEntry.TabName`).
- **Its tooltip has the record's too**, "Purchase Orders: PO-2026-0012", which tells two tabs at one screen apart and is what a screen
  reader reads. Each form shows its own number or name.
- **Find knows a screen by both names**, the Menu's and its tab's (`FoundRecord.OtherName`).

Rejected: "Purchase Order List", the Menu's label, which is longer and names the list where an order shows; and "Raw Materials" on the
items' tab alone, as the screen is Items in the Menu, the rights and the user manual.
