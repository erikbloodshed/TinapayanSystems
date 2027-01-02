# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**`PLAN.md` is the project guide and the source of truth** for the domain model, the decisions and the open items. This file only covers what you need before you open it. Keep PLAN.md up to date when a decision changes.

TinapayanSMS is the Sales Order Management System of Tinapayan Festival Bakeshoppe (2026-12-07): customers with their own prices, products, sales orders with Philippine VAT (12% in the price), line and order discounts, the Senior Citizen and PWD discount (VAT-exempt, then 20%) and expanded withholding tax, and reports. It supplements **TinapayanBMS** (`../TinapayanBMS`), which pulls the confirmed orders into its Order Register through SMS's read-only **Sales Order API** (port 5291), as BMS pulls recipes from TinapayanRMS's Recipe API (5290). It's built as TinapayanRMS (`../TinapayanRMS`) and TinapayanBMS are, its shell (the MAUI Blazor Hybrid window, sign-in, backups, record views, Vim keys) taken from BMS: when in doubt about a pattern, see how they do it, and copy their pieces rather than writing them afresh.

## Commands

Run everything from the repo root. The .NET 11 SDK (11.0.100) is pinned in `../global.json`, which also sets `test.runner` to Microsoft.Testing.Platform. VSTest-style flags such as `--filter` and `--collect` don't work here.

```sh
dotnet build TinapayanSMS.slnx
dotnet test --solution TinapayanSMS.slnx                                          # all tests
dotnet test --project tests/TinapayanSMS.ApplicationCore.Tests --treenode-filter "/*/*/SalesOrderRulesTests/*"
dotnet test --project tests/TinapayanSMS.Infrastructure.Tests --treenode-filter "/*/*/*/*SomeTestName*"   # /assembly/namespace/class/test
dotnet run --project src/TinapayanSMS.SalesOrderApi                              # the Sales Order API, http://localhost:5291/api/v1/status
pwsh -ExecutionPolicy Bypass -File scripts/Test-Changed.ps1                     # only the test projects your changes reach
pwsh -ExecutionPolicy Bypass -File scripts/Watch-App.ps1                        # the window under dotnet watch, a saved screen shown at once, on tinapayansms_watch
pwsh -ExecutionPolicy Bypass -File scripts/Test-Window.ps1                          # the window's checks before a release, on a scratch copy
pwsh -ExecutionPolicy Bypass -File scripts/Build-Installer.ps1                      # the setup, TinapayanSMS-Setup-<version>.exe, into artifacts/installer
pwsh -ExecutionPolicy Bypass -File scripts/Test-Setup.ps1                           # setup tried for real on a test copy (admin, after a build)

dotnet ef migrations add <Name>
dotnet ef database update
dotnet ef migrations has-pending-model-changes
dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanSMS.Infrastructure.CompiledModels
```

- **Migrations come only from `dotnet ef migrations add`.** Never write or edit one by hand. `TinapayanSMSDbContextFactory` provides the design-time DbContext.
- **The app runs on a compiled EF Core model** (`Infrastructure/CompiledModels/`). Regenerate it with `dotnet ef dbcontext optimize` after any model change, and never edit it by hand. `CompiledModelTests` fail while it's stale.
- **Work counts as done** when the solution builds with no warnings, all tests pass, and any new migration applies cleanly to the local database. A change users can see also updates `docs/user-manual.md` in the same change; a change to anything `docs/developer-manual.md` describes updates it too.
- **A change to the Sales Order API's records is a change to TinapayanBMS's copy of them** (`../TinapayanBMS/src/TinapayanBMS.ApplicationCore/Sms/SmsContracts.cs`): add fields, never rename or remove one within `/api/v1`.
- **The app, the database tests and `dotnet ef` need the local PostgreSQL 19 server** (`localhost:5432`), reached as the `tinapayansms` role, whose password is in `%APPDATA%\postgresql\pgpass.conf`. `scripts/Setup-Database.ps1` creates the role and the pgpass line; the app makes the dev database `tinapayansms` and applies the migrations itself as it opens, after a Before-update backup. Never set a password, restore or run `Reset-Password.ps1` on the dev database: check sign-in and backups on a copy of it. Query it with `& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h localhost -U tinapayansms -d "dbname=tinapayansms options=-csearch_path=sms"` (the tables are in the app's section of the database, the schema `sms`: the repository's `../docs/adr/0002-one-database-a-section-an-app.md`). Names are snake_case. Never print `pgpass.conf`.
- **The build compiles the Syncfusion licence key into the app** from the `SYNCFUSION_LICENSE_KEY` user environment variable, as RMS does.
- **Build settings are centralized** in `../Directory.Build.props`, `tests/Directory.Build.props` and `../Directory.Packages.props`, which the business's four apps share (Central Package Management: a `PackageReference` never carries a `Version`), so every package is on RMS's version, and a version moved there moves for RMS, BMS and MMS too. `../scripts/Check-BeforePush.ps1` runs the affected tests of every app a change reaches, before a push.
- **Docker isn't used anywhere in this project.**

## Architecture in brief

