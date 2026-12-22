# 0052. The orders keep an item's suppliers and their last prices

**Status:** Accepted, 2026-12-22, the owner: "the Suppliers tab should only record the Supplier where the item is purchased and the
latest price provided by the supplier. If the supplier does exist it only updates the item's price", and "the table shall become
readonly since it will reflect the VAT from the users Purchase Order or When set by supplier." Amends ADR 0021, 0039, 0044 and 0051.
Its VAT column, and the order's save writing the price, superseded by ADR 0053, 2026-12-23: goods coming in write what was paid.

## Context

An item's Suppliers tab was typed into: the supplier, their code, their own pack and its size, the last price, its VAT and a lead
time. A purchase order already added a supplier who wasn't there and repriced one who was. The rest was hardly typed, a purchase
order couldn't be placed in a supplier's own pack, and nothing counted with the item's lead time. An item's save also wrote every
supplier over, so one opened before an order was saved put the older price back.

## Decision

- **`SupplierItem` is a supplier, their last price, how it stands to VAT, and the day it was set.** Their code, their pack and its
  factor, and the lead time are gone (`SupplierPricesOnly`), from the order, its printout, the files and the price list too.
- **A price is of one of the item's purchasing unit**, or its standard unit with none. The tab's heading names it.
- **Saving a purchase order writes it, and the tab is a table to read.** It follows every load of the Items screen, whatever is
  typed in the form. Its VAT is the order's; where none was said, the supplier's taxing scheme says.
- **An item's save never writes its suppliers.** It only rescales their prices when the unit they're of is another
  (`ItemRules.PriceRescale`): with another purchasing unit, or another standard unit where there's none. The same purchasing unit
  holding more or less leaves them: a sack still costs what it did. A rescaled price keeps its day.
- **The Supplier Catalogs import stays** (Supplier, Item, Last Price, VAT), as the way to bring in a price list.
  A file from before, with a Pack Factor, has its prices made ones of the purchasing unit.
- **A standard unit the prices are of changes only with a conversion** (ADR 0044), as it does for an item with stock or forms.
- **Prices kept per a supplier's pack are carried over by SQL written into the migration**, as ADR 0042's was: made prices of the
  item's purchasing unit before the pack's size is dropped.

## Consequences

- A price on an item's Suppliers tab is always one that was ordered at, or imported.
- A supplier can't be taken off an item, and a wrong price is put right on the order, by the next one, or by an import.
- Two suppliers' packs of different sizes show as prices of the same unit, so they compare at a glance.
- The app and MMS Server must be the same version. TinapayanRMS reads the price list of either: it never used the code.

## Rejected

- **Keeping the columns, read only.** Nothing would fill them.
- **Leaving the prices as they are when the purchasing unit changes.** Nobody could put them right on the tab any more.
