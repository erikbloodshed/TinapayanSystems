# 0039. TinapayanRMS reads MMS's prices, and matches its raw materials to MMS's items itself

**Status:** Accepted, 2026-12-13, the owner: "there are raw materials which can be selected from MMS that can be mapped to raw
materials on RMS that can be synced for the price optionally. As you can see there are raw materials having different brand or
suppliers."
A supplier's code and own pack no longer told, ADR 0052, 2026-12-22: the pack is the item's purchasing unit.
Its price has any VAT in it, and its `VatRate` is 0, ADR 0053, 2026-12-23.

## Context

TinapayanRMS costs a raw material from a row for each brand, supplier and pack: *All Purpose Flour* is General Milling, Swan and
Family. MMS keeps each of those as an item of its own, with a catalog of suppliers and what each last sold it at. MMS's import
(ADR 0020) went the other way and made one item a material, so the brands had nowhere to go.

## Decision

- **MMS gives a price list and knows nothing of who reads it**: `GET /api/v1/prices/items`, every item in use with each supplier's
  pack, last price, VAT rate and the day the price was set. Which of its materials an item is, TinapayanRMS keeps.
- **It also tells what one of an item's standard unit weighs and how long it is**, when they were typed (ADR 0040), so a tin can be
  grams there without anyone being asked.
- **A key says what it opens** (`AppKeyUse`): production's calls (ADR 0038) or the price list. One made for the one is refused by
  the other. A key that only reads has no user or department, as it files nothing.
- **The price is the catalog's, as it was**: before discount, set when an order is placed or typed there. It's told before VAT
  with the rate beside it, 0 for a supplier who isn't registered, and for an exempt item a registered one sells, as its last
  order's line had it (`SupplierItem.TaxedException`).
- **A price keeps its day** (`SupplierItem.PricedOn`), so whoever reviews it sees since when. Saving an item without changing the
  price keeps it.
- **MMS's import from TinapayanRMS is gone** (ADR 0020), with Settings → TinapayanRMS, the owner choosing "I enter them in MMS". The
  items are typed, or brought from a file (Settings → Data).
- **An item keeps its `RmsMaterialId`**, which production's calls name materials by (ADR 0038), though nothing sets it now:
  TinapayanBMS is left as it is until the owner plans it again.

## Consequences

- One material can be any number of items, and an item need not be a material at all.
- The records are copied by hand into TinapayanRMS (`ApplicationCore/Mms/MmsContracts.cs`): change them together.

## Rejected

- **TinapayanRMS writing the match into MMS.** Two places would hold it, and one of them could be off.
- **The price of the last delivery.** A receipt's price is for reference (ADR 0025), and a delivery with no order has none.

## Amended 2026-12-16: the VAT rate is the supplier's taxing scheme's

ADR 0042: `VatRate` is the rate of the taxing scheme the supplier's orders start with, 0 with none. An exempt item's
exception, from its last order's line, is gone with the lines' VAT. The wire's shape is the same.

## Amended 2026-12-22: a price can have VAT in it

ADR 0051: `Price` is as the supplier gives it, and `VatRate` is what VAT adds to it: 0 for a price with VAT in it already. The
wire's shape is the same.
