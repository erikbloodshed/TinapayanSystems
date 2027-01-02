# 0019. White cards on a light grey page, in every app

Accepted 2026-12-31, the owner: "ui refactor you've done with TinapayanMMS. Do the same thing with the rest of the apps starting with
TinapayanRMS. Retain the accent color of its app."

## Why

TinapayanMMS took this look first (its [ADR 0066](../../TinapayanMMS/docs/adr/0066-a-white-neutral-look.md)), in its own `app.css`
over the shared colours. For four apps those rules would be four copies again, which [ADR 0008](0008-one-stylesheet.md) ended.

## Decision

- **The look is the shared `base.css`'s**: white cards on a light grey page, thin borders, rounded corners and soft shadows; the title
  bar and what's beside it one frame, a shade darker; the dialogs, the messages and the sign-in over them, with a deeper shadow; and
  Settings in two panes, its Save on a line across the foot. The text stays Catppuccin Latte's
  (until [ADR 0023](0023-darker-text.md), 2027-01-02: the theme's own, darker).
- **An app keeps its accent** (Sapphire, Blue, Teal, Mauve), for the main button, what's showing and what's picked. No block of
  colour is only for looks: a record's figures are one quiet strip, and a figure is coloured only to warn.
- **The datagrids keep the look they had**: Latte's greys, their lines and their rows' heights. They draw from the variables the cards
  do, so one rule sets the old values again on every kind of table. `DatagridLookTests` holds it to that.
- **A form's buttons with only an icon are flat** until they're pointed at, and no rule is drawn between them and the fields.
- **An order's status is a badge**, its word on a tint that says what it comes to (`StatusBadge`), on the form and in the list.
- **TinapayanBMS's Settings stays a screen**, each page at its address, in the same two panes (its `SettingsLayout`), until its own plan
  moves it to the shared dialog ([ADR 0013](0013-settings-in-groups.md)).
- **What's TinapayanMMS's stays its own**: its Menu and window tabs, Home, its font, and its 22px rows.

## Turned down

- **A copy in each app's `app.css`**: a change to the look would be made in four files.
- **Variables of the tables' own** (`--grid-heading`, …) in place of setting the cards' again on them: every rule a table shares with a
  card would be written twice.

## Consequences

- A table added in a box of its own goes on the rule's list, or it's drawn in the cards' colours.
- The apps are told apart by their accent, their name in the title bar and their screens.
