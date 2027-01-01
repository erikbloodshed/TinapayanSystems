# 0053. A supplier's last price is what was paid, written as goods come in

**Status:** Accepted, 2026-12-23, the owner: "we always need the price to be either no tax or the tax is included in the price. for the
case of vat exclusive price, the column for price in the Suppliers tab of items shall add the vat that is set. for this reason, the
Taxing scheme column should go. The price of items shall be stored in that table the moment the purchase has been completed, that is,
the raw materials have been received." Amends ADR 0039, 0051 and 0052.

## Context

An item's Suppliers tab had a price and, in another column, how it stood to VAT (ADR 0051, 0052), so two suppliers' prices compared
only after the VAT was worked out by hand. It was written as an order was saved, so it could be a price never paid.

## Decision

- **`SupplierItem.LastPrice` is what one cost, any VAT in it**: an order's VAT Exclusive price has the order's rate added; one VAT
  Inclusive, or with No VAT, is as it is (`VatRules.Paid`). `vat_type` is gone, and the VAT columns of the item's Suppliers tab, the
  supplier's Supplier's Products tab and the Supplier Catalogs file with it. It's before discount, as it was.
- **Goods coming in write it, not the order's save** (`IItemRepository.PriceFromDeliveriesAsync`): the supplier's latest delivery of
  the item with a price says it, dated the day it came. A part of an order come is enough; the order needn't be completed.
- **It follows corrections.** A delivery taken off or dated otherwise gives the price back to the one before it, or to the last import;
  with neither, the supplier is no longer the item's. An order goods came on, corrected in its price, VAT or supplier, corrects it, completed or not.
- **An import keeps its own price beside it** (`imported_price`, `imported_on`), and says the last price until a later delivery
  does: a correction of an older one doesn't undo it. On the same day, the later is told by the last received line there was as it was
  imported (`imported_after_line_id`). One that only repeats the price a delivery left names it
  (`imported_repeats_line_id`) and is as of its day: that delivery put right, or one that came since, still changes the price, and the import is what's left once it's taken off,
  as of the day it was given (`imported_priced_on`). A blank price clears the one there is until a later delivery (2026-12-23); for a
  supplier with none yet it only lists them, and any delivery says the price.
- **A price of the item's purchasing unit stays the price of one**, whatever it holds now, as ADR 0052 has an item's save leave it.
- **An item only ever given free** is its supplier's with no price.
- **An order works the price back to its own VAT** as it fills a line in: 1,400 comes as 1,250 on a VAT Exclusive order at 12%.
  It's worked out again as the order's VAT is changed, or its scheme's rate in Settings, so it isn't charged twice; a price typed or copied stays.
  Another supplier picked brings theirs in the same way (2026-12-23), on the same VAT or not: with none of theirs, what was paid as
  it was last ordered, from anyone, worked back likewise, else blank. Reorder Stock starts from the same, and makes no
  order of an item with none. A supplier's 0, which only an import says, is none. An amount off each unit goes with a filled-in price as
  the VAT changes, and stays as typed with another supplier.
- **Prices shown to compare have any VAT in them**: an item's Order History and Reorder Stock too (2026-12-23), which showed each
  order's own, so a VAT Exclusive one read lower than another that cost the same. Make Purchase Orders works them back to each order's.
- **A supplier's next order starts as their last one with any VAT had it** (`SuppliersIncludingTaxAsync`), as the products no longer say.
- **An import's price is what's paid.** A file that still has a VAT column has it added to a price that's without it; one it doesn't
  say goes by the supplier's scheme, as it did, and so does a file from before, with a Pack Factor and no VAT column.
- **The price list tells the price with a `VatRate` of 0**, kept for the TinapayanRMS that reads it, whose costs come out the same.
- **Prices kept without VAT are carried over by SQL in the migration** (`SupplierPricesPaid`), at their supplier's rate, or the business's
  first with none, as the price list told them. They count as imported, as nothing says which came.

## Consequences

- Suppliers registered for VAT and those who aren't compare at a glance, at what the business pays.
- A new supplier isn't on the tab until something comes from them. An order's line for them then starts at what was paid as it was last ordered.
- A line's typed price stays the same price when its unit is switched, as saving the order no longer makes it the supplier's.
- The app and MMS Server must be the same version.

## Rejected

- **Waiting for Complete Order.** Goods can be in and used for days before anyone completes the order.
- **Keeping the VAT column, for reading.** The owner asked for one price.
- **The price after discount.** A discount is often one order's; the next order would start from it.
