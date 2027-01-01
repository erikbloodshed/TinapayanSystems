# 0051. A price has no VAT, has it in it, or has it added on top

**Status:** Accepted, 2026-12-22, the owner: "Supplier's product price has three type of price that can be given: No VAT,
Inclusive VAT, and Exclusive VAT." Asked, they chose: one type for a whole order; a product starts by its supplier's taxing
scheme; it's picked on the order, which gives it to the supplier's products with their prices, and changed on the item's
Suppliers tab. Amends ADR 0039 and 0042.
Its change by hand on the item's Suppliers tab superseded by ADR 0052, 2026-12-22: the orders alone write it.
What it says of a product's price superseded by ADR 0053, 2026-12-23: that is what was paid, any VAT in it, and has no type; an
item's Order History and Reorder Stock show theirs so too.
Its picker beside the Taxing Scheme's amended by ADR 0055, 2026-12-25: the two are one box, and no scheme is taken for the user.

## Context

Every price was taken as being without VAT, and the order's taxing scheme (ADR 0042) added it. Suppliers quote it three ways,
and one whose price list has the VAT in it already had to have each price worked back by hand, or was put on No Tax, with the
VAT paid shown nowhere.

## Decision

- **`VatType`**: No VAT, VAT Inclusive, VAT Exclusive (`VatRules`). The taxing scheme still says the tax's name and rate; the
  type says what the prices are.
- **An order has one**, picked under its lines beside the Taxing Scheme. It keeps whether its prices include the tax
  (`purchase_orders.prices_include_tax`), and its type is read from that and its rate: a rate of 0 is No VAT, so the two can't
  disagree. Picking No VAT lets go of a scheme with a rate; picking either of the others with none takes the supplier's, else
  the business's first with a rate. Picking a scheme moves the type the same way.
- **VAT on top is added to the total; VAT in the prices is shown and not added**: the amounts after discount × rate ÷ (100 +
  rate), rounded once.
- **Changing an order's type leaves the prices typed on it**: it says what they are. A price the order fills in from the
  supplier's products, or from the last order, is converted when that one was the other type; to or from No VAT it stays (since
  ADR 0053 it's what was paid there that is worked back to this order's VAT, whichever of the two has any). One it
  filled in before the supplier was picked is worked out again when their VAT differs.
- **A product keeps its own** (`supplier_items.vat_type`), set with its price by each order, or by hand. Empty follows the
  supplier's taxing scheme: on top where it has a rate, else No VAT. That's what every product meant until now, so nothing
  needed carrying over, and no order's total changes.
- **A supplier's next order starts as most of what they last priced is**, on top when nothing says, whether or not they have a
  taxing scheme of their own. Reorder Stock's prices are sent as they're shown, with any VAT in them, and converted to the order's.
- **An order goods came on, or completed, keeps its rate** (ADR 0043) when its prices are said to include the VAT or not;
  VAT coming on or off it takes a scheme's rate as it is now.
- **The price list's `VatRate` is what VAT adds to `Price`**: 0 for a price with VAT in it. TinapayanRMS works a cost out as the
  price with the rate added, so it's right with no change there.

## Consequences

- A price is typed as the supplier's paper has it.
- The app and MMS Server must be the same version, as an order's and a product's records change on the wire.
- An order's own screen is the only one with its prices as typed: an item's Order History has any VAT in them (ADR 0053).

## Rejected

- **A type for each line.** The owner chose one an order; mixed ones are two orders.
- **Converting the prices typed when the type is changed.** It's most often changed because the prices were typed as something
  else than the order said, and converting them would undo what was typed.
- **Working every price back to one without VAT to keep it.** 100 with VAT in it is 89.2857, and wouldn't come back as 100.
