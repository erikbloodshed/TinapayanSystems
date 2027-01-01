# 0059. Up to twenty tabs, scrolled by two buttons

**Status:** Accepted, 2026-12-27, the owner: "Increase the tab limits to 20 tabs. I also need a feature wherein the tabs can be scrolled
using buttons if it overflows the tabbar." Supersedes ADR 0057.

## Context

ADR 0057 allowed nine tabs, as that's how many could be narrowed into the row with an order's number still whole. A tab has its screen's
name now (ADR 0058, amended), and the owner wants more open than one row shows. Narrowed to fit, twenty would be some 70 px each: "Purc…",
with nothing to tell Purchase Orders from Purchase Order Status.

## Decision

- **At most twenty are open** (`WorkspaceState.MostTabs`). One more is refused, "Limit of 20 tabs reached. Close one first.", and nothing
  changes: the message goes once a tab closes. Only what adds a tab is refused: the +, and a record opened from inside a screen (ADR 0058).
  The orders Reorder Stock makes are made whatever is open: those there's no room for are in the list, and it says they weren't all opened.
- **A tab is as wide as its name**, never narrower. From seven on they're drawn closer, as before: a smaller name, and no room kept for a
  hidden ✕, which comes over the name's end under the pointer. Each has a shade of its own and 4 px beside it.
- **With more than fit, two buttons scroll them**, ‹ and ›, between the tabs and the +. They show only then, and the one with nothing further
  its way is greyed out. A press goes on by four fifths of what shows: at 1,366 px, one or two from the first of twenty tabs to the last.
  The mouse wheel over the row scrolls them too, as before.
- **The tab showing is scrolled to** as it comes to show, and as the room for the tabs changes (the window's width, the buttons coming) or its
  own name does. Scrolled away from it, closing another tab leaves the row where it is.
- **The page does it by itself** (`scrollTabs`, `workspace-tabs.js`): only it knows whether the tabs fit. The cursor stays in its field.

## Consequences

- Tabs can be out of sight, with nothing to say which. Ctrl+Tab goes through them all, and what a tab out of sight has open is gone to there
  when it's picked again.
- Up to twenty records are held as they were left, with what's typed.

## Rejected

- **Narrowing them as far as nine were, then scrolling**: on the business's wider screens twenty would just fit, with every name cut.
- **A button at each end of the tabs**, as browsers have. The left one would stand beside Back and Forward, a third arrow in a row, and push
  the tabs along as it came.
- **A button only while there's more its way**: gone at the last press, it would leave the next one to the tab under it, or to its ✕.
- **One tab at a press**: some ten presses at 1,366 px.
