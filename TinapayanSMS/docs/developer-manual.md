# TinapayanSMS — Developer Manual

How the code is put together and how to work on it. The design decisions and their reasons are in [PLAN.md](../PLAN.md); the app as users see it is in the [user manual](user-manual.md). TinapayanSMS is built as [TinapayanRMS](../../TinapayanRMS) and [TinapayanBMS](../../TinapayanBMS) are, and its window, sign-in, backups, record views and Vim keys are theirs: RMS's developer manual explains those shared parts at length, its "The UI layer" above all.

## Contents

1. [Prerequisites](#1-prerequisites)
2. [Getting started](#2-getting-started)
3. [The solution](#3-the-solution)
4. [Architecture](#4-architecture)
5. [Sales orders, taxes and discounts](#5-sales-orders-taxes-and-discounts)
6. [The Sales Order API and TinapayanBMS](#6-the-sales-order-api-and-tinapayanbms)
7. [Data access](#7-data-access)
8. [Testing](#8-testing)
9. [Common changes](#9-common-changes)
10. [Releasing](#10-releasing)

---

## 1. Prerequisites

- **Knowledge**: C#, Blazor components and Razor, EF Core, ASP.NET Core minimal APIs (the Sales Order API), PostgreSQL basics, and the BIR's rules for VAT, the Senior Citizen and PWD discount and expanded withholding tax as far as `SalesOrderRules` uses them.
- **Software**:
  - the .NET 11 SDK pinned in `../global.json` (11.0.100), with the .NET MAUI workload (`dotnet workload install maui-windows`);
  - PostgreSQL 19 on `localhost:5432`, with its `postgres` superuser in your `%APPDATA%\postgresql\pgpass.conf` for the setup script;
  - the `dotnet-ef` tool;
  - the `SYNCFUSION_LICENSE_KEY` user environment variable, which the app's build compiles in;
  - Microsoft Edge, which `Tinapayan.Shared.PageScripts.Tests` drives, and Node.js, which the `run-tinapayansms` skill drives the window with;
  - for the link to Production, a checkout of `../TinapayanBMS`.

## 2. Getting started

1. **The database**: `powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1` creates the `tinapayansms` role (`LOGIN CREATEDB`, a random password) and puts its password in your pgpass.conf. The app makes the `tinapayansms` database and applies the migrations itself the first time it opens (`DatabaseUpdater`).
2. **Build, test, run**:

| Task | Command |
|---|---|
| Build | `dotnet build TinapayanSMS.slnx` |
| Run the app | `dotnet run --project src/TinapayanSMS.Maui` |
| Run the Sales Order API | `dotnet run --project src/TinapayanSMS.SalesOrderApi`, then `curl http://localhost:5291/api/v1/status` |
| All tests | `dotnet test --solution TinapayanSMS.slnx` |
| The tests a change reaches | `pwsh -ExecutionPolicy Bypass -File scripts/Test-Changed.ps1` |
| One test class | `dotnet test --project tests/TinapayanSMS.ApplicationCore.Tests --treenode-filter "/*/*/SalesOrderRulesTests/*"` |
| Add a migration | `dotnet ef migrations add <Name>` (from `src/TinapayanSMS.Infrastructure`, or with `--project`) |
| Apply migrations | `dotnet ef database update` |
| Regenerate the compiled model | `dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanSMS.Infrastructure.CompiledModels` |
| Query the database | `& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h localhost -U tinapayansms -d "dbname=tinapayansms options=-csearch_path=sms"` |

**A change is done** when the solution builds with no warnings; every test passes; a new migration applies cleanly and the compiled model is regenerated; a screen it changed was checked in the app's window (the `run-tinapayansms` skill); and the user manual and this manual follow it.

## 3. The solution

| Project | Target | References | Contents |
|---|---|---|---|
| `src/TinapayanSMS.Domain` | `net11.0` | Nothing | `Entities/` (`Customer` with `CustomerPrice`, `Product`, `ProductCategory`, `SalesOrder` with `SalesOrderLine`, `SalesSettings`, `FormSeries`, `AccessSettings`, `PrintSettings`), `Enums/` |
| `src/TinapayanSMS.ApplicationCore` | `net11.0` | Domain, `Tinapayan.Shared.Core` | `Interfaces/` (the repositories), `Rules/` (`SalesOrderRules`, `SalesOrderStatusRules`, `CustomerRules`, `ProductRules`, `ProductCategoryRules`, `SalesSettingsRules`, `DateStyles`, `FormNumbers`, `BackupTexts` (the app's words for a backup it refuses, over the shared `BackupRules`), `SavedVersionRules`, `PrintRules`) |
| `src/TinapayanSMS.Infrastructure` | `net11.0` | ApplicationCore; EF Core on Npgsql | The DbContext pair, `DatabaseHost`, `ReadOnlyConnection` and `InstallationSettings` at the root; `Configurations/`, `Migrations/`, `CompiledModels/`, `Repositories/`, `Services/` |
| `src/TinapayanSMS.SalesOrderApi` | `net11.0`, an executable | Infrastructure; ASP.NET Core | The read-only Sales Order API on port 5291: `Program`, `SalesOrderApiHost`, `SalesOrderApiService`, `Contracts/`, `Endpoints/`, `salesorderapi.json` |
| `src/TinapayanSMS.Presentation` | `net11.0` | ApplicationCore; DynamicData, System.Reactive | The screens' states: `SalesOrders/` (with `SalesOrderPrintout`, what prints), `Customers/`, `Products/`, `Reports/`, `Settings/` (`SalesSettingsState`, `ProductCategoriesState` on RMS's `LookupTableState`, `KeyboardState`, `PrintingState`, `SecurityState`, `DatabaseBackupsState`), `App/` (`MainWindowState`, sign-in, backups, `QuickFindState`), `Trees/`, `Shared/` (RMS's `ScreenState`, `RecordViewState`, `RecordScreenState`, `ScreenCommand`, `TableRows`, `UndoHistory`, `RecordTabs` and the rest) |
| `src/TinapayanSMS.Components` | `net11.0`, a Razor class library | Presentation, Infrastructure; Syncfusion Blazor | The screens: `Pages/` (`SalesOrders/`, `Customers/`, `Products/`, `Reports/` with `SalesWorkbook` and `ProductionWorkbook`, `Settings/`), `Layout/`, `Shared/` (`RecordListCard`, `FolderTree`, `LineGrid`, the fields), `Vim/`, `Printing/`, `wwwroot/`; `ServiceRegistration` and `StartupTasks` at the root |
| `src/TinapayanSMS.Maui` | `net11.0-windows10.0.19041.0` | Components; .NET MAUI | The window, `appsettings.json` (linked by the API and Tests.Common) |
| `tests/TinapayanSMS.ApplicationCore.Tests` | `net11.0` | ApplicationCore | The rules, no database |
| `tests/TinapayanSMS.Infrastructure.Tests` | `net11.0` | Infrastructure, Tests.Common | `Persistence/`, `CompiledModels/`, `Services/` |
| `tests/TinapayanSMS.SalesOrderApi.Tests` | `net11.0` | SalesOrderApi, Tests.Common; TestHost | The API served in memory over its own database |
| `tests/TinapayanSMS.Presentation.Tests` | `net11.0` | Presentation, Tests.Common | The screen states, on their own database |
| `tests/TinapayanSMS.Components.Tests` | `net11.0` | Components, Tests.Common; bUnit | The components, the DI wiring and the architecture's rules, no database |
| `tests/TinapayanSMS.Tests.Common` | `net11.0` | Infrastructure; Respawn | `DatabaseFixtureBase`, `PersistenceTestBase` (with `AddBusinessAsync`), `InMemoryViewStateStore`, `TestClock` |

**Folders are namespaces**, grouped by kind. **Build settings** are in `../Directory.Build.props`, `tests/Directory.Build.props` and `../Directory.Packages.props` (every version, shared by the business's four apps). What's above the app's folder is the repository's, for all four: `../CLAUDE.md` and `../docs/adr/` say how, and `../scripts/Check-BeforePush.ps1` runs the affected tests of every app a change reaches, before a push; GitHub runs them all after it.

**Other files**: `scripts/` (`Setup-Database.ps1`, `Setup-SalesOrderApi.ps1`, `New-DatabaseReader.ps1`, `Reset-Password.ps1`, `Undo-Update.ps1`, `Uninstall-SalesOrderApi.ps1`, `Remove-TinapayanSMS.ps1` and `Test-Setup.ps1`, each the business's shared one in `../Shared/installer/scripts` for this app; `Test-Changed.ps1`, `Watch-Tests.ps1`, `Watch-App.ps1` (the window under `dotnet watch`, a saved screen shown in it within seconds, on `tinapayansms_watch`, a working copy of the dev database, which installing the app makes read-only), `Test-Window.ps1`, `Build-Installer.ps1`, `Install-`/`Uninstall-TinapayanSMS.ps1`), `installer/` (the setup's exe, `TinapayanSMS.Setup`, and `app.psd1`, what the shared scripts read this app's names from), `.claude/skills/run-tinapayansms` (the window's driver, on port 9224).

## 4. Architecture

### Layers

As TinapayanBMS's, without its Recipe API client: **Domain** (the entities), **ApplicationCore** (pure rules throwing `BusinessRuleException`, and the repository interfaces), **Infrastructure** (EF Core, the repositories, the view-state file), **Presentation** (the screens' states, no UI framework), **Components** (the Blazor pages and `ServiceRegistration`, the composition root), **Maui** (the window). **SalesOrderApi** sits on Infrastructure beside them, with nothing of the UI. `LayerTests` holds the references.

### The window, sign-in, backups

TinapayanRMS's and TinapayanBMS's, unchanged in how they work (RMS's developer manual: "Startup", "Signing in", "The app updates its own database", "Backups"):

- `MauiProgram` starts the log in `%LocalAppData%\TinapayanSMS\Maui\logs`, reads `appsettings.json`, `installation.ini` and the environment, registers the services (`ServiceRegistration.AddTinapayanSMS`) and starts `StartupTasks`, which makes the database ready (`DatabaseReadiness`: a Before-update backup, then the migrations) and takes the day's backup, hourly after.
- One password (`AccessSettings`, PBKDF2), `AppLock`, the auto-lock.
- `DatabaseBackups`, over the shared `PostgresBackups` (`../Shared/src/Tinapayan.Shared.Postgres`), with pg_dump and pg_restore into `%ProgramData%\TinapayanSMS\Backups`, private to the Windows user who uses the app, SYSTEM and the Administrators (`BackupFolder`: a backup holds the whole database, and restoring one runs whatever SQL it holds). A folder open to every Windows user, as the app made it until 2026-12-12, is closed by its owner's next backup, the files in it too; one another Windows user owns isn't used, even by an administrator, and says so. A backup is of the app's section of the database alone (the schema `sms`, which every connection names as its Search Path: the repository's `../docs/adr/0002-one-database-a-section-an-app.md`), and a restore swaps that section alone, in one transaction (`SwapInAsync`), so one cut short changes nothing and the business's other apps carry on. `RecoverInterruptedRestoreAsync` puts back what a restore by a version from before 2026-12-12 left when it was cut short. `AutomaticBackups` proves the newest weekly by restoring it into `<database>_sms_proving` and counting its customers, products and sales orders (`BackupProof`): only ever a backup the app recorded taking for this Windows user, with its SHA-256, in the view state (`TakenBackups`, key `backups-taken`), restored from a private copy that still matches it (`BackupRules.NotAsTakenText` otherwise), since nobody asks for that restore. A file dated more than a day ahead counts for nothing (`BackupRules.IsFutureDated`).
- **The activity bar**: Sales Orders (`sales-orders`, which `/` opens), Customers, Products, Reports, and Settings' gear at the foot, a `button` that opens its dialog over the screen (below).
- **Settings is a dialog over the screen**, as RMS's (its developer manual: "Settings is a dialog over the screen"; a screen with a page per tab under `/settings/` until 2026-12-08). It's the apps' own, shared, with an entry a page (the repository's [ADR 0013](../../docs/adr/0013-settings-in-groups.md) and [0024](../../docs/adr/0024-settings-entries-with-tabs.md)); this app's are in [SettingsPages](../src/TinapayanSMS.Components/Pages/Settings/SettingsPages.cs). [SettingsSections](../../Shared/src/Tinapayan.Shared.Components/Settings/SettingsSections.cs) says whether it's open and on which page; the gear, the backup reminder's Choose a Folder and `:settings` open it. [SettingsDialog](../../Shared/src/Tinapayan.Shared.Components/Settings/SettingsDialog.razor), drawn in `.app-screen` after `main`, is an `SfDialog` with `Target=".app-screen"`: it covers the screen only, so the title bar and the activity bar stay usable, and the sign-in panel covers it with the screen (`.app-screen` is `isolation: isolate`). `main` is `inert` while it's open. Its pages (Sales and Dates, Printing; Product Categories; Keyboard; Password and Lock, Backups, About) are buttons down its left under their groups, the one picked drawn beside them by `DynamicComponent` in a `ScreenErrorBoundary`; each is a `ScreenBase` with no `@page`. One that has something to save draws a `SettingsSaveBar` at its foot over its state (`SettingsFormState`, or `LookupTableState` for the table), which is what has it asked about before it's left. Its ✕ closes it, and so does a move to another address; Esc doesn't (`CloseOnEscape="false"`), and nothing does while an `IBusyWork` (Backups) is at work. As it closes, the record views under it load again (`RecordViewBase` subscribes with `SettingsSections.OnClosed`, which the dialog calls once it's drawn closed). A restore loads the page afresh at `""`. While it's open, `:w`, `:new`, `:delete` and `:e` don't reach the screen under it, `:print` and `:settings` won't open one dialog over the other, Ctrl+Z doesn't undo the form under it (`registerUndoKeys`), and `gt`, `gT` and `/` keep to it (`vim.js`). To add a page: RMS's developer manual, "Add a page to Settings".

### Screen states and record views

RMS's rules (CLAUDE.md, "UI work"). Customers, Products and Sales Orders are record views: a `RecordViewState<TForm>` (`CustomersState`, `ProductsState`, `SalesOrdersState`) with its list (a `FolderedRecordList`, drawn by `RecordListCard`) and a tab strip of forms (`CustomerForm`, `ProductForm`, `SalesOrderForm`, each a `RecordScreenState<TSnapshot>` with its own undo). A form keeps the `xmin` of the record it opened, and its Save is refused over a newer one (`SavedSinceException`). Each view is registered as `IOpenForms` too, so closing the window asks about every tab.

- **`SalesOrderForm`** is split in two files (`SalesOrderForm.Fields.cs` holds the bound fields) to stay under 700 lines. Every edit calls `WorkOut()`, which runs `SalesOrderRules` over the form as an order (`Build`) and sets `Totals`, each line's `Amount` and `Warnings`. `PickCustomer` brings the customer's VAT, withholding, terms, address and card, and reprices the lines (`ProductRules.PriceFor`: their price, else the list price). Its commands save the order as a status: `Confirm`, `Complete`, `CancelOrder` (asks the reason through `AskText`, answered by the page's `Prompts`).
- **The order's lines are typed straight into a `LineGrid`**, as RMS's Sub-Recipes type ingredients: `NewLine` makes the add row, a blank `SalesOrderLineRow` that joins `Lines` the moment it's typed into; `SalesOrderLineRow.Pick` takes a product picked in its first cell, with its code, name, unit, VAT and the customer's price (asked of the form, its `SalesOrderLineRow.IForm`). `Lines.CollectionChanged` works the order out again for a line the table adds, inserts (`InsertLineAsync`, the Insert key), or drags into place. A line with no product is left out of `Build`, so out of the save, and `Warnings` says so. The page's cell handlers are made once per line (`RowHandlers`, RMS's). `ProductChoices` is what a line's picker lists: the active products, and any no longer active a line has. A customer's prices are typed the same way (`CustomerForm.NewPrice`, `CustomerPriceRow.Pick`), with no price to type until a product is picked, and a product another line prices refused (`MayPrice` picks that line instead); they're listed by name and their order isn't kept, so there's no Insert Line or dragging.
- **A date shown is in the business's style, from `DateText`** (`Presentation/Shared`): `DateText.Of` and `WithTime` in C#, `DateText.PickerFormat` and `PickerInputFormats` on a Syncfusion date picker (`Format`, `InputFormats`), `DateText.ExcelFormat` for an Excel cell (`ExcelWorkbook`). The style is `SalesSettings.DateStyle` (Settings → Sales and Dates, `date_style`, migration `BusinessDateStyle`; 12/08/2026 by default), each style's patterns `DateStyles`' (ApplicationCore), whose .NET patterns write their separators as they are, since a plain `/` is the culture's date separator. `DateText.Style` is a static: `StartupTasks` sets it once the database is ready, `SalesOrdersState` as it reads the settings, and `SalesSettingsState` as a style is picked (saved alone, `SetDateStyleAsync`, apart from the rates' Save). A test that changes it puts it back. File names keep `yyyy-MM-dd`.
- **`ReportsState`** reads `GetMadeBetweenAsync` and builds the four tables; `SalesWorkbook` writes them to Excel (`ExportToExcel`). Its fifth kind, **Production**, reads `GetNeededBetweenAsync` (confirmed and completed orders by `NeededOn`) and `IProductionCountRepository.GetBetweenAsync`, and `ProductionReports.Of` adds them up by day and by (product, unit), the lines with no `RmsProductId` apart. `ProductionCount` (table `production_counts`, one per day, product and unit) is what's been made, typed in the report's Produced `NumberField` (`LandsOnLeave`, under a null `IUndoRecorder`; its handler a `RowHandlers` one) and saved by `ReportsState.SetProducedAsync` over the version read: one changed or added on another PC since is refused (`ProductionReports.CountedSince`, a `SavedSinceException`, from xmin or the unique index), and the report read again either way. `ProductionWorkbook` exports it, one sheet, each product's orders as detail rows; `ExcelWorkbook.Quantity` gives a quantity cell `#,##0` or `#,##0.##` by its own number, as one format showed 500 as "500.".
- **`SalesSettingsState`** edits the one `SalesSettings` row, which a new order's rates start from.
- **A product's category is a `ProductCategory`**, held by name (`Product.Category` stays text, so the Sales Order API's `ProductInfo` is as it was). `ProductForm`'s Category is a `PickField` driven by `AddingPicker<TItem, TAnswer>` (`Presentation/Shared`, RMS's `CategoryPicker` made general over what its prompt answers), whose prompt (`AskText`) asks a new category's code format instead of its name, and which picks a category whose whole name is typed as it's typed (`CategoryPicker.Type`, the picker's `OnTyped`), so the code follows with no Enter. Its `CloseOnWholeName` closes the list on such a name (`PickComboBox.CloseAfterFilter`, through Syncfusion's own `HidePopup`: the public `HidePopupAsync` left the combo box thinking its list was open, and the list then stayed open after the box was left), and its list shows the code each category would give a new product (`ProductForm.CodeIfPicked`), as the open list lies over the Code box. Tab picks the category as the cursor leaves it, so the code lands with the cursor already in Code: `TextField` shows a change from elsewhere while it has the cursor until it's typed into (its rule against writing into a box with the cursor protects keys typed, and before the first there are none); `ProductsState.Categories` is read with the products. Picking a category on a new product (`TakeCategory`) sets the code to `ProductCategoryRules.NextCode` over the list's codes, when the code is blank or still the one the old category gave: one typed over is the user's, and a saved product's is never touched. After a load, `EndLoad` moves a code that followed its category on to the category's next (another PC took it, or Settings changed the format), rewriting the undo history (`UndoHistory.RewriteAll`). Settings → Product Categories is RMS's `LookupTableState`/`LookupTable` without its row ordering (`ProductCategoriesState`, `ILookupTableEditor`).
- **An order's Customer picker adds a customer typed that isn't one** (`SalesOrderForm.CustomerPicker`, an `AddingPicker<Customer, ChoicePromptResult>`, in `SalesOrderForm.Customer.cs`): its prompt (`AskChoice`, the Prompts dialog's name box and picker) asks the name as it's to be kept and the kind; `SalesOrdersState.AddCustomerAsync` saves them with `CustomerRules.NextCode` over every customer as they are now (the Customers screen's rule too) and a new customer's defaults, reads the customers again and tells every tab (`CustomersChanged`). The pick is one undo step, as any pick of the customer is.

### Failures

As RMS's: a screen state acts through `RunSafelyAsync` and loads through `LoadSafelyAsync` or `LoadLatest`; `Failure.Of` words what went wrong, a rule's refusal as written and the database's errors by SQLSTATE. The API words them the same way (below).

A command whose body returns a task is `new ScreenCommand(body)`, so whoever runs it waits for its work: `ScreenCommand.Of` is for a body that's done when it returns, and one given a task-returning lambda doesn't build (an `Of(Func<Task>)` marked obsolete as an error), as it once dropped the Reports screen's Today and Last Month runs.

## 5. Sales orders, taxes and discounts

**`SalesOrderRules`** (ApplicationCore/Rules) is the arithmetic, and the one place it lives: the form, the repository (which works the figures out again as it saves, never trusting the form's), the reports and the tests all call it.

- **`FiguresOf(line, order)`**, each figure to the centavo, `MidpointRounding.AwayFromZero`:
  - `Gross` = quantity × price (prices include VAT when the product is VATable);
  - `Discount` = gross × `CombinedDiscount(line %, order %)` (one after the other: 10% then 5% is 0.145); none on an SC/PWD line;
  - an **SC/PWD line** (RA 9994, RA 10754): `LessVat` = gross − gross ÷ (1 + VAT), then `ScPwdDiscount` = the order's SC/PWD % of what's left;
  - `Amount` = gross − discount − less VAT − SC/PWD discount, split into `Vatable` + `Vat` (a Regular buyer's VATable product), `Exempt` (an Exempt buyer, a product that isn't VATable, an SC/PWD line) or `ZeroRated` (a zero-rated buyer), the last two without VAT;
  - `NetOfVat` is what withholding is taken on.
- **`TotalsOf(order)`**: the lines' sums, so they add up exactly; `WithholdingTaxAmount` = the order's EWT % × the non-SC/PWD lines' net of VAT; `AmountDue` = total − withholding.
- **`WorkOut(order)`** writes each line's amount and the totals into the order, as a save stores them. **`EnsureValid`** refuses what can't be saved: no customer, a needed date before the order's, a delivery with no address, rates, quantities and prices out of range, an SC/PWD line without the card's kind, name and ID number, a confirmed order with no lines, a cancellation with no reason.
- **`SalesOrderStatusRules`**: Draft → Confirmed or Cancelled; Confirmed → Completed or Cancelled. Only a draft's fields and lines change (`CanEdit`); a confirmed order's notes still do.

**Stored, not recomputed**: an order keeps its rates (VAT %, SC/PWD %, EWT %, order discount %), each line's price, VATable flag and amount, the totals, and a snapshot of the customer (name, TIN, address) and of each product (code, name, unit, RMS id). A later change to a customer, product or the settings changes no saved order. The repository takes the customer's snapshot itself (`TakeCustomerAsync`) while the order is a draft.

**Numbers**: a draft has none (`number` is null, and `ck_sales_orders_number` holds every other order to having one); the screens call it "Draft for *customer*" (`SalesOrderText.TitleOf`). The save that takes an order out of Draft takes the next `SO-YYYY-####` of its order date's year from `form_series` under `SELECT … FOR UPDATE` in the save's transaction (`FormNumbers`), so they run in the order confirmed, without gaps across PCs, and a draft deleted takes none with it. Every save stamps `ChangedAt`, and confirming, completing and cancelling stamp their own times.

## 6. The Sales Order API and TinapayanBMS

**The API** (`src/TinapayanSMS.SalesOrderApi`) is TinapayanRMS's Recipe API's twin, for TinapayanBMS to pull from: BMS asks, SMS never calls out.

- **Host**: `DatabaseHost.CreateBuilder().AddSalesOrderApi()` with `ReadOnlyConnection.Apply`, so every transaction is read-only (`default_transaction_read_only`) and PostgreSQL refuses a write whatever runs. Kestrel listens where `salesorderapi.json` says, `http://*:5291`. Installed, it runs as the Windows service `TinapayanSMSSalesOrderApi` (`SalesOrderApiService`), its settings, password file and logs in `%ProgramData%\TinapayanSMS\SalesOrderApi`; run from source, it logs beside itself.
- **Installed** by the app's setup ("Releasing", below), on the PC that holds the database only: the published API in `Program Files\TinapayanSMS\SalesOrderApi` with its own `installation.ini`, run as the virtual account `NT SERVICE\TinapayanSMSSalesOrderApi`, restarted a minute after a failure, with TCP 5291 open to the local subnet on private networks. Setup makes the role it reads as, `tinapayansms_reader`, which reads this app's section and nothing else, fills the service's data folder (its key, kept once made, its settings and the role's `pgpass.conf`), and keeps the install only once `/status` answers as the new version (`appVersion`). `scripts/New-DatabaseReader.ps1` and `scripts/Setup-SalesOrderApi.ps1` do those two by hand, for a new password or a service that lost its settings. `--data-folder` gives a test copy's service a folder of its own.
- **Who it answers**: with `SalesOrderApi:Key` set, every request must send it as `X-Api-Key` (compared in fixed time); with none, only this PC (a loopback address). A refusal is 401 or 403 with `{ error }`.
- **What goes wrong** comes back as `{ error }`: a `BusinessRuleException` or a bad query as 400 in its own words, a database that can't be used as 503 in `Failure`'s sentence, anything else as 500 with the details only in the log.
- **Endpoints**, under `/api/v1`:

| Endpoint | Answer |
|---|---|
| `GET /status` | `{ app: "TinapayanSMS", version: 1, appVersion: "1.0.<n>" }`, after reading the database: `version` is the records', `appVersion` the app's, which setup checks |
| `GET /sales-orders?since=&limit=` | `SalesOrderPage`: the orders changed after `since` (all when none), never a draft, oldest change first, at most `limit` (1–500, 200 by default); `nextSince` to ask from next, and `hasMore` |
| `GET /sales-orders/{number}` | One `SalesOrderInfo`, or 404 for a draft or none |
| `GET /products` | Every product with its `rmsProductId` |

- **The contract** is `Contracts/SalesOrderContracts.cs`. TinapayanBMS copies what it reads into its `ApplicationCore/Sms/SmsContracts.cs`. Add fields; never rename or remove one within `/api/v1`.
- **Paging and order**: `GetChangedSinceAsync` orders by `ChangedAt` then id and reads orders with their lines in one query. Two PCs saving in the same instant can commit out of order, so a client asks again from a little before its last `nextSince` and upserts by `number`: an order coming twice is harmless.

**TinapayanBMS's side** (in `../TinapayanBMS`, its developer manual has the details):

- `Infrastructure/Sms/SmsOrderClient` (`ISmsOrderSource`) at the address and key in the user's view state (`SmsSettings`, key `sales-order-api`), set in its Settings → Sales Order API (`SalesOrderApiState`). No address, no import.
- `ApplicationCore/Sms/SmsOrderImport`, run by its `SyncState` after each recipe sync: asks from 5 minutes before its last `nextSince` (kept in the view state, `sales-order-api-since`), and for each order:
  - Confirmed, new → a `ProductionOrder` of kind SalesOrder, status Received, from the store **TinapayanSMS** (made the first time), numbered as SMS's, with only the lines that have an RMS product, summed by product (the others named in its notes); none → not taken;
  - Confirmed, already there → updated while BMS still checks it (`OrderStatusRules.CanEdit`), else reported for a person;
  - Cancelled → NotAccepted with "Cancelled in TinapayanSMS: <reason>" while BMS still checks it, else reported;
  - Completed → nothing.

## 7. Data access

- **`TinapayanSMSDbContext.Configure`** sets PostgreSQL 19 on Npgsql, snake_case names, the ICU `case_insensitive` collation on every string, `numeric(18,4)` for every decimal, and `timestamp without time zone` (the business's local time).
- **Configurations** hold the lengths, the enums stored by name, the unique codes and names (`customers` and `products`, each by code and by name; `sales_orders.number`), one price per customer and product, the checks (quantities, prices and percents in range), and `Version` as `xmin`. `sales_settings` has no row until Settings → Sales and Dates is saved: `SalesSettingsRepository.GetAsync` gives the defaults meanwhile (12% and 20%).
- **Repositories** make a context per call (`IDbContextFactory`), read `AsNoTracking`, and write in one `SaveChanges`, or in a transaction where a number is taken (`SalesOrderRepository.SaveAsync`). A version check makes the form's `Version` the row's original value. A customer or product with orders can't be deleted (`BusinessRuleException`, saying to untick Active). `UniqueViolations` turns a duplicate code into words.
- **Every product's category is a row of `product_categories`.** `ProductRepository.SaveAsync` adds one it names (`INSERT … ON CONFLICT DO NOTHING`) and files the product under the stored name's case, in the save's transaction; `ProductCategoryRepository.SaveAsync` renames a renamed category's products and leaves a deleted one's uncategorized, in its own. The categories products were in before the table existed are added by EF Core's seeding (`UseSeeding`/`UseAsyncSeeding` in `Configure`, `ProductCategoryBackfill`), which runs after every `Migrate`, so after `DatabaseUpdater`'s updates and a restore's; it does nothing on a database migrated only to an earlier update, which has no table.
- **Migrations** come only from `dotnet ef migrations add`; the compiled model only from `dotnet ef dbcontext optimize`. `CompiledModelTests` fail while it's stale.

## 8. Testing

TUnit with AwesomeAssertions on Microsoft.Testing.Platform, against real databases reset by Respawn (`tests/CLAUDE.md` has the rules: the two attributes, parallelism, decimals in test data).

| Project | What it tests | Needs |
|---|---|---|
| `ApplicationCore.Tests` | `SalesOrderRulesTests` (VAT, discounts, SC/PWD, EWT, rounding, status moves, validation), `SalesReportsTests` (the four tables and the period), `ProductionReportsTests` (by day and product, what's made, purchased in apart), `RecordRulesTests` (customers, products, Settings → Sales and Dates), `ProductCategoryRulesTests` (code formats and the next code), the password and backup rules | Nothing |
| `Infrastructure.Tests` | `SalesOrderPersistenceTests` (numbers, snapshots, status moves, versions, BMS's reads, the orders needed), `ProductionCountPersistenceTests`, `CustomerPersistenceTests`, `ProductPersistenceTests`, `ProductCategoryPersistenceTests`, `CompiledModelTests`, the backups, the updater, `FailureTests` | PostgreSQL |
| `SalesOrderApi.Tests` | `SalesOrderApiTests`: the host as `Program` builds it, served in memory: paging, no drafts, a cancellation coming again, by number, products, the key, this PC only without one, no writes | PostgreSQL |
| `Presentation.Tests` | `SalesOrdersStateTests` (taking, confirming, copying an order), `CustomersStateTests` (the next code, their prices, a refusal), `ProductsStateTests` (a save, a delete, the code taken from the category), `ProductCategoriesStateTests`, `ReportsStateTests` (the periods, a refusal, the export, Production and its counts), sign-in, backups, Find | PostgreSQL |
| `Components.Tests` | The layout, the record tabs, the Vim keys, the DI wiring, `ProductionWorkbookTests`, `SyncfusionScriptsTests`, `Architecture/` | Nothing |

`PersistenceTestBase.AddBusinessAsync` gives a test the business's own data: Pandesal and Ensaymada, a business at 1% EWT with its own Pandesal price, and a Senior Citizen.

## 9. Common changes

- **Add a field to an entity**: the property, its configuration, `dotnet ef migrations add`, the compiled model, PLAN.md's domain model.
- **Change how an order is worked out**: in `SalesOrderRules` only, with a test in `SalesOrderRulesTests` naming the rule it follows; the user manual's "How an order is worked out".
- **Give TinapayanBMS a new field**: add it to `SalesOrderInfo` and `InfoOf` with a test in `SalesOrderApiTests`, then copy it into BMS's `SmsContracts.cs`.
- **Add a screen**: its state in Presentation, its page in `Components/Pages/` (`@inherits ScreenBase<TState>`), registered in `ServiceRegistration` and `ServiceRegistrationTests`; an `AppScreen`, `AppIcon`, `ActivityBar` item, a Vim command and `VimKeysState.UrlOf`; its address in the run skill's `smoke` (`driver.js`); a Syncfusion component new to the screens in `wwwroot/syncfusion.js`.

## 10. Releasing

As TinapayanRMS and TinapayanBMS release:

1. `scripts\Test-Window.ps1`: the smoke run, the soak run, the close question (over a product's name) and the log, on a scratch copy of the database.
2. `scripts\Build-Installer.ps1` builds the setup, `artifacts\installer\TinapayanSMS-Setup-<version>.exe` (`-Offline`: with the prerequisites inside), by the repository's `../scripts/Build-Setup.ps1`. The version is the app's `ApplicationDisplayVersion` and the count of the commits that reach it. It needs the Syncfusion key, the `maui-windows` workload and Visual Studio's C++ tools (NativeAOT).
3. `scripts\Test-Setup.ps1`, in an administrator PowerShell, tries that setup for real on a test copy beside the business's install: each run failed and cut short at points it reaches, then done.
4. `scripts\Undo-Update.ps1` goes back from a bad update: the Before update backup restored, the updated data kept aside, and the older setup (`-Setup`) or MSI (`-Msi`) installed.

**The setup is the one the business's apps share** (the repository's [ADR 0003](../../docs/adr/0003-one-setup.md)), in place of the WiX MSI (gone 2026-12-13): `installer/TinapayanSMS.Setup` only says what this app is (`TinapayanSMSApp`: its names, its section `sms`, the Sales Order API, the MSI's upgrade code, which it takes over from). How it works, its rollback and its steps are in [TinapayanRMS's developer manual](../../TinapayanRMS/docs/developer-manual.md), "The setup". An update moves the data from `tinapayansms`, the database the app had to itself, into its section of `tinapayan` through `--update-database` (the repository's [ADR 0004](../../docs/adr/0004-the-data-moves-into-one-database.md)), and lets the business's other PCs in, encrypted, where `Setup-Network.ps1` had ([ADR 0005](../../docs/adr/0005-the-other-pcs-open-the-database.md)). `TinapayanSMS.Setup.Tests` runs the app's own update, backups and restore in a database setup's steps made, on a PostgreSQL of its own, and holds `installer/app.psd1`, which the administrator's scripts read, to `TinapayanSMSApp`.

`appsettings.json` still names `tinapayansms`, so a copy built from source, `dotnet ef` and the tests stay on the dev database.
