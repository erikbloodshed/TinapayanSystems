# TinapayanSMS — Project Guide & Build Plan

The Sales Order Management System for Tinapayan Festival Bakeshoppe: customers with their own prices, products, sales orders with Philippine VAT, discounts, the Senior Citizen and PWD discount and expanded withholding tax, and reports. Confirmed orders go on to Production in TinapayanBMS over the shop's LAN.

## At a glance

- **What it is**: a Windows desktop app on .NET 11 over PostgreSQL through EF Core, started on 2026-12-07 at the user's request, in a folder of its own beside `../TinapayanRMS` and `../TinapayanBMS`. Its window is a .NET MAUI Blazor Hybrid one with Syncfusion Blazor, built as TinapayanRMS's is; its plumbing (the window, sign-in, the database updating itself, backups, record views with undo, Find, the Vim keys, the MSI and its scripts) was taken from TinapayanBMS, which took it from RMS.
- **What it keeps**: its own database, `tinapayansms`, shared by every PC running it: the customers and their prices, the products, the sales orders, the sales settings, the print settings and the password.
- **How BMS gets the orders**: TinapayanBMS **pulls** them from TinapayanSMS's **Sales Order API** (`src/TinapayanSMS.SalesOrderApi`), a read-only HTTP API on port 5291, as TinapayanBMS already pulls recipes from TinapayanRMS's Recipe API on 5290. SMS never calls BMS.
- **Status**: the core and the link to BMS are done (2026-12-07). What comes next is in Open items.

## Decisions

The user's request (2026-12-07): "Using TinapayanRMS as project reference, let's create a Sales Order Management System, this project will supplement the project TinapayanBMS and will be able to communicate with it via LAN. Some preliminary features are Customer Management, Product Management, Reports. Additional features such as prices applied by customer, entering of SO with corresponding taxes and discounts such as senior and/or withholding taxes."

Their choices, over the alternatives offered:

- **The link: an SMS API that BMS pulls from**, over SMS pushing orders into BMS, or the two apps sharing a database. As RMS's Recipe API: read-only, a key over the LAN, this PC only without one. BMS takes each confirmed order into its Order Register as a Sales Order, from a store named TinapayanSMS.
- **Products: SMS's own catalog**, with an optional TinapayanRMS product id per product (what Production makes it as), over reading RMS's products. A product with no RMS id is sold but not made (a drink bought in).
- **Taxes, the defaults offered**:
  - prices include 12% VAT (a product can be non-VATable);
  - a Senior Citizen's or PWD's line is VAT-exempt, then 20% off the price without VAT, on the lines marked only, with the card's kind, name and ID number on the order; it takes no other discount;
  - expanded withholding tax is the customer's rate (1% for goods, at most 15%) on the sale net of VAT, deducted from the amount due, not from the sale, and editable on the order;
  - a % discount per line, and one for the order, taken one after the other;
  - a customer's VAT treatment: Regular, Zero-rated or Exempt.
- **Scope: the core with RMS's shell**: the MAUI Blazor Hybrid window, sign-in, the database migrating itself and backups; Customers, Products, Sales Orders, Reports and the LAN API. The MSI, CI, the Vim keys and printing came with the shell and build, but were left for later to finish for SMS.

Decisions made in the build:

