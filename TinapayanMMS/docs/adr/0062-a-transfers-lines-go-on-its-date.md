# 0062. A material transfer's lines go on its slip's date

**Status:** Accepted, 2026-12-28, the owner: "In the Material Transfers form of TinapayanMMS, remove the Date and Transferred column, this
columns are redundant." Amends ADR 0050 and 0061.

## Context

A slip has one date, in the form's header. Each line had a Date too, which started as the slip's, and a Transferred column once something had
left stock: the line's own quantity again, but while a reopened line was being changed.

## Decision

- **The lines have neither column**, on the screen, the printed slip and Excel.
- **A line goes on the slip's date**: each save sends it as the line's day (`IssuedLine.IssuedOn`, which Returns lists it by), so a slip whose
  date is changed takes its lines along.
- **What a line last moved is still kept** (`SettledLines`): Transfer after a Reopen moves only the difference, as before.

## Consequences

- A line saved with a day of its own keeps it until its transfer is reopened and saved.
- A reopened line being changed doesn't show what it moved before. Its item's Movement History does, and a line taken off is still listed
  under the table until the next Transfer.
- Materials that went on two days take two slips.
- Returns keeps its Date and Returned columns.
