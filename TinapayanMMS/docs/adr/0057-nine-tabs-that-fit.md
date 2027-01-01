# 0057. At most nine tabs, narrowed to fit

**Status:** Superseded by [ADR 0059](0059-twenty-tabs-scrolled-by-buttons.md), 2026-12-27.
Accepted, 2026-12-27, the owner: "in Inflow the behavior is when the tabs does not fit the tab bar, the tabs is resized so
that all the tabs does fit", "the tabs has a narrow space between them so that tabs can be distinguishable to each other", and "the tabs
open should have a maximum number so that the user can close some when the tabs does not fit the tab bar". Amends ADR 0056.

## Context

With more tabs than fit, the strip scrolled by the mouse wheel with nothing to say so, and tabs went out of sight. Only the one showing
had a colour, so the others ran together. Nothing limited how many were open.

## Decision

- **Tabs narrow together until all fit**, a cut name ending in "…" and whole in its tooltip. From seven tabs on they're drawn closer: a
  smaller name, and no room kept for a hidden ✕, which comes over the name's end under the pointer. Nine orders' numbers then show whole
  across the business's screens. No tab is narrower than 72 px: only a window too small for that still scrolls.
- **Each tab has a shade of its own and 4 px beside it.**
- **At most nine are open** (`WorkspaceState.MostTabs`). One more is refused, "Limit of 9 tabs reached. Close one first.", and nothing
  changes: the message goes once a tab closes. It's asked wherever a tab would be added: the +, a screen that isn't open however it's gone to
  (the Menu, Find, a link, Back), and a record that needs a tab of its own (`RecordViewState.HasRoomFor`).
- **What needs no new tab is never refused**: a tab open already, a record that takes the preview's or the untouched new form's place,
  what's picked on a Home.
- **The orders Reorder Stock makes are made whatever is open**: those there's no room for are in the list, and it says they weren't all opened.

## Consequences

- With nine open and changes in the preview, picking another record in the list is refused until a tab closes or the changes are saved.
- The strips in the other apps, inside each record screen, are as they were.

## Rejected

- **Closing the tab used longest ago** to make room: the owner wants the user to choose, and what goes by itself is looked for.
- **Ten.** Tried in the window: an order's number lost its last two digits, which tell it from the others.
- **A setting for the number.** It's what the strip can show, not a preference.
