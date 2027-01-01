# 0060. An item's counting unit, and what's loose

**Status:** Accepted, 2026-12-28, the owner, of Stock on Hand's Bought In: "I think we should remove this column and add a field to the Items
that pertains to what unit shall be use in counting the stocks and can be reuseable to Count Sheet form." Offered a box for what's in opened
packs and a column in Bought In's place: "let's build the loose box and the new stock on hand column in place of bought in." Amends ADR 0021.

## Context

ADR 0021 has a form's line start in its kind's unit and take any of the item's, but a count sheet took only the standard unit: whoever found
three sacks and an opened one worked out 82.5 kg by themselves. Stock on Hand said 50.02 sack in Bought In, a unit picked for purchasing, and
nobody counts two hundredths of a sack.

## Decision

- **An item says which of its units it's counted in** (`Item.CountsIn`: its standard, purchasing or issuing unit). It's the place, not a unit
  and a factor of its own: another purchasing unit picked is counted in too, and no second factor can disagree with the first. One the item
  hasn't got is saved as the standard unit, which every item from before has. The Items file has it as `Counting Unit`, by the unit's name.
- **A count sheet's line has two boxes where that's not the standard unit**: **Counted**, how many of it, and **Loose**, what's in opened packs,
  in the standard unit. Either alone is a count; with both empty the line isn't counted. **Total** is what they come to
  (`StockControlRules.CountedOf`). Expected, Difference and what's posted stay in the standard unit. The server works the total out, not
  the window.
- **The line takes its unit and its factor as it's added** (Start Count did, before ADR 0064), with the snapshot (`CountSheetLine.UnitId`, `UomFactor`). An item changed since is for
  the next count, and an old sheet reads as it was counted. A change of the item's standard unit converts the factor and what's loose, as
  every figure (ADR 0044).
- **A sheet with no such line is as it was**, on the screen and printed. With one, the blind print has a unit beside Counted and beside Loose,
  and a dash where nothing is loose.
- **Stock on Hand has In Counting Unit in place of Bought In**, as the shelf is counted: "50 sack + 0.5 kg". Empty for an item counted in its
  standard unit.

## Consequences

- What's written on the paper is what's typed, and the report says it the same way.
- Until an item's Counting Unit is set, its row in the report's column is empty, where Bought In had one for each with a purchasing unit.
- The app and MMS Server must be the same version: the item's and the count sheet's records change on the wire.

## Rejected

- **A counting unit with a factor of its own**, a fourth unit: for an item purchased by the case, issued by the piece and counted by the tray.
  The business named none.
- **One box, in the counting unit** (3.3 sack): the sum the counter does by themselves is where the mistakes are.
- **A unit to pick on each line**: what's odd about a shelf goes in Loose.
- **Taking the purchasing unit for every item that has one** as the update comes: it would have changed how each is counted, unasked.
