# 0061. What a material transfer costs

**Status:** Accepted, 2026-12-28, the owner: "Material Transfers doesn't have a cost. Add costs in Material Transfers so that its release of
materials have a total value, add unit cost and amount column." Amends ADR 0025 and 0050.
Amended by ADR 0062, the same day: neither the screen nor the slip has a Transferred column.

## Context

ADR 0025 kept every value out of MMS: a valuation of stock here would disagree with TinapayanRMS's costs. What the owner asks for is what
leaves the warehouse, not what's in it. What the business last paid each supplier for an item is kept already (ADR 0053), and it's what
TinapayanRMS reads for its own costs, so the two start from one figure.

## Decision

- **A line's Unit Cost is the last price paid for its item**, any VAT in it, in the line's unit: of all its suppliers', the latest day's,
  and of one day its last supplier's (`CostRules.LastPaid`). It's shown, not typed. **Amount** is the quantity at it, to the centavo, and
  **Total Cost** what the lines come to.
- **Transfer sets it on the line**, worked out by the server, with what else it settles: the price as paid, and how many standard units it's
  for (`IssuedLine.SettledUnitCost`, `SettledCostFactor`), so a change of the item's units leaves it as it was.
  A draft shows what its items cost now; one transferred keeps what they cost then, whatever is paid later.
- **A line reopened and transferred again keeps its cost** while it's of the item it last moved, in another of its units too. One added, or
  changed to another item, takes the price as it is then.
- **A line with no price known has no cost.** The total leaves it out and is marked *, saying how many lines it leaves out. It takes one if
  it's reopened and transferred once there's a price.
- **A cost has 6 decimals**: at 4, a gram of a 1,318.75 sack is 0.0528 for 0.05275.
- **The printed slip and Excel have them.**

## Consequences

- Transfers from before have no cost, and their total is a dash: what was paid then isn't guessed at.
- Someone who may see Material Transfers sees what the materials cost.
- Stock on hand still has no value, nor do returns, wastage and the reports.
- The app and MMS Server must be the same version.

## Rejected

- **Moving average cost**, still: it needs a value for all that's on hand, and the opening stock was counted, not purchased here.
- **A cost typed on each line**: it's the storekeeper who types a slip, and the price is known.
- **Today's price on a transfer already made**: its total would change with every delivery.
- **The price after discount**: ADR 0053 keeps a supplier's price before it, and this is that price.
