# 0063. A material transfer has no slip number

**Status:** Accepted, 2026-12-28, the owner: "We don't need the Slip no. on TinapayanMMS Material Transfers form, drop it." Amends ADR 0041 and
0050.

## Context

A transfer took the number on the department's paper slip (ADR 0041's `SlipNumber`), beside its own, MT-2026-0001. No transfer had been given
one, in the business's database or the dev one.

## Decision

- **The slip's number is gone**: from the form, its printed slip, the list's tooltip and search, and the database (`DropTransferSlipNumber`).
  A transfer is known by its own number.
- **Its Place column is Location, and its Location field Default Location**, on the form and the printed slip: the column says where a line is
  taken from, and the field where new lines start.

## Consequences

- A number typed into an installed app before this one replaces it is lost in the update; MMS Server backs the database up first.
- A paper slip's number that matters can go in Remarks.
- A return keeps its Reference.
