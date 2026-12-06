# The Batches screen

Part of [PLAN.md](../../PLAN.md). What the screen is for and how it's built; the user manual's "Batches and kit sheets"
says how it's used, and the build plan's log when each part came in (2026-12-05).

## What it's for

The shop mixes a sub-recipe once for every product that uses it the same way, then weighs each batch's ingredients out
into kits ahead of mixing: Dry, Wet, Main, and a kit of the batch's own for the rest, so a filling or a topping is one
kit with nothing to set up. The screen shows those batches and lays the one picked out in its kits for as many batches
as typed, to print as a kit sheet; a line's kit can be picked there too, saved at once through to the recipe lines it
stands for. RMS owns the kits as recipe data, and the batches saved by name (its Saved tab), which Sales Order consolidation will
work out how many of to make, in RMS too (the user's, 2026-12-07); the shop's other apps can read the kits through the
Recipe API (`/kits`, and a `kitId` on each line).

## The rules (`BatchRules`, ApplicationCore)

- **A batch** is a sub-recipe with what a use of it puts in on top: a product's add-ins and its lines that are its other
  sections, or a made ingredient's add-ins. `Group` keys a use by the sub-recipe and those extras, each by item and grams
  by value (20 g and 20.0 g are one, and their order doesn't count); the kit isn't part of the key, so a kit picked
  differently never splits a batch.
- **Its name** is the sub-recipe's, then " + " and each extra: "Sweet Dough + Ube Flavour". Two batches with the same
  extras at other grams say the grams.
- **Its lines** are the sub-recipe's, then the extras, each with its kit. An extra its uses put in different kits goes
  in the kit most picked; a tie goes to the kit first in Settings' order, the batch's own counting as last; and the
  batch lists it as a `KitConflict`, which the screen and the sheet say in a line.
- **Each line knows the stored lines it stands for** (`BatchLine.Targets`, each a `KitTarget`): a sub-recipe's line is one,
  and an extra is every use's own line, matched by item and grams (of two alike, the same one counting from the first).
  A target names its line by its owner (the sub-recipe, the usage or the made ingredient) and place, with the item and
  kit it held as read, and the records it's part of (`RecordRef`): the sub-recipe and any product owning it, the product,
  or the made ingredient. By place rather than id, as a made ingredient's add-ins are read without theirs.
- **The order** is by role (Settings → Roles), then sub-recipe, its plain batch first. A sub-recipe nothing uses, and a
  packaging set, makes none.
- **`KitsOf`** lays lines out by kit, in the kits' order, the batch's own last (a line naming a kit that's gone is the
  batch's own). **`Scaled`** multiplies a batch's lines for N batches, refusing none or fewer; rounding is for display.

## Saved batches (`ProductionBatchRules`, ApplicationCore)

A saved batch (PLAN.md's Domain Model, `ProductionBatch`) is a name, one recipe mixed at a multiple of itself, and the
products and made ingredients that share it, each in one saved batch of the recipe at most. Batches' worked-out list
stays beside them, unlinked (the user's, 2026-12-07).

- **`LayOut`** gives a saved batch for N batches: the recipe's lines times the multiplier times N, by kit (`KitsOf`), and
  each member's share (`MemberShare`), found among the uses by what uses the recipe (`BatchUse.Owner`, the product or the
  made ingredient), with its extras at the grams its recipe states them, per one of the recipe (`RecipeWeight`): how much
  of the base each member takes is for the orders to say, once consolidation comes. A member that no longer uses the
  recipe is stale, and the batch's next Save refuses it until it's unticked.
- **`IProductionBatchQueries`** (`UseCases/Batches/`) reads the saved batches (each a `SavedBatch`: its recipe's lines and
  its members, named; a deleted product as "Pandesal (deleted)"), every recipe a product in use or a made ingredient uses
  (`BatchRecipe`, by role then name) with each use and the saved batch holding it (`RecipeUse`), the uses themselves for
  `LayOut`, and the kits, in one snapshot. It and `IBatchQueries` read through one `BatchReader`, given the saved batches'
  recipes besides the ones in use. `Batches.ReadSaved` is its benchmark and budget (two commands more than `Batches.Read`,
  the batches and their members). **`IProductionBatchEditor`** saves a `ProductionBatchDraft` (refused over a save since
  the tab opened it) and deletes.
- **`SavedBatchesState`** (`Presentation/Batches/`) is the Saved tab: the saved batches (`TableRows`), and one form, the
  batch picked or a new one: its name (an empty one takes the recipe's as it's picked), its recipe (picked for a new
  batch, `PickRecipe`, which unticks what was ticked; fixed once saved), its multiplier, and the members ticked
  (`MemberChoices`: each use of the recipe by name, one another saved batch holds saying which and not tickable, then
  any member saved that no longer uses the recipe, ticked and stale). Save is offered while the form differs from what
  it last showed (the members as a set); the batch count is never saved. `Layout` is `LayOut` over the form as it
  stands (a `Derived`), with its stale members' warnings and the share caption. Another batch or New over unsaved changes
  asks (`ConfirmUnsavedChanges`'s Yes, No, Cancel); a load keeps a form with changes as typed and shows a saved one as
  read again; a Save refused as saved since shows the batch as it is now. It's an `IOpenForms` (`RecordKind`
  `ProductionBatches`), so the window asks about it as it closes, and an `IRecordScreen`, so the Vim keys' `:w`, `:new`,
  `:delete` and `:e name` run on it. **`KitSheet.Of`** for a saved batch prints the recipe's kits for the multiplier and
  count, then a table for each member with extras: "Ube Pandesal: per 910.0 g of Sweet Dough taken", each line's grams
  and kit, with the stale members said under the heading.

## How it's read and drawn

- **`IBatchQueries`** (`UseCases/Batches/`) reads the products' sections (a composite's own included), their add-ins and
  section lines, the made ingredients and their add-ins (each with its kit, picked on Raw Materials), the sub-recipes and their lines, and the kits, as of one moment,
  off the UI thread, in eight commands, with nothing priced: a kit moves no cost. `Batches.Read` is its benchmark and
  budget.
- **`IBatchKitEditor`** (`UseCases/Batches/`) puts a batch's lines in another kit through to every stored line they stand
  for (`IKitRepository.PutInKitAsync`): all or none, in one turn, refused when the kit's been deleted, or when a line isn't
  at its place with the item and kit it was read with (a `SavedSinceException`: saved since). It writes only the kits, so
  no cost moves and no product version is recorded, and stamps each record the lines are part of as saved now, as a
  product's Save relining a sub-recipe stamps that sub-recipe, so a form that opened one before refuses to save over the
  kit.
- **`BatchesState`** (`Presentation/Batches/`) holds the batches (`TableRows`), the batch picked (kept across loads by its
  key, picked from the list as it holds its rows; else the first), the number of batches (1, never saved), the scaled
  kits (a `Derived`) and the warnings. Print Kit Sheet hands `KitSheet.Of`'s `TablePrintout` to the Print dialog, a
  table per kit with a Weighed column.
- **A move** (`BatchesState.MoveAsync`, its words `KitMoves`') leaves out the lines in the kit already (every stored line
  they stand for is, so picking the kit a conflicting extra goes in still moves the uses that picked another). It's
  refused while a record view's form (`IOpenForms`, each saying its `RecordKind`) holds a record the lines are part of
  with unsaved changes, as that form's Save would be refused after the move anyway; it asks first (`ConfirmDelete`, the
  screens' Yes/No question) when a line stands for more than one stored line, an extra every use of the batch puts in,
  naming the products; and a sub-recipe's line, one record's, asks nothing, as on Sub-Recipes. Then the editor writes,
  the batches are read again, and the message says what moved, from where when that's one kit, in how many of the
  sub-recipe's batches for its line, and for which products for an extra. There's no undo: the message names the kit to
  pick to put it back. Refused as saved since, the screen reads again before it says so.
- **Ticks and Move to**: `BatchesState` keeps the ticked lines by reference (the batch's own instances, so a read
  clears them, as picking another batch does); `TickKit` is a kit heading's box, ticked when all its lines are.
  `MoveCommand` runs `MoveAsync` on the ticked lines, in the batch's order, into `MoveTarget` (kept by id across
  reads): one question, one save, one message ("3 lines moved to Dry.").
- **`Batches/Batches.razor`** is two tabs in an `SfTab`, Worked Out and Saved, each content drawn afresh as its tab is picked (`ContentLoad.Dynamic`), so each reads again as a screen does on each visit, and the one showing is the one the Vim keys run on (each tab a `ScreenBase` of its own). **`SavedBatches.razor`** draws `SavedBatchesState`: the list beside the form (a `TextField`, a `PickField` of the recipes for a new batch, its name shown for a saved one, a `NumberField` for the size), the shares as plain tick boxes (one held elsewhere disabled), then the kits read-only (no Kit column: kits are moved on Worked Out) and a table per share with extras. Its rows' handlers are made once and kept with the row (`RowHandlers`, a share's by its `BatchMember`). **`WorkedOutBatches.razor`** draws the list beside the picked batch's kits; a row's click, a kit line's tick box (a plain
  checkbox, as the Base column's, which the line keys reach) and its Kit picker (a deferred `PickField`, empty for the
  batch's own kit) are made once and kept with the row (`RowHandlers`), the kit lines keyed by their `BatchLine`. Move
  to's picker is deferred too: a live combo box from the first drawing calls its script, which bUnit's JS interop
  keeps, so the leak test (`Visits.ShowAndLeave`) couldn't let the page go.
- **The Vim keys**: the kit tables share `data-line-group="batch-kits"`, so `j`, `k`, `gg` and `G` run on through all of
  them, and each batch's name in the list is a `button.row-pick`, which `vim.js` takes as a row's control (Enter or
  Space picks, its click reaching the row's). `:move kit` reaches `BatchesState` as an `IKitMoveScreen`: the kit is
  found by `KitMoves.Named` (a whole name, case aside; "own" or the sub-recipe's name; else the only one starting so),
  then Move runs as its button does. A moved line is drawn afresh in another kit's table, and the cursor in its old row
  goes with it: the page puts it back on the first moved line's tick box (`LastMoved`, then `tinapayan.regainLine` by the
  row's `data-line`, its first stored line), only when the cursor is on the page itself, and not for a move made on an
  earlier visit. It reads again as Settings closes, so a kit renamed or reordered there shows.

## Not done yet

- **Sales Order consolidation**, in RMS (the user's, 2026-12-07, reversing 2026-10-31's planning in another app): the
  products ordered, consolidated, give how many of each saved batch to make, and each share's size. Not designed yet.
