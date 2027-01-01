# 0040. An item says what one of it weighs and measures

**Status:** Accepted, 2026-12-13, the owner: "MMS should work the same way as before … let's add a weight field and dimension to
the Raw Materials similar to Inflow product setup. when the weight is missing, the RMS can then ask how much of it."

## Context

The warehouse counts milk in tins; TinapayanRMS costs it in grams (ADR 0039). A kilogram converts by itself, but how much is in a tin
is the tin's own, so TinapayanRMS asked for it each time an item was matched, though it's a fact about the item. inFlow's product
setup has a weight, a length, a width and a height.

## Decision

- **An item has a net weight, a length, a width and a height, each optional**, of one of its standard unit (`ItemMeasurements`). Each
  keeps the unit it was typed in (g, kg; mm, cm, m, in), so 50 m reads back as 50 m.
- **The weight is the net one**: what's in the tin, without the tin. A recipe uses the milk. inFlow's is for shipping, so it's the
  gross one.
- **MMS works nothing out from them.** The price list tells the weight and the length (ADR 0039), and TinapayanRMS uses the weight for an
  ingredient and the length for packaging it costs by length.
- **Packaging counted by the piece needs neither.** Its standard unit is the piece, and the case, ream or tube it comes in its purchasing
  unit (ADR 0021): a piece here is a piece there.
- A measurement is above 0 or empty. An item kept in a unit of weight isn't asked for a net weight. Another
  standard unit clears them: they were of one of the old.

## Consequences

- TinapayanRMS asks only for what nobody has typed here.
- A weight belongs to the item, whoever supplies it. A brand whose tin holds another amount is another item, as ADR 0039 has it.

## Rejected

- **Counting every ingredient in grams, and each supplier's pack by what it holds**, as TinapayanRMS does. Planned, and turned down by the
  owner: the warehouse counts tins.
- **One unit for all of them**, or each turned into grams and millimetres as it's saved. A roll would read 50,000 mm, and an inch box
  254.
- **The units from Settings → Units of Measure.** They're the business's own list, which needn't have an inch.

## Amended 2026-12-17: a change of standard unit works out the net weight

ADR 0044: a saved item's standard unit changed with its conversion takes a net weight for one of the new unit, one of the
old's divided by how many of the new one of the old is (`MeasurementRules.NetWeightAfter`): a 25 kg sack for an item kept
in kg, a case of 20 for a tin of 370 g. It stays in the weight unit it's in while that keeps it exact, else in the other,
else to 4 decimals in grams. A new unit that's a weight itself needs none. Its length, width and height are of one of the
old, so they're still cleared, as the question says; the saved unit picked again has its own measurements back. It's the
only figure MMS works out from them.
