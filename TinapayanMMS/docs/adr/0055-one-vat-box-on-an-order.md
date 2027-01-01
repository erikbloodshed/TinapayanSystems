# 0055. An order's VAT is one box

**Status:** Accepted, 2026-12-25, the owner: "In the Purchase Order of TinapayanMMS, there is a VAT and Taxing Scheme which kind of
confusing to the user." Amends ADR 0042 and 0051 where they say how an order's tax is picked.

## Context

An order had two boxes under its lines: **VAT** (No VAT, VAT Inclusive, VAT Exclusive; ADR 0051) and **Taxing Scheme** (*VAT*, *No
Tax* or none; ADR 0042). They answered one question between them, and each moved the other: No VAT emptied the scheme, and picking a
scheme changed the VAT. "No VAT", "No Tax" and "None" all meant 0%.

## Decision

- **One box, VAT**: **No VAT**, then each taxing scheme in use with a rate, in the prices and on top: *VAT 12% Inclusive*, *VAT 12%
  Exclusive*. Two schemes that read the same have their names after them (`PurchaseOrderForm.VatChoices`).
- **A pick sets the scheme and how the prices stand to it as one**, one undo step, and the prices the form filled in are worked out
  again once. No scheme is chosen for the user any more: the box names it.
- **No VAT names no scheme.** One that charges nothing (*No Tax*) isn't offered, as it says the same; an order already on one reads No
  VAT and keeps it, so opening it is no change.
- **The scheme an order has stays offered** once it's out of use, and at the rate the order kept once goods have come or it's completed.
- **✎ stays beside the box**, opening Settings → Taxing Schemes: with no scheme that has a rate, only No VAT is listed.
- **The totals add up as they're read**: VAT on top is above Total; VAT in the prices, *Includes VAT 12%*, is under it; with No VAT
  there's no line for it. The printed order is as it was.
- **Nothing stored or sent changes**: the order still keeps its scheme and whether its prices include the tax.

## Consequences

- What an order is taxed at is read and picked in one place, its rate with it.
- Each scheme with a rate adds two lines to the list. The business has one.
- A supplier still names a **Taxing Scheme**, and Settings still has the page: that's where a rate is set.

## Rejected

- **Dropping taxing schemes for one rate in Settings.** The owner asked for schemes that can be added (ADR 0042).
- **Both boxes with other labels.** They would still move each other.
- **Two boxes, the second shown only with VAT.** Two picks for one thing the supplier's paper says at once.
