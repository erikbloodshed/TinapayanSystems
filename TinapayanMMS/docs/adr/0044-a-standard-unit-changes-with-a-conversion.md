# 0044. An item's standard unit changes with a conversion

**Status:** Accepted, 2026-12-17, the owner: "changing the Standard Unit of a raw material in TinapayanMMS cannot be easily
changed unlike inflow. I think a better way if a user decides to change the unit is to prompt the user for the quantity on
the equivalent unit the user is changing to." The owner's answers, each asked: the question is how many of the new unit
one of the old is; every record is converted, the stock card and the forms' lines with the stock; a figure that wouldn't
convert exactly refuses the change, saying which; the Items right's Edit is enough. Supersedes ADR 0021's "renamed, never
changed, once the item has a movement" and its "a factor changed later never rewrites an old line" for this change, and
amends ADR 0022's "nothing changes a movement" and ADR 0024's "a posted form never changes" for it, and ADR 0043's "an
open order nothing has come against takes the item's units as they are" for a line in the item's old standard unit.
The suppliers' packs are gone, and the item's save converts their prices, ADR 0052, 2026-12-22.

## Context

ADR 0021 fixed an item's standard unit once anything had moved it, as a change would leave every quantity kept in the old
unit reading as the new: 50 kg on hand becoming 50 g. A unit picked wrong at setup (pc for flour, sack for kg) could then
never be put right, and the only way out was a second item and a count moving the stock across. Even before any stock
moved, a change left the purchasing and issuing factors, the reorder figures, the suppliers' packs and draft lines in the
old unit's numbers. Every figure kept in the standard unit is a multiple of one of it, so a change of unit is one figure:
how many of the new unit one of the old is.

## Decision

- **A saved item's Standard Unit picked anew asks how many of the new unit one of the saved one is**
  (`ItemForm.PickStandardUnitAsync`, the Items screen's dialog): kg to g, 1000. The dialog shows each of the item's figures
  as it is and as it would be (on hand, the purchasing and issuing units, the reorder figures, the packs) and starts with
  the answer the item's own units give when the new unit is one of them (0.04 for a sack of 25 kg). OK converts the
  form's figures at once, one undo step; Cancel leaves the unit; picking the saved unit again puts them back, asking
  nothing. Any other unit is asked from the saved one, whatever was picked before, and a box rubbed out keeps the
  conversion picked last, as the figures are still in it. A new item takes a unit as it is.
- **The item's own figures convert exactly too, or the pick is refused**: the answer itself as the save keeps it (above
  0, at most a million, 6 decimals), its factors to 6 decimals, its reorder figures to 4, as the records are. The dialog
  names the first that wouldn't and keeps OK from answering; the form refuses the pick again if one would. A supplier's
  last price kept per the standard unit (no pack of theirs and no purchasing unit as the item was saved, whatever's
  picked since, the form and the save alike: `ItemRepository.SetLastPriceAsync`) is divided, rounded to 4 decimals as every price rescaled is and shown in
  the dialog; picking the saved unit again gives back the price saved, not that rounded twice. The save converts the
  suppliers' packs and prices itself too (`StandardUnitConversion`), in its transaction, before the item's catalog is
  written, so each keeps the day it was priced on: a price converted isn't a new price, and TinapayanRMS's price list
  reads that day.
- **The net weight goes with the unit, the dimensions don't** (ADR 0040's amendment): one of the new unit's weight is one
  of the old's divided (`MeasurementRules.NetWeightAfter`), none for a weight; the length, width and height are cleared,
  the question saying so; the saved unit again has its own measurements back.
- **An answer is to the figures the question showed**: the form drops it, saying so, if the item was read again under
  the question (a save on another PC), and the save carries the unit it converts from
  (`UnitConversionAnswer.FromUnitId`), refused unless that's still the unit the item is kept in.
- **The save converts everything kept in the standard unit by that figure**, in its transaction
  (`ItemSaveRequest.StandardUnitConversion`, `IStandardUnitConversion`, `StockPoster.RescaleAsync`): the item's stock
  levels and movements, and on every form its lines' factors and standard quantities (what was ordered, received,
  returned, asked for and released), an adjustment's before and change, a count's snapshot and count, a transfer's and a
  return's quantity. A line keeps its unit and the quantity typed: 1 sack stays 1 sack, now 25,000 g. The item's own
  figures, its suppliers' packs and prices come converted with the save, as the form showed them.
