# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**`PLAN.md` is the project guide and the source of truth** for the domain model, architecture, conventions and the build plan with its open items. This file only covers what you need before you open it. Keep PLAN.md up to date when a decision changes.

TinapayanBMS is a desktop app for a bakeshop. It keeps a copy of TinapayanRMS's recipes (`../TinapayanRMS`), synced through RMS's read-only Recipe API, plans production from it (planning moved here from RMS), splits each mix's ingredients into component groups (Main, Dry, Wet, …), and tracks the weighed packs as inventory. It also runs Production's side of SOP-PRD-001 (*Consolidated Order to Batching*): the Order Register (orders checked, then accepted or declined), standing orders, the Production Schedule made from accepted orders and approved, and numbered Batch Sheets weighed into their kits. That took over TinapayanSOC's job (2026-11-29; PLAN.md, "Orders: TinapayanSOC merged in"), which is retired: its folder `../TinapayanSOC` and database `tinapayansoc` are left for the user to delete. It follows TinapayanRMS's conventions; when in doubt about a pattern, see how RMS does it.

**It was ported from WPF to a .NET MAUI Blazor Hybrid window that behaves as TinapayanRMS's does** (2026-11-28 and 29, on `main`, a commit per phase; PLAN.md, "The port to .NET MAUI Blazor Hybrid", has the phases). The WPF app is gone: read it with `git show wpf-final:<path>` (the tag on its last commit), and copy RMS's MAUI pieces from `../TinapayanRMS` rather than writing them afresh.

## Commands

Run everything from the repo root. The .NET 11 SDK (11.0.100, the release, as TinapayanRMS) is pinned in `global.json`, which also sets `test.runner` to Microsoft.Testing.Platform. VSTest-style flags such as `--filter` and `--collect` don't work here.

```sh
dotnet build TinapayanBMS.slnx
dotnet test --solution TinapayanBMS.slnx                                          # all tests
dotnet test --project tests/TinapayanBMS.ApplicationCore.Tests --treenode-filter "/*/*/PackRulesTests/*"
dotnet test --project tests/TinapayanBMS.Infrastructure.Tests --treenode-filter "/*/*/*/*SomeTestName*"   # /assembly/namespace/class/test
powershell -ExecutionPolicy Bypass -File scripts/Test-Changed.ps1               # only the test projects your changes reach, skipping those that passed on them (-Near, -List, -Class, -Since, -Rerun)
powershell -ExecutionPolicy Bypass -File scripts/Watch-Tests.ps1 ApplicationCore -Class "*PackRulesTests"   # rerun a class on each save, by hot reload
gh run list --branch main --limit 3                                                # GitHub CI's last runs (gh run watch <id>, gh run view <id> --log-failed)
powershell -ExecutionPolicy Bypass -File scripts/Test-Window.ps1                    # the window's checks before a release: smoke, soak, the close question, the log (on a scratch copy)
powershell -ExecutionPolicy Bypass -File scripts/Build-Installer.ps1                # the MSI, into artifacts/installer (docs/developer-manual.md, "Releasing")

dotnet ef migrations add <Name>
dotnet ef database update
dotnet ef migrations has-pending-model-changes
dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanBMS.Infrastructure.CompiledModels
```

