# 0029. A raw material's prices can be taken from TinapayanMMS, matched here item by item

**Status:** Accepted, 2026-12-13, the owner: "there are raw materials which can be selected from MMS that can be mapped to raw
materials on RMS that can be synced for the price optionally. As you can see there are raw materials having different brand or
suppliers", and, asked how a price reaches the costs, "I review, then accept"; which price, "With VAT, as you pay it".

## Context

A purchased raw material is costed from a price for each supplier, brand and pack (`RawMaterialBrandPrice`): *All Purpose Flour* is
General Milling, Swan and Family. TinapayanMMS, which purchases them, keeps each as an item of its own with what each supplier last sold
it at. The same prices were typed into both.

## Decision

- **The match is on the brand price, and kept here alone**: the MMS item and supplier, their names as matched, and how many of the
  material's base units one of the item's units is (`MmsMatch`). A kilogram converts by itself (`StandardUnitRules`); a tin's
  grams are its net weight in MMS, and a roll's length its length there, when someone typed them (its ADR 0040), and typed here when
  nobody did. Packaging costed by the piece is a piece there too. What MMS says of it goes before what the match kept, and a
  difference is said where the price is looked over, where accepting it changes the contents of a row purchased by that tin. The unit it's counted in is kept with it: an item counted in another since isn't priced until it's matched again. An item is one raw material's, from as many of its suppliers as it's purchased from.
- **TinapayanMMS is only read**: `GET /api/v1/prices/items` (its ADR 0039), over HTTPS with a key, its certificate accepted once by
  its fingerprint (`MmsPriceClient`, Settings → MMS Server, kept for each Windows user on each PC).
- **Taking its price is a tick on the match.** A price typed by hand stays so, matched or not.
- **Nothing is taken without someone accepting it.** Prices from MMS lists what differs, old beside new; the ones ticked are taken in
  one transaction, with the price history and the cost cascade a Save makes. The buffered cost stays fixed, as for any new price.
- **The price is the supplier's last, before discount, with VAT** for one who's registered for it, worked out for this row's own
  pack (`MmsPriceRules.PriceFor`), to the 4 places a price is kept at.
- **With no address given, nothing of this shows**, and MMS being off never stops anything here but reading from it.

## Consequences

- A price accepted can be a day old: it's as fresh as when it was looked at. One changed since, here or on another PC, refuses the
  lot, and they're read again.
- A material open with unsaved changes is left out until it's saved or undone, so neither overwrites the other.
- An item renamed in MMS keeps its old name here until it's matched again; its price still comes, as it's held by its id.
- `MmsPriceClient` and its settings tab are twins of TinapayanBMS's, which was left alone at the owner's word. They belong in the
  repository's `Shared/` when that app is worked on again.

- **The match is the one place a supplier shows here** (since 2026-12-15, the owner: "TinapayanRMS doesn't need to know the supplier
  only the brand"). A brand price no longer names who it's from, but an item has a price from each of its suppliers in MMS, so the
  match still says whose it follows. A brand is priced once per pack, so the same item from two suppliers is two rows only in
  different packs, or under different brands.

## Rejected

- **Always asking how much one is.** It's a fact about the item, and the owner turned down being asked for it here each time.
- **MMS importing this app's materials** (its ADR 0020), one item each: the brands had nowhere to go.
- **Prices taken by themselves.** A mistyped price in one app would move every cost in the other before anyone saw it.
- **An average of the brands.** Price history, Basis and the simulator each need the one price the cost comes from.
