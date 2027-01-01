# 0021. Units of measure, inFlow's way

**Status:** Accepted, 2026-12-08, the owner: "implement multi-UoM (see TinapayanHub or check Inflow Inventory on web for
this feature)". The model is inFlow's (its manual, pages 49–52) as TinapayanHub built it, with the rules TinapayanHub
left out. Its standard unit fixed once stock moved superseded by ADR 0044, 2026-12-17: it changes with a conversion.
A supplier's own pack removed by ADR 0052, 2026-12-22. What a count sheet counts in, and the view of stock in the purchasing
unit, by ADR 0060, 2026-12-28.

## Context

Flour is purchased by the 25 kg sack, kept and issued by the kilo; eggs are purchased by the tray of 30 and issued by the
piece. inFlow gives each product a standard unit, the one stock is counted in, and a sales and a purchasing unit, each
with how many standard units one of it is; an order starts in its own unit and can be switched to another. TinapayanHub
built it, but lets the standard unit change after stock moved, which inFlow forbids, and never shows what a unit is
worth.

## Decision

- **Every item has a standard unit**, the unit stock is kept in. It can be renamed, never changed, once the item has a
  movement (`ItemRules.EnsureStandardUnitCanChange`).
- **An item may have a purchasing unit and an issuing unit** (inFlow's sales unit, for a warehouse that issues), each
  with its factor: how many standard units one is (1 sack = 25 kg). A blank unit is the standard unit, factor 1.
  Factors are `numeric(18,6)` and above 0. A supplier's catalog entry may name the supplier's own pack, which their
  purchase orders and receipts start in.
- **Units are a list** (Settings → Units of Measure), picked by an item, never typed free, so "kg" and "Kg" can't both
  exist.
- **Each kind of form starts in its own unit**: purchase orders and receipts the purchasing unit (or the supplier's
  pack); requisitions, releases and returns the issuing unit; adjustments, counts, transfers and wastage the standard
  unit. **A line can switch to any of the item's units**, and the picker says what each is worth: "sack (= 25 kg)".
- **A line keeps what was typed**: its unit, the factor as it was then, and the quantity; and its standard quantity,
  rounded to 4 decimals with `MidpointRounding.AwayFromZero`. A factor changed later never rewrites an old line.
  Switching a purchase order line's unit rescales its price, and a discount of an amount off each unit
  (`UnitConversionRules.Rescale`, TinapayanHub's; ADR 0027).
- **Stock levels and movements are always in standard units** (ADR 0022). A view of stock also shows the purchasing
  unit's worth: "100 kg (4 sacks)".

## Consequences

- One count per item, whatever unit it moved in.
- Every line stores its factor, so old forms read the same after a unit changes.

## Rejected

- **Any number of units per item.** More than the business needs; inFlow's three, and a supplier's own pack, cover purchasing,
  keeping and issuing.
- **Units as free text**, as TinapayanHub has them. Typos make two units of one.
- **Converting metric units by themselves** (g to kg), as TinapayanRMS's `StandardUnitRules` does for its prices. An
  item's units are what the warehouse names; a kilo issued from grams is an issuing unit of 1,000.
