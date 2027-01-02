# TinapayanMMS — Project Guide & Build Plan

## At a glance

- **What it is:** the raw-materials stores (warehouse) system of Tinapayan Festival Bakeshoppe. Stock comes in from
  suppliers and goes out by issuance to the departments (production, the store, the kitchen…), not by sales: **receive**
  (stock up), a department hands in a paper slip, the warehouse types it in as a **material transfer** (stock down),
  and what goes back, to the supplier or to the shelf, is a **return** (ADR 0050). Around that: the item master with its units, suppliers and their
  catalogs, purchase orders and Reorder Stock, wastage, adjustments, count sheets and transfers, at any number of
  locations, kept by place (ADR 0049).
- **How it runs:** client and server (ADR 0002). **MMS Server**, an ASP.NET Core Windows service on the PC that holds
  PostgreSQL 19, is the only thing that touches the database. **The MMS app**, a .NET MAUI Blazor Hybrid window on .NET
  11 with Syncfusion Blazor screens, runs on every PC and reaches the server over HTTPS with a pinned certificate
  (ADR 0003). Everyone signs in with their own account (ADR 0004), and changes reach every PC live (ADR 0005).
- **Layers:** Domain, ApplicationCore (rules, repository interfaces, validators), Infrastructure (EF Core and Dapper,
  `StockPoster`), UseCases (the use cases, the wire's contract), Server, Client, Presentation (screen states), Components
  (the screens) and Maui (the window).
- **Stock** is counted, never valued (ADR 0025; what a material transfer takes out has a cost, ADR 0061), in each item's standard unit (ADR 0021), per item, location and
  sublocation, with no lots or expiry (ADR 0022, ADR 0049).
- **Status:** being built phase by phase; the build plan (`docs/plan/build-plan.md`) says what's done. This guide
  describes the app as it's designed; where something isn't built yet, the build plan's phase table says so.

### Where the detail is

- This file: the tech stack, the solution, the domain model, the architecture and the conventions.
- `docs/plan/`: the build plan with its dated log and open items (`build-plan.md`), the window's design notes
  (`maui-app.md`), MMS Server's (`server.md`), and each main screen's as it's built.
- `docs/adr/`: why it's built as it is, one record per decision (`docs/adr/README.md` lists them).
- `docs/user-manual.md` for the staff, `docs/developer-manual.md` for developers.
- TinapayanRMS (`../TinapayanRMS`) is the reference for the conventions, the screens' machinery and the window;
  TinapayanHub (`C:\Users\infotech\Codes\SideProjects\TinapayanHub`, an inFlow-style app) for locations, units, count
  sheets, purchasing and accounts; TinapayanBMS for the stock procedure (SOP-PRD-001) MMS takes over (ADR 0019).

## Tech Stack

- **C# 15 / .NET 11**, the SDK pinned to 11.0.100 in `../global.json`; runtime async on (`../Directory.Build.props`).
- **The app:** .NET MAUI Blazor Hybrid (`net11.0-windows10.0.19041.0`), Syncfusion Blazor 36.1.32 on Tailwind 3.4's
  lite theme recoloured to Catppuccin Latte with a Mauve accent on white cards (ADR 0066), System.Reactive 7 and DynamicData for the screens'
  loads and lists, `Microsoft.AspNetCore.SignalR.Client` for the live changes.
- **The server:** ASP.NET Core minimal APIs and SignalR on Kestrel (HTTPS only, port 5292), run as a Windows service
  (`Microsoft.Extensions.Hosting.WindowsServices`).
- **Data:** PostgreSQL 19; EF Core 11 with Npgsql and EFCore.NamingConventions for writes, Dapper for reads; a compiled
  model (ADR 0009). FluentValidation, Serilog.
- **Tests:** TUnit 1.96.0 on Microsoft.Testing.Platform, AwesomeAssertions, Respawn, CsCheck, bUnit, Playwright,
  `Microsoft.AspNetCore.TestHost`. Nothing is mocked but what only a window has.
- **Build:** `.slnx`, Central Package Management with transitive pinning (`../Directory.Packages.props`, which the
  business's four apps share), `AnalysisLevel` `latest-recommended`, warnings as errors before a push, BannedApiAnalyzers
  (`../BannedSymbols.txt`).
- **Installer:** `TinapayanMMS-Setup.exe`, a terminal program of our own (.NET 11, NativeAOT, Spectre.Console) that
  installs what a PC lacks and puts everything back on a failure, a cancel or a power cut, the business's database included
  (ADR 0031). No WiX.

## Solution Structure

```
TinapayanMMS.slnx
src/
  TinapayanMMS.Domain           — entities and enums; no dependencies
  TinapayanMMS.ApplicationCore  — *Rules, repository interfaces, validators (BusinessRuleException and Failure are `../Shared/src/Tinapayan.Shared.Core`'s, ADR 0033, 0035)
  TinapayanMMS.Infrastructure   — the DbContext and its factory, Configurations/, Repositories/, Queries/ (Dapper), Services/ (StockPoster, FormNumbers, backups), Migrations/, CompiledModels/
  TinapayanMMS.UseCases         — one folder per area: the I*Queries and I*Editor interfaces and their records (public), their implementations (internal), AddTinapayanMMSUseCases
  TinapayanMMS.Server           — MMS Server: Program, Endpoints/ (one file per area), sessions and rights, ChangesHub, the certificate, the Windows service
  TinapayanMMS.Client           — the use cases over HTTPS (one *Client per interface), the pinned certificate, the session, ChangeFeedClient
  TinapayanMMS.Presentation     — screen states: one folder per screen, Shared/, Trees/, App/, over `../Shared/src/Tinapayan.Shared.Presentation` (ADR 0035)
  TinapayanMMS.Components       — the screens (Razor class library): Layout/, Pages/<Screen>/, Shared/, Printing/, Vim/, wwwroot/, ServiceRegistration
  TinapayanMMS.Maui             — the window: MauiProgram, App, MainPage, Platforms/Windows, wwwroot/index.html
installer/
  TinapayanMMS.Setup            — TinapayanMMS-Setup.exe (NativeAOT), over the business's one setup (../Shared/src/Tinapayan.Shared.Setup and .Terminal, ADR 0034): TinapayanMMSApp, SetupFlow, SetupPlanRules, InstallPlanRules, StepFactory, Questions, SetupRun, Servers/ (MMS Server found, checked and set up)
tests/
  TinapayanMMS.ApplicationCore.Tests · Infrastructure.Tests · UseCases.Tests · Server.Tests · Presentation.Tests ·
  Components.Tests (Architecture/) · Setup.Tests · Tests.Common (fixtures)
```

**Each folder is its own namespace, and files are grouped by kind, a screen's by screen.**

## Domain Model

Tables are snake_case; decimals `numeric(18,4)` by convention, unit factors `numeric(18,6)`; entities are `sealed`
with an `int Id`. Editable records carry `UpdatedAt`, which a form's Save sends back and `SavedVersionRules` checks (ADR 0012), and who created
and last changed them and when.

### Accounts (ADR 0004)

- **`User`**: user name (unique ignoring case), full name, PBKDF2-SHA256 password hash with its salt and iterations,
  administrator, active, default location. At least one active administrator always remains.
- **`UserAccessRight`**: a user's View and Edit for an area: Items, Suppliers, PurchaseOrders, Receiving,
  MaterialTransfers, Returns, StockControl, Reports, Settings. Edit brings View. A row kept under Requisitions or
  Releases reads as MaterialTransfers (`AccessAreaConverter`, ADR 0050), and a user's rows for one area count together. There's no Approve: nothing waits
  for an approval (ADR 0041).
- **`UserSession`**: a session's token (hashed), user, PC name, started, last seen, ends.
- **`SecuritySettings`** (one row): session hours, auto-lock minutes.

### Reference data

- **`UnitOfMeasure`**: name and abbreviation, each unique ignoring case.
- **`ItemCategory`**: name, unique ignoring case.
- **`Item`**: name (unique), description, category (ADR 0046: an item is named, not coded), inventory type, Stocked or
  Non-stocked (ADR 0047: a non-stocked item is purchased and transferred for the record, no stock of it kept); the standard unit, and the purchasing and issuing
  units with their factors, and which of them it's counted in (below); reorder point and reorder quantity (standard units); preferred supplier and last
  supplier (set by receiving); default location and sublocation; remarks; active;
  TinapayanRMS's raw material id (unique when set, ADR 0020). **`ItemUnitChange`**: each change of its standard unit with
  the conversion asked, who made it and when (ADR 0044).
- **`Supplier`**: name (unique), contact person, phone, email, address, TIN, terms, lead time in days, the taxing scheme
  its orders start with (ADR 0042), remarks, active.
  **`SupplierItem`**: a supplier's catalog entry for an item, unique per pair: their last price, what was
  paid for one of the item's purchasing unit (its standard unit with none), any VAT in it, before discount, and the day it came at it.
  Goods coming in on a purchase order write it, from the supplier's latest delivery, and it follows their corrections (ADR 0053). Nothing
  else writes it but the Supplier Catalogs import, and an item's save only rescales the prices to another purchasing unit (ADR 0052).
- **`Location`** ("Warehouse" seeded, as the default, and put back by a master reset, ADR 0028) with its address, and
  **`Sublocation`** (suggestions per location; one typed on a line is added). Exactly one location is the business's
  default, and active. A location that holds stock can't be taken out of use; one nothing refers to can be deleted. A
  new form starts at the user's own default location (My Account), else the business's (inFlow's personal default ahead of
  the system's).
- **`Department`**: name (unique ignoring case), active (ADR 0026): who asks for stock. None seeded. One a form names
  can't be deleted, only taken out of use.
- **`TaxingScheme`**: name (unique ignoring case), the tax's name, one rate, active (ADR 0042): what a purchase order is
  taxed at, on every line. "VAT" (12%) and "No Tax" (0%) seeded, and put back by a master reset. One a supplier or an
  order names can't be deleted, only taken out of use.
- **`FormSeries`**: a form's series, year and next number (ADR 0024). **`StoresSettings`**: date style, whether stock
  may go below 0, and whether a purchase order's Receive tab, a return's lines and an item's Storage have a Sublocation
  column (not, to start with). **`PrintSettings`**.

### Units (ADR 0021)

- Every item has a **standard unit**, which stock is kept in. Once the item has stock or is on a form it changes only with
  a conversion, how many of the new unit one of the old is, which every figure kept in it is multiplied by, and only when
  every one comes out exact (ADR 0044). Its net weight is worked out for one of the new unit, its dimensions cleared. A
  draft's line in the old unit takes the new one; an order's keeps it at the factor it was converted to; a stock form being typed in standard units as it's made is refused until typed again.
- A **purchasing unit** and an **issuing unit**, each optional with its factor (how many standard units one is:
  1 sack = 25 kg). Blank is the standard unit, factor 1.
- A form's line starts in its kind's unit (purchasing for purchase orders and what comes in on them;
  issuing for material transfers; standard for returns and the rest, but a count's, below) and can switch to any of the item's units.
  It keeps its unit, its factor as it was, the quantity typed, and its standard quantity, rounded to 4 decimals
  `AwayFromZero`.
- A **counting unit** (ADR 0060), `Item.CountsIn`: which of its three it's counted in. A count sheet's line has how many of it were
  Counted and what was Loose, in the standard unit, at the factor it had as the line was added; Stock on Hand says stock the same way.

### Stock (ADR 0022, ADR 0049)

- **There are no lots and no expiry** (ADR 0049, which superseded ADR 0023): stock is an item's quantity at a place.
- **`StockLevel`**: the quantity of an item at a location and sublocation (`''` for none), one per place, the
  sublocation compared without case, standard units, never
  below 0 unless the business allows negative stock (Settings → Stock and Purchasing, off as a new business starts: ADR 0022's
  2026-12-19 amendment). The table doesn't check it; `StockPoster`, its only writer, does.
- **`StockMovement`**: append-only; when, type (Receipt, SupplierReturn, Release, StoresReturn, Wastage, Adjustment,
  Count, Transfer, Opening), item, quantity above 0, From place, To place, department (ADR 0026), the form's type,
  id and number, user, remarks.
- **`StockPoster`** is the only writer of both (Stock Posting, below).
- **An item's Storage table** (ADR 0048), a place a row and six empty rows, is typed into: the item's save posts each
  place's change from what the table showed as one ADJ adjustment, straight to its place.
- **A non-stocked item** (ADR 0047) has no stock of its own making: its received and transferred lines are marked
  `BringsStock` false and post no movement; an adjustment's increase and the opening stock refuse it; Reorder Stock and
  Low Stock leave it out. Its
  type changes at any time, a received line keeping what it was saved as; stock it held as a stocked item stays until
  it's counted or adjusted away.

### Forms (ADR 0024)

Numbered `XX-YYYY-####` without gaps as they're first saved or posted (as the table says); a draft of a Stock Control form
takes no number, and one posted never changes, but a count sheet, which is reopened (ADR 0065). A material transfer and a return are drafts settled by Transfer and
Return, locked until Reopen (ADR 0050).

| Form | Series | Steps | Stock |
|---|---|---|---|
| `PurchaseOrder` | PO | Open (stored Placed) at its first save, numbered (ADR 0041), and edited at every step but Cancelled (Reopen opens a cancelled one again, as inFlow does), a line goods came in on keeping its item and unit and ordering no less than came, a completed one with more to come open again, its received lines taking its supplier and prices, which takes Receiving's Edit right too (ADR 0043) → Partly Received (reading All received once everything has come) → Completed, only by Complete Order: Received when nothing is still to come, else asking why (stored ClosedShort); a completed order reopened (Edit) takes goods again, what came staying received and in stock, its lines nothing came in on changing freely (ADR 0043, 0045); Cancelled before anything comes in; an administrator may delete one at any step before anything comes in (ADR 0027). Received into a location, with the supplier's reference; each line a discount (% or off each unit), the order's tax rate its taxing scheme's at each save until goods come in or it's completed, then kept until another scheme is picked, on top of its prices or in them already, one for the whole order (ADR 0027, 0041, 0042, 0043, 0051) | its tabs', below |
| `ReceivedLine` | the order's | Not a form of its own: a row on an open purchase order's Receive tab, under the order's number (ADR 0045), the only way goods come in from a supplier. Its order line, quantity in any of the item's units, place, the day it came (never one still to come, by the server's clock) and the supplier's DR; priced at its order line's price after discount, more than is still to come accepted after a warning (ADR 0027). Save settles the tab against what's stored: a row added posts it, a row changed posts the difference (or reverses and posts again where its item or place changed), a row taken off reverses it; a row can't drop under what has gone back of it on a return (ADR 0050), and stock that has gone can't be taken back | + Receipt, − Receipt to correct |
| `MaterialTransfer` | MT | A department's slip (ADR 0050): the department, date, the location its lines start at, who received it. Numbered on its first Save, a Draft moving no stock; **Transfer** saves it, posts each line's difference from what it last moved, and locks it (Transferred); **Reopen** (Edit, asks first) unlocks it and moves nothing; Delete only while nothing ever moved. Each `IssuedLine`: item, quantity in any of its units (the issuing unit to start with) and place, on the slip's date (ADR 0062), with what was last settled beside what's typed (`SettledLines`); a line taken off a reopened one kept, flagged, until the next Transfer undoes it; never lowered under what has come back of it; its unit cost the last price paid, set by Transfer and kept from then on (ADR 0061) | − Release, + Release to correct |
| `StockReturn` | RTN | To a supplier or to storage (ADR 0050), one supplier or one department, settled as a material transfer is: Draft → Return (locks, Returned) → Reopen. Each `StockReturnLine` takes back a received line of the supplier's orders, or a transferred line of the department's, in standard units, from or to a place, with a day and a reason; never more than came on the line less what other returns took, nor more than its place has; the orders or transfers it takes from locked in id order as it saves. A return to supplier recounts the order lines' ReturnedStandardQuantity; once something has gone back, a received row can't drop under it and the order keeps its supplier | − SupplierReturn or + StoresReturn, reversed to correct |
| `Wastage` | WR | Draft → Posted (numbered as it's posted, StockControl Edit; ADR 0041). One Submitted from before is a draft, one Declined stays so; each line an item at a place, with its reason: Expired, Damaged, Spoiled, Spilled, Pests or Other | − Wastage on posting |
| `StockAdjustment` | ADJ | Draft → Posted, as wastage is; each line On Hand, New Qty and Difference, Before kept as it was on posting; a line may name a place the item isn't at yet (found or opening stock), bringing stock in | ± Adjustment |
| `CountSheet` | CS | Counting (numbered on its first save) → Completed (StockControl Edit) or Cancelled; its lines typed or brought by location, one per item at a place, each with its snapshot as it's added (ADR 0064); its Date Completed typed, today if blank; reopened once completed or cancelled, the next Complete posting only what changed (ADR 0065); printed blind or with the system quantity | ± Count: counted (its packs at their factor, and what's loose: ADR 0060) less the snapshot, a line left uncounted moving nothing |
| `StockTransfer` | ST | Draft → Posted (numbered); From and To places above the table seed its lines; Add by Location brings every item at the From place | Transfer |

## Syncfusion UI Framework

A Syncfusion Blazor component wherever one fits (ADR 0007); the app's own `TextField`, `NumberField`, `PickField`,
`LineGrid` and `FolderTree` for what the screens type into, as TinapayanRMS's. `LineGrid` draws the reports too.
Tailwind 3.4 lite, light, recoloured to
Catppuccin Latte in the shared `base.css`, its text the theme's own darker grays
(the repository's [ADR 0023](../docs/adr/0023-darker-text.md)), its white cards on a light grey page and
the datagrids as they were (ADR 0066) too, with a Mauve accent in `app.css`. The screens' font is Inter, shipped with
the app (`wwwroot/fonts`, set in `app.css`) where the siblings keep Segoe UI; the printed pages keep Segoe UI. Icons are Bootstrap Icons, named by `AppIcon`. The page loads the
scripts of only the components listed in `syncfusion.js`, and the theme's rules for only those its packages have
(`syncfusion.css`, which the build makes: the repository's `../docs/adr/0018-only-the-styles-an-app-can-use.md`).

## Application Architecture

- **A screen is a Blazor page over its state.** The page inherits `ScreenBase<TState>`, which runs the state's load
  each time the page opens, shows its messages as toasts, answers its confirmations with a dialog, and redraws when it
  changes. Record screens have an address per record (`/items/42`); each record view (`RecordViewState`, TinapayanRMS's)
  opens a record in the window's tab showing (ADR 0058), with its own undo, beside a list of folders (`FolderTree`) where records are
  named in place, filed by drag or Move To with Undo, and opened by a click.
- **A screen's state is a plain class, with no MVVM library** (ADR 0011): `ObservableState`, `ScreenCommand`,
  `Interaction`, `Derived<T>`; Rx for `LoadLatest`, the live changes and the cross-screen requests.
- **Each record screen is a draft, a form and a view** (ADR 0010). The form edits the draft; the use case saves it.
- **A failure never escapes a screen.** Rules throw `BusinessRuleException`; a screen state runs an action in
  `RunSafelyAsync`, a load in `LoadSafelyAsync`, a pick-driven load through `LoadLatest`.
- **Rights:** the server checks every call against the signed-in user; the screens grey out what the user can't do.

## Client and Server

- **The use cases are the contract** (ADR 0002, ADR 0010). Each interface is implemented on the server (internal to
  UseCases) and in Client over HTTPS. Endpoints are `/api/v1/<area>/...`, JSON with source-generated
  `System.Text.Json`. Failures cross as 422 (`BusinessRuleException`), 409 (stale save), 401 (no session) and 403 (no
  right), and come back as the same exceptions.
- **The app and the server are of one version** (ADR 0002): each request says the app's, and the server refuses any but
  its own, naming the PC to update. The business's other apps, which come with their keys, aren't asked.
- **Sessions**: a sign-in gives a token, sent with every call, kept hashed by the server. An idle app locks and asks for
  the password again.
- **The certificate**: self-signed, made at setup, its fingerprint pinned by each PC (ADR 0003); setup checks it and
  offers to pin it as it installs a workstation.
- **Finding the server**: MMS Server answers setup's question on UDP 5292 on the business's network (ADR 0030); trust still
  comes from the fingerprint.
- **Live changes**: `ChangesHub` (`/hubs/changes`) tells every signed-in app what changed; the screens reload it.
- **The database is updated by the server** as it starts, after a Before-update backup; setup does it first
  (`--update-database`) and puts it back if the update fails (ADR 0031).
- `docs/plan/server.md` has the rest.

## Stock Posting

- **Every stock change goes through `StockPoster`**, inside the transaction of the use case that saves the form: it
  locks the items' rows `FOR UPDATE` in id order, applies each posting to the levels (From less, To more), refuses any
  level below 0 naming the item and place unless the business allows negative stock (read in the same transaction),
  writes the movements, remembers new sublocations, and publishes the change. A movement's own figure stays above 0
  whatever the setting.
- **Where negative stock is allowed**, a place at 0 is still something to pick, so a material transfer can take from the
  place whose receipt isn't typed in yet, and the form warns which place goes below 0 (`StockRules.BelowZeroWarning`)
  before it posts: a material transfer's Transfer (counting only the difference from what it last moved), and the
  adjustment, wastage, count and stock transfer forms. The warning is the
  screens' courtesy; the check is the server's, as with the rights.
- **A material transfer's line starts at a place** (`MaterialTransferForm`): the place in the transfer's location with the most
  of it, else the item's default place, else the place with the most anywhere; each place is listed with what's there.
- **Reorder Stock** lists the stocked items whose on hand plus what's on order
  is at or below the reorder point; it suggests the reorder quantity in purchasing units, rounded up, from the preferred
  supplier or else the last, and makes one open purchase order per supplier.
- **A count sheet posts the counted quantity less its snapshot**, what was on hand as the line was added (ADR 0064), so issuing can go on while it's counted.

## Development Environment

- **The machine:** the .NET 11 SDK (11.0.100) with the `maui-windows` workload, PostgreSQL 19 (`postgresql-x64-19`,
  `localhost:5432`), `dotnet-ef` 11 as a global tool, Edge, and the `SYNCFUSION_LICENSE_KEY` user environment variable.
- **The databases:** the dev database `tinapayanmms` (an installed server's is `tinapayan`, which the business's apps share: the
  repository's [ADR 0004](../docs/adr/0004-the-data-moves-into-one-database.md)), reached by the `tinapayanmms` role whose password is in the
  developer's `pgpass.conf`; each database test project its own `tinapayanmms_test_<project>`.
- **Done** means: the solution builds with no warnings, every test passes, any new migration applies cleanly, and the
  manuals say what changed (CLAUDE.md).
- **Migrations come only from `dotnet ef migrations add`**; the compiled model is regenerated after every model change.
- **No Docker.**

## Build Plan

The phases, their status, the dated log and the open items are in `docs/plan/build-plan.md`.

## Conventions

1. **Guides are present tense.** PLAN.md and `docs/plan` describe the app as it is (or, for what isn't built, as it's
   designed); history goes to the build plan's dated log.
2. **The user manual is for the staff**: what each screen does now, labels in **bold** as the screen shows them, no
   code names, no currency symbol. It's updated in the same change as what it describes.
3. **The developer manual follows the code**, updated in the same change. PLAN.md wins where they disagree.
4. **Comments say what and why**, in the present tense, with no dates and no account of who asked.
5. **The layers are fixed** (ADR 0010, `LayerTests`). Domain has no dependencies; rules live in ApplicationCore; I/O in
   Infrastructure; the screens reach the data only through the use cases.
6. **Screen state is plain `ObservableState` classes.** No MVVM toolkit.
7. **One folder is one namespace**, files grouped by kind.
8. **Components:** a Syncfusion component where one fits; typed input through the app's own fields; a new Syncfusion
   component added to `syncfusion.js`.
9. **Quantities** show in their unit to 2 decimals (`N2`) and keep what was typed, to 4 places; a standard quantity is
   stored to 4 decimals. **Prices** show to 2 decimals, no currency symbol.
10. **Names are stored trimmed**, since the case-insensitive collation counts a trailing space.
11. **Decimal precision:** full precision until stored; `numeric(18,4)` by convention, set once in
    `ConfigureConventions`, unit factors `numeric(18,6)`. A double never becomes a decimal, and nothing below the
    screens holds a double (`DecimalNumbersTests`). Every rounding names its `MidpointRounding` (`RoundingModeTests`).
    Test data with decimals goes in a `[MethodDataSource]` method as `m` literals.
12. **Rules throw `BusinessRuleException`**, in words the staff understand.
13. **Modern C# 15 / .NET 11**: primary constructors, collection expressions, `sealed` by default, file-scoped
    namespaces.
14. **Reads through Dapper, writes through EF Core.** `Columns.Of<T>` lists a table's columns; SQL is snake_case.
15. **Times are local**, stored as `timestamp without time zone`, from an injectable `TimeProvider`; dates are
    `DateOnly`.
16. **Correctness and clarity come before brevity.**
