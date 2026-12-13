# 0039. TinapayanRMS reads MMS's prices, and matches its raw materials to MMS's items itself

**Status:** Accepted, 2026-12-13, the owner: "there are raw materials which can be selected from MMS that can be mapped to raw
materials on RMS that can be synced for the price optionally. As you can see there are raw materials having different brand or
suppliers."

## Context

TinapayanRMS costs a raw material from a row for each brand, supplier and pack: *All Purpose Flour* is General Milling, Swan and
Family. MMS keeps each of those as an item of its own, with a catalog of suppliers and what each last sold it at. MMS's import
(ADR 0020) went the other way and made one item a material, so the brands had nowhere to go.

## Decision

- **MMS gives a price list and knows nothing of who reads it**: `GET /api/v1/prices/items`, every item in use with each supplier's
  pack, last price, VAT rate and the day the price was set. Which of its materials an item is, TinapayanRMS keeps.
- **A key says what it opens** (`AppKeyUse`): production's calls (ADR 0038) or the price list. One made for the one is refused by
  the other. A key that only reads has no user or department, as it files nothing.
- **The price is the catalog's, as it was**: before discount, set when an order is placed or typed there. It's told before VAT
  with the rate beside it, 0 for a supplier who isn't registered.
- **A price keeps its day** (`SupplierItem.PricedOn`), so whoever reviews it sees since when. Saving an item without changing the
  price keeps it.

## Consequences

- One material can be any number of items, and an item need not be a material at all.
- The records are copied by hand into TinapayanRMS (`ApplicationCore/Mms/MmsContracts.cs`): change them together.

## Rejected

- **TinapayanRMS writing the match into MMS.** Two places would hold it, and one of them could be off.
- **The price of the last delivery.** A receipt's price is for reference (ADR 0025), and a delivery with no order has none.