- **An order is fixed once confirmed** (but its notes); a mistake is a cancellation with its reason and a copy. So what BMS took never changes under it but by a cancellation.
- **Numbers on confirming**, `SO-YYYY-####` from `form_series` under `SELECT … FOR UPDATE`, so drafts take none and the numbers run without gaps.
- **Every figure to the centavo per line**, half away from zero, the order's totals their sums: the lines add up exactly, as an invoice must.
- **An order keeps its own copy** of its rates, prices and figures, and of its customer's name, TIN and address and each product's code, name and RMS id, so a later change elsewhere changes no saved order.
- **A new product's code comes from its category's code format** (2026-12-08, the user's choices): set in Settings → Products, and asked for when a category is typed on a product; numbered from 1 (`BRD-0001`), the next after the highest code of that form, so a deleted last one's number is taken again; only a new product, whose code isn't typed over, follows its category, as a saved one's code is on its orders and in BMS. A product holds its category by name, so the API and BMS are unchanged.
- **BMS keeps where it got to per PC** (its view state), and asks again from 5 minutes before, upserting by SO number, since two PCs can commit out of order. An order BMS has answered is never changed by a later change in SMS; BMS names it for a person instead.

## Tech stack

- .NET 11 (SDK 11.0.100 in `global.json`), C#, MAUI Blazor Hybrid (Windows), Syncfusion Blazor 35.2.12 (Fluent 2, recoloured to Catppuccin Latte Sky).
- EF Core 11 with Npgsql, snake_case names, a compiled model; PostgreSQL 19 locally.
- ASP.NET Core minimal APIs for the Sales Order API, as a Windows service.
- Serilog, TUnit, AwesomeAssertions, Respawn, bUnit, Playwright (headless Edge).

## Solution structure

See the developer manual's "The solution", whose References column `LayerTests` holds the projects to. In short: `Domain`, `ApplicationCore`, `Infrastructure`, `SalesOrderApi` (on Infrastructure only, nothing of the screens), `Presentation`, `Components`, `Maui`; a test project for each but Domain and Maui, `SalesOrderApi.Tests` and `PageScripts.Tests` among them, and `Tests.Common`.

## Domain model

- **Customer**: code and name (each unique), kind (Business, Individual), TIN, business style, address, contact person, phone, email, VAT treatment (Regular, ZeroRated, Exempt), withholding tax % (0–15), payment terms (days), credit limit, SC/PWD card (kind and ID number), active, notes; **CustomerPrice**: one price per product, with VAT as the list price is.
- **Product**: code and name (each unique), category (its folder, a ProductCategory's name), unit, list price (with VAT when VATable), VATable, active, TinapayanRMS product id, notes.
- **ProductCategory**: name (unique), code format (a run of # where the number goes, `BRD-####`; none for codes typed). Every product's category is one; Settings → Products edits them.
- **SalesOrder**: number (null while a draft), status (Draft, Confirmed, Completed, Cancelled), order date, needed on and at, fulfillment (Pickup, Delivery) and delivery address, the customer (id and a snapshot of name, TIN, address), their reference, the VAT treatment and rates (VAT %, SC/PWD %, EWT %, order discount %), the SC/PWD card (kind, name, ID number), payment terms, notes, the stamps (created, changed, confirmed, completed, cancelled with its reason), the totals (gross, discount, less VAT, SC/PWD discount, total, VATable, VAT, exempt, zero-rated, withholding, amount due), version (`xmin`); **SalesOrderLine**: sort order, the product (id and a snapshot of code, name, unit, VATable, RMS id), quantity, unit price, discount %, SC/PWD, amount.
- **SalesSettings** (one row): VAT % (12) and SC/PWD discount % (20), which a new order starts from.
- **FormSeries**: the next number of each series and year (`SO`).
- **AccessSettings**, **PrintSettings**: TinapayanBMS's.

## Application architecture

As TinapayanBMS's (the developer manual's "Architecture"): static `*Rules` classes in ApplicationCore, a repository per aggregate making its own short-lived context, screen states in Presentation as RMS has them, and `ServiceRegistration` the composition root. `SalesOrderRules` is the only place an order is worked out; the repository works it out again as it saves.

## Build plan

### Log

- **2026-12-07: the core.** The solution made from TinapayanBMS's shell, its BMS screens taken out; the domain model, migration and compiled model; `SalesOrderRules` with its tests; Customers, Products, Sales Orders, Reports and Settings → Sales; the shop's test data (`AddShopAsync`).
- **2026-12-07: the link to TinapayanBMS.** The Sales Order API (status, sales orders changed since, one by number, products), read-only, with the key, and its tests; in TinapayanBMS, `SmsOrderClient`, `SmsOrderImport` run by its sync, and Settings → Sales Order API, with their tests.
- **2026-12-07: the Sales Order API in the MSI**, as TinapayanRMS's Recipe API is: an optional feature installing it as the Windows service `TinapayanSMSSalesOrderApi` with its firewall rule; `Setup-SalesOrderApi.ps1`, `New-DatabaseReader.ps1` and `Uninstall-SalesOrderApi.ps1`; the administrator's scripts in `Program Files\TinapayanSMS\Scripts`. Also fixed: `Undo-Update.ps1` named TinapayanBMS's upgrade code, so its `-Msi` would have uninstalled TinapayanBMS; and the MSI's description and shortcuts carried BMS's.
- **2026-12-07: the app and CI on PostgreSQL 19**, as TinapayanBMS's commit 50223ae did: `TinapayanSMSDbContext.Configure` sets `SetPostgresVersion(19, 0)`, so Npgsql writes its SQL for 19; `.github/workflows/build.yml` installs EDB's 19.0-3 binaries into `C:\Program Files\PostgreSQL\19` in 18.7's place; `PostgresTools`' comments and the developer manual say 19. No migration.
- **2026-12-07: a first round of improvements** (the user: "focus on the improvement of this codebase first"; what BMS and RMS would need goes in their build plans as notes). Fixed:
  - **A draft took a number** as it was first saved, against the decision above, so a deleted draft left a gap in the SO numbers. Now `number` is null while a draft (migration `DraftsTakeNoNumber`, with `ck_sales_orders_number` holding every other order to one), and the save that confirms an order takes the next of its year. The screens call a draft "Draft for *customer*". A draft saved before keeps the number it took.
  - **The By Day report's SC/PWD column** added up all the VAT taken off, so a VAT-exempt or zero-rated buyer's showed as a Senior Citizen's discount. It's now two columns, **Less VAT** and **SC/PWD Discount**; By Product has **Less VAT** apart from its discounts. The order's totals read **Less VAT** rather than "Less VAT (SC/PWD)".
  - **Reports' Today, This Month and Last Month** dropped their run's task (`ScreenCommand.Of` given a task-returning lambda). `ScreenCommand` now has an `Of(Func<Task>)` that is obsolete as an error, so such a use no longer builds; a note in BMS's PLAN.md and RMS's build plan says to add the same.
  - **Export** named the workbook for the dates in the boxes, not the period its tables were run for.

  New tests: `SalesReportsTests`, `RecordRulesTests`, `ProductPersistenceTests` and `ReportsStateTests`; the four backup and updater tests that waited for a second migration now run.
- **2026-12-08: a second round** (the user: "commit and push it, then continue"). Fixed:
  - **The blank customer the Customers screen opens on offered C-0001** whatever customers there were, being made before the list was read, so saving a new customer typed into it was refused as another's code. Untouched, it takes the next code once the list is read (`CustomerForm.EndLoad`).
  - **An empty LineGrid's words** were a row whose cell spanned 99 columns, so the fixed table layout made 99 and left a column with no set width (an order's Product) a pixel wide. They're the table's caption now. A note in BMS's PLAN.md and RMS's build plan says their LineGrid has the same.
  - **A sales order's lines** cut their headings short and, in a window narrower than the screen, squashed the product's name under the quantity; its discounts and taxes card left its fields a few pixels wide. The lines' columns are sized (the product's name takes the rest) and scroll sideways where there isn't room, and the two cards under them wrap.
  - **BMS's words** in the Find button's tooltip ("a group, a mix or a plan"), the reason a closing Windows was given for the unsaved changes, and the Vim cheat sheet's `O`.

  Removed, unused: `MenuButton` (and with it `SfDropDownButton`'s script and the `Syncfusion.Blazor.SplitButtons` package), `ScreenReloads` (BMS's reload after a sync from RMS, which nothing here raises), and 220 rules of BMS's styles from `app.css`, `screens.css` and `print.css` (its packs, mixes, plans, receipts and labels). New tests: `CustomersStateTests` and `ProductsStateTests`.