- **Layers**, over the repository's `../Shared/src/Tinapayan.Shared.Core`, `Tinapayan.Shared.Postgres` and `Tinapayan.Shared.Presentation` (the rules' exception and how a failure is worded, the view state, the backups and updates, what the screens' states are built on): `Domain` (entities, enums), `ApplicationCore` (static `*Rules` classes, `SalesOrderRules` above all, and the repository interfaces), `Infrastructure` (EF Core, repositories, `ReadOnlyConnection`), `SalesOrderApi` (the LAN API, on Infrastructure, nothing of the UI), and the screens as RMS has them: `Presentation` (the screen states), `Components` (the Blazor pages, with `ServiceRegistration`, the composition root, and `StartupTasks`) and `Maui` (the window). `installer/TinapayanSMS.Setup` is `TinapayanSMS-Setup.exe`, the business's one setup (`../docs/adr/0003-one-setup.md`) given what this app is. `LayerTests` holds the references. Each folder is its own namespace, grouped by kind.
- **Money is `decimal`** (`numeric(18,4)`), never turned from a `double`, and **every rounding names its `MidpointRounding`**: an order's figures are to the centavo per line, half away from zero, and its totals are the lines' sums. **`SalesOrderRules` is the one place an order is worked out**: the form, the repository (which works it out again as it saves), the reports and the tests all call it.
- **An order is fixed once confirmed** (but its notes), and keeps its own copy of its rates, prices, figures, customer (name, TIN, address) and products (code, name, unit, RMS id). Its number, SO-YYYY-####, is taken on confirming from `form_series` under `SELECT … FOR UPDATE` in the save's transaction, so the numbers run with no gaps.
- **Each repository call makes its own short-lived context** from `IDbContextFactory`. A record's `Version` is PostgreSQL's `xmin`: a form keeps it as it opens the record (`RecordScreenState.SavedVersion`), and a save over a newer one is a `SavedSinceException`.
- **The Sales Order API is read-only**: its connection runs every transaction read-only (`ReadOnlyConnection`); with `SalesOrderApi:Key` set it wants the key in `X-Api-Key`, and with none it answers only on its own PC. It never gives a draft.
- **A failure never escapes a screen**, as in RMS: rules throw `BusinessRuleException`; a screen state runs actions in `RunSafelyAsync` and loads in `LoadSafelyAsync` or `LoadLatest`; `Failure` words them. The API answers them as `{ error }`.
- **Tests (TUnit, AwesomeAssertions) use a real database**, one per project, reset by Respawn; `PersistenceTestBase.AddBusinessAsync` gives the business's own data. How to write one is in `tests/CLAUDE.md`, which loads when you work under `tests/`.

## UI work

The screens are built as TinapayanRMS's are: its CLAUDE.md "UI work", its `../TinapayanRMS/docs/plan/maui-app.md` ("How it's built") and its developer manual's "The UI layer", with the repository's `../docs/developer-manual.md` for what the apps' screens share, say why each rule below exists.

- **Prefer a Syncfusion Blazor component over a plain HTML control where one fits.** All Syncfusion packages share one version, `SyncfusionVersion` in `../Directory.Packages.props`. The theme is Tailwind 3.4 light (`tailwind3-lite.css`), recoloured to Catppuccin Latte Teal, its text in the theme's own grays (`../docs/adr/0023-darker-text.md`), in the shared `base.css` (`../Shared/src/Tinapayan.Shared.Components/wwwroot`) and, for the accent, `Components/wwwroot/app.css`, which also keeps Fluent 2's measures (a control's padding, a checkbox's, a dialog's) the screens were laid out on; icons are Bootstrap Icons, picked by the shared `AppIcons` (`../docs/adr/0016-bootstrap-icons.md`). **The page loads the scripts of only the Syncfusion components named in `Components/wwwroot/syncfusion.js`**: a component new to the screens goes there too, or it fails in the window (`SyncfusionScriptsTests` checks the list).
- **To learn how a Syncfusion Blazor component is meant to be used**, the `syncfusion-blazor-*` skills in `.claude/skills/` and the `syncfusion-blazor` MCP server come first, then how RMS uses it, then `ilspycmd` on `~/.nuget/packages/syncfusion.blazor.*/<version>/lib/net10.0/`.
- **Use RMS's shared components for what the screens type into** (`TextField`, `NumberField`, `PickField`, `LineGrid`), never a Syncfusion input or an `<input>` of your own. **Never write into a box that has the cursor once it's been typed into** (`TextField` shows a change from elsewhere until then), **bind a picker by index**, **key a table's rows** (`@key`), and **make a repeated row's handlers once**. **A tooltip is an element's `data-title`**, never a `title`.
- **A component that redraws on a screen state's events asks a `RedrawGate`**, and lets go of whatever it hooked into something that outlives it in its `Dispose`. An `SfGrid`'s rows are a `TableRows` filled with `ReplaceWith`, inside a `SelfDrawn`.
- **A screen state takes at most 6 things through its constructor, and a Presentation file is at most 700 lines** (`ConstructorDependencyTests`, `FileSizeTests`): a form too big is split into partial files (`SalesOrderForm.Fields.cs`).
- **Check a screen in the app's window before calling it done**: bUnit has no web view. Close any copy the user has open first, and run it on the secondary monitor through the `run-tinapayansms` skill (port 9224).
