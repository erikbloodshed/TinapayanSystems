# 0020. Items of MMS's own, linked to TinapayanRMS's raw materials

**Status:** Accepted, 2026-12-08, the owner's answer: "Own items, linked to RMS". The link and the import were replaced on
2026-12-13 by ADR 0039: TinapayanRMS matches its raw materials to these items, any number to one. The items stay MMS's own.
The item code and the category's code format were dropped on 2026-12-19 by ADR 0046: an item is named, not coded.

## Context

TinapayanRMS keeps the raw materials for costing: names, types, base units, purchase units and prices, but no codes, no
reorder levels and nothing about where they're stored. TinapayanBMS refers to them by TinapayanRMS's id. A warehouse
needs codes, reorder levels, units it purchases and issues in, and expiry tracking, and also stocks things no recipe uses.

## Decision

- **MMS owns its items**: code, name, description, category (with an optional code format, as TinapayanSMS's product
  categories have), units (ADR 0021), reorder point and quantity, default place, expiry tracking and shelf life.
- **An item can carry TinapayanRMS's raw material id**, unique when set, so TinapayanBMS's requisitions can be matched
  to MMS's items at the hand-over.
- **Items can be imported from TinapayanRMS's Recipe API** (`GET /api/v1/materials`), which MMS Server calls with the
  address and key in Settings → TinapayanRMS. The contract's records are copied by hand into
  `ApplicationCore/Rms/RmsContracts.cs`, as TinapayanBMS copies them. An import adds the purchased materials not yet
  linked, with their base unit as the standard unit and their purchase unit as the purchasing unit; it never overwrites an
  item MMS has.

## Consequences

- Setting up MMS starts from TinapayanRMS's list, not from nothing.
- A material renamed in TinapayanRMS keeps MMS's name until someone changes it.

## Rejected

- **A copy of TinapayanRMS's materials, synced** as TinapayanBMS's recipes are. MMS's fields would have nowhere to
  live, and supplies no recipe uses couldn't be items.
- **No link.** The hand-over would have to match by name.