- **2026-12-08: the manuals checked against the app.** The user manual said a customer's details were printed on their orders and invoices (nothing prints yet), that a cardholder's orders marked their lines for the discount (they take the card; each line is ticked), and that a customer's price was typed before Add (Add puts the line in at the list price). The developer manual named `Apply(order)` for `SalesOrderRules.WorkOut` and `PrintSettingsState` for `PrintingState`.
- **2026-12-08: an order's lines typed straight into their table** (the user: "I want Sales Order datagrid have an inline editing similar to how ingredients are entered to RMS sub-recipes"). The Product, Quantity and Add strip over the lines is gone: the lines' `LineGrid` has an add row (`SalesOrderForm.NewLine`), a product picked in a line's first cell (`SalesOrderLineRow.Pick`, at the customer's price, a quantity of 1 to start), lines dragged into order, Insert Line and the Insert key, and Remove Line, as RMS's Sub-Recipes' add-ins. A product picked again for a line prices it afresh and keeps its quantity; adding a product already on the order is a line of its own, where Add put it on the line it had. A line with no product isn't saved, and the order warns of it. The cells' handlers are made once per line (`RowHandlers`, copied from RMS), where they were lambdas made on every drawing.
- **2026-12-08: a customer's prices typed straight into their table** (the user: "do the same for customer prices"). The Product and Add strip over the prices is gone: an add row (`CustomerForm.NewPrice`), a product picked in a price's first cell (`CustomerPriceRow.Pick`) starting it at the list price, and Remove Price. There's no price to type until a product is picked, and a product another line prices isn't taken (`MayPrice`): that line is picked, and the form says so. The prices are listed by name and their order isn't kept, so there's no Insert Line or dragging. The strip's styles (`move-strip`, `plan-product`) went with it; the buttons under a table are `.line-buttons`, for both tables.
- **2026-12-08: Settings a dialog over the screen, as TinapayanRMS's** (the user: "i want the settings layout be similar to TinapayanRMS"; RMS's commit 5707640e). Settings was a screen with a strip of tabs over a page per tab under `/settings/`. It's now `SettingsDialog`, an `SfDialog` in the screen's area, over `SettingsSections`, its tabs listed down its left in RMS's order: **Sales**, **Printing**, **Keyboard**, **Security** and **Backups** (the Database tab, named as RMS names it). Only its ✕ or a move to another address closes it, not Esc, and nothing does while Backups is at work. As it closes the record views under it load again. While it's open the Vim keys' record commands don't reach the screen under it, `:print` and `:settings` don't open over each other, Ctrl+Z doesn't undo the form under it, and `gt`, `gT` and `/` keep to it. A restore reloads the page at its start. New tests: `SettingsDialogTests` and `SettingsSectionsTests`, with the activity bar's, the backup banner's, `RecordViewBase`'s, the Vim keys' and the page scripts' tests following.
- **2026-12-08: a new product's code from its category's code format** (the user: "when a user selected a category, the product code will automatically set its code with autoincrementing the last digits"). Categories have a table of their own, `product_categories` (migration `ProductCategories`), each with a code format; the products keep their category by name, a save adding one it names. Settings → Products (`ProductCategoriesState`, on RMS's `LookupTableState` and `LookupTable`) edits them, renaming a category's products with it and leaving a deleted one's uncategorized. A product's Category is a picker now (RMS's `CategoryPicker`), above Code (and, since, below Name): picking one gives a new product the next code of its format, and a name that isn't a category asks to add it with a format, offering one from its name (`COO-####`). The categories products were in before are added as the migration is applied (EF Core's seeding, `ProductCategoryBackfill`). New tests: `ProductCategoryRulesTests`, `ProductCategoryPersistenceTests`, `ProductCategoriesStateTests`, four in `ProductsStateTests` and one in `DatabaseUpdaterTests`. Then (the user: "the code in the new product be automatically be set the moment i selected a category"): a click in the list, Enter and the arrow keys already set it at once; a category's whole name typed, in any case, now picks it as it's typed (`CategoryPicker.Type`), where it waited for Enter, Tab or the picker being left. Part of a name still waits, so a new category's name never picks another on its way. Then (the user: the code "only appears if i leave"; "the name of the product should come first before the category"): the code was set at once, but the open list lay over the Code box until the picker was left. The list now closes once a whole name is typed (`PickField.CloseOnWholeName`), and shows beside each category the code it would give a new product (`ProductForm.CodeIfPicked`); the form runs Name, Category, Code. New test: `The_category_list_shows_the_code_each_would_give_a_new_product_only`. Left as it is: from a whole name with a space after it (the list already closed), Backspace opens the list again, as Syncfusion opens it after its filter; typing on, or leaving, closes it. Then (the user: "it does not show when i use keyboard tab"): Tab picks the category as the cursor leaves it, and the code landed in the Code box after the cursor did, which `TextField` never wrote into until it was left. It now does until the box is typed into (`TextField`'s `_typedInto`; `FieldTests.A_text_box_with_the_cursor_shows_a_change_from_elsewhere_until_its_typed_into`), and the rule in CLAUDE.md says so. Seen once in the window and not again in four tries: Shift+Tab back into Category, Ctrl+A, "pa", Tab left the category empty while the code became Pastries' PAS-001.

### Open items

- **A category picker holding a category, typed into with the start of its name and Enter, asks to add that text as a new category** (Cancel puts the category back): Enter on the item already picked passes nothing on, so the typed text is what's settled. It's in `PickField` and `CategoryPicker`, both RMS's, so RMS's Category pickers likely do the same; passing the same item on again would re-pick an order line's product too, which re-prices it.

- **Printing a sales order** (and an invoice): the print settings and the page printer are in place; the printout isn't.
- **An install of the MSI on a PC, end to end**: built and its tables checked, but not yet installed with the Sales Order API ticked and set up by `Setup-SalesOrderApi.ps1`.
- **CI**: on GitHub since the first push (a private repository, so its runs spend the account's minutes); Dependabot's first four pull requests passed it and wait to be merged or closed.
- **The Vim keys' `:print`**, once there's something to print.
- **Payments and balances**: what a customer has paid against their orders, and a credit limit checked against what's owed rather than one order.
- **The reports as Syncfusion grids.**
- **Several prices per customer**, by date or quantity, if the shop needs them.

## Conventions

As TinapayanRMS's and TinapayanBMS's (CLAUDE.md has them): migrations only from `dotnet ef migrations add`; the compiled model regenerated after a model change; decimals never from a double, and every rounding naming its `MidpointRounding`; a screen state at most 6 constructor dependencies and a Presentation file at most 700 lines; a change users can see updates the user manual, and one to what the developer manual describes updates it.