- **A draft's line in the old standard unit takes the new one**, its quantity its standard quantity (30 kg on a draft
  requisition becomes 30,000 g): a draft receipt or requisition takes the item's units as they are, and the old one is
  none of them now. **An order's line keeps it**, at the factor it was converted to, on an open order as on a settled one
  (`PurchaseOrderEditor.KeptFactorsAsync`, by the units the item was kept in, from `item_unit_changes`; a unit the item
  dropped otherwise is refused on an open order, as ever): the order went to the supplier as it is, and its price is per that unit, which per
  the new unit would rarely keep 4 decimals (52.75 per kg is 0.05275 per g). Its unit stays among the line's choices;
  Auto Fill receives it in the standard unit, what's left of it as it's kept rather than rounded in the order's unit and
  multiplied back; a unit picked for it rescales its price from the factor it was saved at.
- **Each change is kept** (`item_unit_changes`: the item, the units, the conversion, who and when).
- **Nothing converts unless everything converts exactly** (`UnitConversionRules.EnsureConverts`): a quantity to 4
  decimals and within what's kept, a factor to 6 and within a factor's range. The first figure that wouldn't is named,
  with where it's kept and what it would be ("Flour has 12.55 g on hand, which would be 0.01255 kg"), and the save
  refuses before anything is written. So the levels still add up to the movements.
- **Each form holding the item is marked saved as it's converted**, so a copy of it open elsewhere is refused at its next
  Save and opened again. The stock and every form area are told of the change (ADR 0005).
- **A form typed in standard units says which its lines were typed in**: a transfer, an adjustment or wastage report and a
  return to stores (`TypedInUnitId`, noted on the row as its figure is typed). A save refuses a line whose item has been
  converted since (`UnitConversionRules.EnsureTypedIn`), so a new form typed in kg as the change is made is never taken
  in g; its figure typed again, it saves. A count is typed only once its sheet is started and saved, and the change
  marks the sheet saved; a count sent for a sheet not started yet isn't kept (`CountSheetEditor`), as there's nothing to
  count against and it could be in the old unit; a release, a receipt or return on an order, an order's or a requisition's line go by their
  form's saved time or their own unit.
- **TinapayanBMS's count of what didn't arrive** is in the unit it was told the release in. It's refused once the item's
  standard unit has changed since the release unless it's told in the same unit at the same scale now, every change
  since taken together (`ProductionDesk`, by `item_unit_changes`): kg and g are both told in g, at 1,000 g a kg, so
  that change takes it; pc to box would not, nor pc to box and back at another number a box. The warehouse types that return itself.
- **A save with no conversion** (a file of items, a window from before) still changes the unit of an item nothing holds a
  figure of, and refuses it for one that has stock or is on a form, saying the Items screen asks the conversion.
- The conversion needs the Items right's Edit, as any change to an item does.

## Consequences

- A unit picked wrong is put right in one save, with the stock card and every form reading in the new unit.
- Posted forms and movements are rewritten in the new unit's numbers: what they mean doesn't change, but their figures
  do, and an audit reading the database sees the new ones. The forms' lines still say what was typed.
- A draft's line in the old unit reads in the new one, typed figures and all. An order's reads as it went to the
  supplier, and what's received against it is counted in the standard unit.
- A form being typed in standard units as the change is made is refused line by line until those figures are typed
  again, rather than taken in the wrong unit.
- One conversion reads every figure of the item to check it, all of its stock card included.

## Rejected

- **Keeping the unit fixed** (ADR 0021). The owner's ask.
- **Converting only the stock on hand.** The stock card's balances wouldn't add up across the change.
- **Rounding what doesn't convert exactly** to 4 decimals. A lot's level could end 0.0001 away from its movements, which
  ADR 0022 never allows.
- **Switching an open order's line to the new unit too.** Its price per the new unit would be rounded, and the order's
  total with it, on an order the supplier already has; refusing such prices instead would refuse most kg to g changes.
- **Refusing a TinapayanBMS count after any change.** kg and g, told alike, are the change most made.
- **Asking for the stock on hand in the new unit** instead of one of the old. It can't be asked of an item with none,
  and it's a different figure from every factor the item already has.
- **Converting metric units by themselves** (kg to g with no question). ADR 0021 still holds: an item's units are what
  the warehouse names, and a pc can't be guessed in grams.
