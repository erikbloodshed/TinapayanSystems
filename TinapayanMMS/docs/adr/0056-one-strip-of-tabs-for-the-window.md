# 0056. The Menu, and one strip of tabs for the window

**Status:** Accepted, 2026-12-25, the owner: "the left bar should be replaced by the Menu with Submenu. Menu is a better fit for this
since we can easily organize future features", with a recording of inFlow Inventory 3.6, then "Start the plan".

## Context

The screens were reached from a bar of icons down the left, one a screen, with no room for what a screen does (a new order, a report)
or for modules to come. Each record screen had a strip of tabs of its own, so an order and the item on it were never side by side in
one: going from one to the other was a move between screens, and what was open elsewhere couldn't be seen. inFlow has one menu, by
module, and one strip of tabs for whatever is open.

## Decision

- **A row under the title bar holds the Menu's button, Back, Forward and the window's tabs** (`WorkspaceBar`). Find and Lock stay in the
  title bar. A locked window hasn't got the row.
- **What the app can do is one list, `AppMenu`**, by module: the Menu, and the tabs' icons and names, are read from it.
- **One strip for the window** (`WorkspaceTabs`): the screens in the order they were opened, each as the records open in it, side by
  side. **A screen has a tab of its own only while no record is open in it**: its list stands beside every record of its, so a tab for
  the list would show the same twice.
- **The strip's + opens another Home, and what's picked on a Home takes its tab** (the owner, 2026-12-25: "I can span multiple home tab
  which changes or switches to another page name", as inFlow's). Home is the one screen open more than once, each at its own address
  (`home`, `home/2`). Any other has one state, so one picked that's open already is gone to, and the Home closes. The Menu, Find and
  the other tabs leave Home where it is. Only the +
  opens another Home: Home in the Menu or Find, and Back after a pick, go to one that's open, and open one when none is.
- **The preview has an eye after its name**, not a name in italics as in the other apps' strips (the owner, 2026-12-25). It works as
  theirs does: inFlow's way, where a pick in the list always takes the tab showing, was looked at and not taken.
- **`WorkspaceState` only orders the tabs.** Each screen's state still owns its forms, their edits, undo and saving, and tells of them
  through `IWorkspaceView`: a record view's by `RecordWorkspaceView`, Suppliers' one form by its own.
- **The address says what shows**, as before, so Back, Forward, Find and links are unchanged. A tab in another screen is made the one that
  screen shows before the address moves to it, so its page doesn't open on the record it had last.
- **Closing a tab with unsaved changes shows it first, then asks.** The last record closed leaves its screen, with its list, while that
  screen shows; closed from elsewhere, the screen goes with it. The only tab left can't be closed when it's a screen's.
- **Suppliers' form is asked about too**, as its tab closes and as the window does. It wasn't, and the window closed over what was typed.
- **Reorder Stock is a screen of its own** (`reorder-stock`): its panel stood in the place of the orders' strip, which has gone. Read
  again, an item still due keeps the tick taken off it and the quantity typed, whatever else changed.

## Consequences

- An item, its supplier and an order are a click apart, whatever screen each belongs to.
- The row takes 32 px of height, which the strip inside each record screen took before; Suppliers and Reports lose it.
- The shared `RecordTabStrip` is the other apps' alone. The styles are the same ones (`base.css`).
- A new screen is a line in `AppMenu`; one with forms is also registered in `ServiceRegistration` (`AddRecordView`).

## Rejected

- **A list tab that stays beside its records' tabs.** With the list beside every record, it would add a tab with nothing new in it, and a
  screen's bare address, which every app takes to the record showing, would have to mean something else here.
- **The tabs in one order of opening, whatever their screen.** The order would be a second list to keep in step with each screen's own.
- **The strip in `Shared/`.** Only this app has it. It goes there when a second one does (docs/adr/0001-shared-core.md, the repository's).