- **Migrations come only from `dotnet ef migrations add`.** Never write or edit one by hand. `TinapayanBMSDbContextFactory` provides the design-time DbContext.
- **The app runs on a compiled EF Core model** (`Infrastructure/CompiledModels/`). Regenerate it with `dotnet ef dbcontext optimize` (above) after any model change, and never edit it by hand. `CompiledModelTests` fail while it's stale.
- **While developing, run what a change reaches:** `scripts/Test-Changed.ps1` picks the test projects from the project references. The full suite still decides when work is done, and GitHub CI (`.github/workflows/build.yml`, RMS's) runs it on every push to `main` and every pull request, with warnings as errors and the missing-migration check. Neither script runs while that project's tests already are: stop any `Watch-Tests.ps1` first.
- **Work counts as done** when the solution builds with no warnings, all tests pass, and any new migration applies cleanly to the local database. A change users can see also updates `docs/user-manual.md` in the same change. A change to anything `docs/developer-manual.md` describes also updates it in the same change.
- **The app, the database tests and `dotnet ef` need the local PostgreSQL 18 server** (`localhost:5432`), reached as the `tinapayanbms` role, whose password is in `%APPDATA%\postgresql\pgpass.conf`. `scripts/Setup-Database.ps1` creates the role and the pgpass line, as RMS's does; the app makes the dev database `tinapayanbms` and applies the migrations itself as it opens, after a Before-update backup (`dotnet ef database update` still does it by hand). Never set a password, restore or run `Reset-Password.ps1` on the dev database: check sign-in and backups on a copy of it. Query it with `& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U tinapayanbms -d tinapayanbms`. Names are snake_case. Never print `pgpass.conf`.
- **Recipes come from TinapayanRMS's Recipe API**, by default at `http://localhost:5290`: run `dotnet run --project src/TinapayanRMS.RecipeApi` in `../TinapayanRMS`. `RmsSync` copies them into the `recipe_*` tables at startup, every 30 minutes and on Sync, and every screen reads that copy (`IRecipeCopyRepository`), never RMS. Its JSON records are copied in `ApplicationCore/Rms/RmsContracts.cs`; when RMS's `Contracts/RecipeContracts.cs` gains a field TinapayanBMS needs, copy it here and into the copy's tables too.
- **Production planning lives here** (`ApplicationCore/Planning/`, the Plan screen): a port of RMS's `ProductionPlanRules` and `ProductionPlanBuilder`, with RMS's own Production Plan retired (2026-10-31). Its tests are RMS's, ported; a change to how batches are worked out is made here, with a test.
- **The build compiles the Syncfusion licence key into the app** from the `SYNCFUSION_LICENSE_KEY` user environment variable, as RMS does.
- **Build settings are centralized** in `Directory.Build.props`, `tests/Directory.Build.props` and `Directory.Packages.props` (Central Package Management: a `PackageReference` never carries a `Version`). Keep `SyncfusionVersion`, EF Core and the SDK on RMS's versions.
- **Docker isn't used anywhere in this project.** `ilspycmd`, `dotnet-stack`, `dotnet-dump` and `dotnet-trace` are installed, as for RMS.

## Architecture in brief

- **Layers:** `Domain` (entities, enums), `ApplicationCore` (static `*Rules` classes, `MixDivider`, repository interfaces, `Planning/` for the plan, and `Rms/` for the Recipe API's records, `IRmsRecipeSource` and `RmsSync`), `Infrastructure` (EF Core, repositories, `JsonViewStateStore` (the Windows user's view state, RMS's), `InstallationSettings`, `Rms/RmsRecipeClient`), and the screens as RMS has them: `Presentation` (the screen states, `SyncState` among them), `Components` (the Blazor pages, the layout and what they share, with `ServiceRegistration`, the composition root, and `StartupTasks`) and `Maui` (the window). `LayerTests` holds the references. Each folder is its own namespace, grouped by kind.
- **Each repository call makes its own short-lived context** from `IDbContextFactory`. A write that must be all or nothing is one `SaveChanges` (Record Packs). There's no unit of work across repositories yet.
- **Packs are snapshots**: a pack keeps the mix's name and its lines' names and grams, so it doesn't depend on RMS afterwards. A pack's `Version` is PostgreSQL's `xmin`, so a change saved over another PC's is refused. So is a group's, which a record view's form keeps as it opens the group (`RecordScreenState.SavedVersion`): its repository makes it the row's original version, and a save over a newer one is a `SavedSinceException` (`SavedVersionRules`). A mix's division is versioned the same way, by its `DividedMix` row, which every Save of the mix writes along with its parts.
- **The order procedure's writes are all or nothing, each in one transaction**: an acceptance runs the order's checks again under an advisory lock (`ProductionOrderRepository`), and a Production Schedule's number (PS-YYYY-####) or a Batch Sheet's (BS-YYYY-####) is taken from `form_series` under `SELECT … FOR UPDATE` in the save's transaction, so the numbers run with no gaps. Batch Sheets are on `ISavedPlanRepository`, not a repository of their own, as `PlanState` and `PrepareState` are at the six constructor parameters `ConstructorDependencyTests` allows.
- **A failure never escapes a screen**, as in RMS: rules throw `BusinessRuleException`; RMS out of reach is `RmsUnavailableException`; a screen state runs actions in `RunSafelyAsync` and loads in `LoadSafelyAsync` or `LoadLatest`; `Failure` (`ApplicationCore/Rules`, RMS's) words them.
- **Tests (TUnit, AwesomeAssertions) use a real database**, `tinapayanbms_test_infrastructure` and `tinapayanbms_test_presentation`, reset by Respawn; the components' tests (bUnit) and the page scripts' (headless Edge) need none. How to write one (the two attributes every database test class needs, TUnit's parallelism, decimals in test data) is in `tests/CLAUDE.md`, which loads when you work under `tests/`. The only stand-in is for RMS itself: `FakeRmsRecipeSource`, synced into the test database with `PersistenceTestBase.SyncAsync`, and a handler answering as the Recipe API in `RmsRecipeClientTests`.
- **Grams are `decimal`** (`numeric(18,4)`), never turned from a `double`.

## UI work

The screens are built as TinapayanRMS's are: its CLAUDE.md "UI work", its `../TinapayanRMS/docs/plan/maui-app.md` ("How it's built") and its developer manual's "The UI layer" say why each rule below exists.

- **Prefer a Syncfusion Blazor component over a plain HTML control where one fits.** All Syncfusion packages share one version, `SyncfusionVersion` in `Directory.Packages.props`. The theme is Syncfusion Blazor's Fluent 2 (`fluent2-lite.css`), recoloured to Catppuccin Latte Sky in `Components/wwwroot/app.css`; icons are Syncfusion's own, drawn by `SfIcon` through `AppIcons`. **The page loads the scripts of only the Syncfusion components named in `Components/wwwroot/syncfusion.js`**: a component new to the screens goes there too, or it fails in the window (`SyncfusionScriptsTests` checks the list).
- **To learn how a Syncfusion Blazor component is meant to be used**, the `syncfusion-blazor-*` skills in `.claude/skills/` (installed by `apm install` from `apm.yml`, kept out of git) and the `syncfusion-blazor` MCP server (`.mcp.json`, keyed from the `SYNCFUSION_API_KEY` environment variable) come first, then how RMS uses it, then `ilspycmd` on `~/.nuget/packages/syncfusion.blazor.*/<version>/lib/net10.0/`.
- **Use RMS's shared components for what the screens type into** (`TextField`, `NumberField`, `PickField`, `LineGrid`), never a Syncfusion input or an `<input>` of your own. **Never write into a box that has the cursor**, **bind a picker by index**, **key a table's rows** (`@key`), and **make a repeated row's handlers once**. **A tooltip is an element's `data-title`**, never a `title`.
- **A component that redraws on a screen state's events asks a `RedrawGate`**, and lets go of whatever it hooked into something that outlives it in its `Dispose`: the screen states last as long as the window. An `SfGrid`'s rows are a `TableRows` filled with `ReplaceWith`, inside a `SelfDrawn`.
- **Check a screen in the app's window before calling it done**: bUnit has no web view, so focus, typing, printing, the dialogs, the Vim keys and the title bar only show there. Close any copy the user has open first, and run it on the secondary monitor through the `run-tinapayanbms` skill (RMS's driver, on port 9223, which puts the user's view state back as it closes the window).
