# 0066. White cards on a light grey page, and the datagrids as they were

**Status:** Accepted, 2026-12-30, the owner: "let's modernize parts of TinapayanMMS UI with the exception of datagrid which has a better
functionality than the current ui trend for entering tabular data." Amends ADR 0007: the surfaces are no longer Latte's.
Amended 2026-12-31: Settings' layout, the owner: "modernize the settings ui layout, it's kinda clumsy". Amended the same day by the
repository's [ADR 0019](../../../docs/adr/0019-white-cards-on-a-light-grey-page.md): the look is every app's, in the shared `base.css`.

## Context

The page, the cards and their borders were three of Latte's greys, one a shade from the next, and Home's shortcuts and the Menu were blocks of
pastel. Asked, the owner chose the window's frame, the forms, Home, and the dialogs with the sign-in; white and neutral surfaces; the controls
to stay 24px high; and the left lists to gain only a badge for a form's status.

The tables are typed into all day: 22px rows, every cell live, a line around each. Web tables of today are taller, without lines, and
edited a row or a dialog at a time.

## Decision

- **White cards on a light grey page**, with thin borders, rounded corners and soft shadows. Mauve is for the main button, the tab showing and
  what's selected; no block of colour is only for looks.
- **The text stays Latte's** (until the repository's [ADR 0023](../../../docs/adr/0023-darker-text.md), 2027-01-02), as does the accent, so a form and its table still read as one.
- **The datagrids keep their look, to the pixel**: a `LineGrid`, the list cards' sheets, and a picker's list drawn as a table. They're drawn
  from the variables the cards are, so `app.css` sets the old values again on them, in one rule. `DatagridLookTests` holds it to that.
- **The surfaces are MMS's own**, in its `app.css`. The shared `base.css` and the business's other apps are as they were.
- **Settings is two panes** (2026-12-31): the pages listed down the left, under the dialog's title and the search box, all in sight in a window
  768px high; and the page showing beside them, its cards one under another in one width, its Save on a line across the foot. The dialog is
  1120px wide at most, so no page has half of it empty. It's all in MMS's `app.css`, over the dialog the business's apps share, whose markup
  and pages' order are as they were (the repository's ADR 0013).
- **Elsewhere nothing moves**: the same commands, order, keys, words and sizes. The gap between cards stays 4px, as a purchase order's lines have
  about 16px to spare in a window 1366px wide.

## Consequences

- A table added in a box of its own goes on the rule's list, or it's drawn in the cards' colours.
- A shared style that gains a colour of the page or the cards shows in MMS's.
- MMS is told from the business's other apps by more than its accent.

## Rejected

- **Changing `base.css`**: RMS, SMS and BMS would change too, which nobody asked for.
- **Taller rows, no lines, more space**: fewer lines on a laptop's screen, for looks.
- **Variables of the tables' own in the shared styles** (`--grid-heading`, …): right once a second app takes this look; for one, a rule in its
  own file does.
