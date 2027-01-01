# 0042. Taxing schemes: the order's tax picked under its lines, as inFlow's

**Status:** Accepted, 2026-12-16, the owner: "remove the VAT column on the Purchase Order and add a Taxing Scheme at the
bottom of the datagrid. Taxing scheme can be edited or added." Asked, they chose: the scheme taxes every line; a scheme is
a name, a tax name and one rate; schemes are edited in Settings and from the order; a supplier names the scheme its orders
start with, in place of its VAT tick and Settings' one rate; and the data from before is carried over by a step written
into the migration. Amends ADR 0027 and 0039 where they say otherwise.

## Context

A purchase order line had a **VAT** tick (ADR 0027), ticked to start with when the supplier was VAT-registered, at the one
rate in Settings → Stock and Purchasing; an exempt item's last line left an exception in the supplier's catalog, which the
price list told TinapayanRMS. inFlow has no tax column on the lines: the order picks a **taxing scheme** under them (*VAT
12%*, *No Tax*), the vendor's to start with, and new schemes are added from the order's list.

## Decision

- **A taxing scheme** (Settings → Lists → **Taxing Schemes**, a table typed straight into): a name, unique ignoring
  case ("VAT"), the tax's name the totals and the slip show ("VAT"), one rate from 0 to 100% to 4 decimals, and Active. A
  new database, and a master reset, start with **VAT** at 12% and **No Tax** at 0%. One no supplier or order names can be
  deleted; one that's named is made inactive instead.
- **The order's scheme taxes every line**, on its amount after discount, rounded once (`PurchaseOrderTotals`). The lines
  lose their VAT column; an exempt item is purchased on an order of its own, on No Tax.
- **The order's Taxing Scheme is picked under its lines**, beside the remarks, while its lines can change. Picking a
  supplier puts the order on the supplier's scheme, or on none when they have none in use (2026-12-23). Beside the picker, a button opens Settings
  on Taxing Schemes over the order, its typing kept; the picker reads the schemes again as Settings closes.
- **The order keeps the tax's name and rate** it was saved at (`purchase_orders.tax_name`, `tax_rate`), taken from its
  scheme at each save while its lines can change, kept once a receipt is posted, as the rate was. Its scheme can't change
  after that. Saved with none picked (an app from before, Reorder Stock), it takes the supplier's scheme, else none,
  taxed at 0%: the seeded No Tax is never looked up, as Settings can delete it or give it a rate.
- **A supplier names its Taxing Scheme** (none leaves it to each order) in place of VAT Registered; the supplier CSV's
  **VAT Registered** column becomes **Taxing Scheme**, by name. Settings → Stock and Purchasing loses its VAT rate.
- **The price list's `VatRate`** is the rate of the supplier's scheme, 0 with none. Its shape on the wire doesn't change,
  so TinapayanRMS is untouched; the catalog's per-item exception (`supplier_items.taxed_exception`) is gone.
- **The data from before is carried over by SQL written into the migration** (`TaxingSchemes`), the one exception to
  migrations coming only from `dotnet ef migrations add`: the generator can drop a column but not say what it meant. Before
  the old columns go, the VAT scheme takes Settings' rate where a row was saved, 0% included; a VAT-registered supplier is put on
  VAT, any other on No Tax; an order with a taxed line on VAT at the rate it kept, any other on No Tax at 0%. An order
  that mixed taxed and untaxed lines then taxes them all, so its total changes (the business's database had none).

## Consequences

- One tax on an order, the way the owner's suppliers charge it, and one place where its rate is set and changed.
- An order from before whose lines were partly taxed now taxes them all at its kept rate, so its total changes; the
  business's database had none (every line followed the supplier).
- An exempt item from a VAT-registered supplier can't be on the same order as their taxed goods.
- The app and MMS Server must be the same version: the order's and the supplier's records change on the wire.

## Rejected

- **Keeping a tax tick per line, hidden, from the catalog's exception.** A line taxed by something no one sees.
- **inFlow's two taxes on a scheme, the second compounded.** The business's suppliers charge one tax.
- **A business default scheme with the supplier's VAT tick kept.** Two places say what an order is taxed at.
- **Leaving the data to be set again by hand after the update.** Every supplier would lose its VAT, and an order with no
  taxed line would read as taxed at its kept rate.

## Amended 2026-12-22: the prices can have the tax in them

ADR 0051: an order's prices have the scheme's tax added on top, as here, or in them already, and an order on No VAT names no
scheme with a rate.

## Amended 2026-12-25: picked in the order's VAT box

ADR 0055: an order has no Taxing Scheme box. Its VAT box offers each scheme with a rate, in the prices or on top.
