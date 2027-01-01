# 0046. An item is named, not coded

**Status:** Accepted, 2026-12-19, the owner: "Remove the Item code in Items", and, asked how far it should go — the
Items screen alone, every screen, or the field itself — "Remove it altogether". Supersedes ADR 0020's item code and its
category code format; ADR 0021's units, ADR 0022's stock and ADR 0045's receiving are untouched.

## Context

Every item carried a code, unique ignoring case, 30 characters at most: FLR-0001 for bread flour. A category could carry
a code format (`FLR-####`), and a new item saved with an empty code took that category's next code inside the save's
transaction (`CategoryRules.NextCode`, `IItemRepository.CodesInAsync`, `GET /api/v1/items/next-code/{categoryId}`). The
code was shown beside the item's name in the Items list and in every item picker, as a column of its own in five
reports, in the Suppliers screen's catalog, and as the first column of the Items, Supplier Catalogs and Stock files,
which found an item by its code before its name.

The business never used it. Nobody at the counter or in the warehouse asks for FLR-0001; they ask for bread flour, and the
item's name is already unique ignoring case, so it tells one item from another on its own. The code was a second name to
coin, keep apart and type, and a second thing to get wrong in an imported file. The supplier's own code for an item
(`SupplierItem.SupplierCode`) is a different thing: it's what the supplier calls it, printed on their delivery receipts
and on the business's purchase orders, and it stays.

MMS is installed at the business with items in it, so the column and its codes are dropped from a database in use.

## Decision

- **`Item.Code` is gone**, with its unique index (`RemoveItemCode`), and so is `ItemCategory.CodeFormat`: a category is a
  name. `CategoryRules` goes whole, with `IItemRepository.CodesInAsync`, `IItemQueries.NextCodeAsync` and the
  `next-code` endpoint. `FindClashAsync` keeps items apart by name alone.
- **The name is the item's only identifier to a user.** Save refuses "There's already an item named Flour. Each item
  needs a name of its own."; the Items list searches by name; its first column is the name, with "· inactive" after one
  out of use.
- **Nothing a user sees shows an item code**: the item form's Code box, the greyed code in the Items list, the code
  beside each name in the purchase order, requisition, adjustment and transfer pickers, Reorder Stock's and the
  Suppliers catalog's code columns, the Code column of Stock on Hand, Consumption, Low Stock, Expiring and Order Status,
  and Settings → Categories' Code Format column.
- **The data files name items**: the Items file starts at Name, Supplier Catalogs is `Supplier, Item, Supplier's Code,
  …`, and an imported Stock line names its item in `Item`. An import finds the item by name, and a file naming an item
  the business hasn't got still adds it, as before.
- **Renaming by import is gone with the code**: a line whose Name no item has adds an item rather than renaming one.
  Items are renamed on the Items screen (F2, or the row menu).
- **Reports and exports are ordered by name** where they were ordered by code.

## Consequences

- One name a employee has to know per item, and one fewer thing to type into a file.
- The business's existing codes are dropped with the column: they aren't kept anywhere. The `Down` migration doesn't bring
  them back, and on a database with two items or more it fails: it puts the column back empty and then asks for its
  unique index again. A backup taken before the update is the only copy, and the only way back (Settings → Backups).
- A file of items exported before this change still imports: its Code column is one the file leaves out, which changes
  nothing. A file that named items by code alone, with no Name, no longer finds them.
- The app and MMS Server must be the same version: the item's records change on the wire, so every PC is updated with
  the server.
- **The price list TinapayanRMS reads loses the code too** (ADR 0039): `PricedItem` has no `Code`, so RMS's hand-copied
  `ApplicationCore/Mms/MmsContracts.cs` drops it in the same piece of work, as the repository's CLAUDE.md asks. RMS's
  MMS match dialog shows the item's name alone and searches by name and supplier. An RMS that still expects the code
  would read it as null, so the two apps are installed together.

## Rejected

- **Leaving the code in the database, hidden from every screen.** It would go stale with nothing keeping it apart from
  anything, and the files would carry a column nobody filled.
- **Keeping it on the Items screen alone**, out of the pickers and reports. The code's one use was telling items apart
  in a long list, which is where it would have gone.
- **Renaming it to a barcode or an SKU.** Neither is asked for; a barcode belongs to a pack, not to a warehouse item,
  and nothing in the business scans one yet.
