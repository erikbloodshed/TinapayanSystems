# TinapayanBMS — Developer Manual

How the code is put together and how to work on it. The design decisions and their reasons are in [PLAN.md](../PLAN.md); the app as users see it is in the [user manual](user-manual.md). TinapayanBMS follows [TinapayanRMS](../../TinapayanRMS)'s conventions, and its developer manual explains the shared ones at length.

## Contents

1. [Prerequisites](#1-prerequisites)
2. [Getting started](#2-getting-started)
3. [The solution](#3-the-solution)
4. [Architecture](#4-architecture)
5. [Talking to TinapayanRMS](#5-talking-to-tinapayanrms)
6. [Data access](#6-data-access)
7. [Testing](#7-testing)
8. [Common changes](#8-common-changes)

---

## 1. Prerequisites

- **Knowledge**: C#, WPF and XAML, ReactiveUI, EF Core, and PostgreSQL basics.
- **Software**:
  - the .NET 11 SDK pinned in `global.json` (11.0.100);
  - PostgreSQL 18 on `localhost:5432`, with its `postgres` superuser in your `%APPDATA%\postgresql\pgpass.conf` for the setup script;
  - the `dotnet-ef` tool;
  - the `SYNCFUSION_LICENSE_KEY` user environment variable;
  - a checkout of `../TinapayanRMS`, to run its Recipe API.

## 2. Getting started

1. **The database**: `powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1`.
   - It creates the `tinapayanbms` role (`LOGIN CREATEDB`, with a random password) and puts that password in your pgpass.conf.
   - It creates the `tinapayanbms` database and applies the migrations.
   - Running it again is safe.
2. **The Recipe API**: in `../TinapayanRMS`, run `dotnet run --project src/TinapayanRMS.RecipeApi`, then check it with `curl http://localhost:5290/api/v1/status`.
3. **Build, test, run**: see the commands below. In the app, Settings → Save and Test should say TinapayanRMS answered.

| Task | Command |
|---|---|
| Build | `dotnet build TinapayanBMS.slnx` |
| All tests | `dotnet test --solution TinapayanBMS.slnx` |
| One test class | `dotnet test --project tests/TinapayanBMS.ApplicationCore.Tests --treenode-filter "/*/*/PackRulesTests/*"` |
| Add a migration | `dotnet ef migrations add <Name>` |
| Apply migrations | `dotnet ef database update` |
| Regenerate the compiled model | `dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanBMS.Infrastructure.CompiledModels` |
| Query the database | `& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U tinapayanbms -d tinapayanbms` |

**A change is done** when:

- the solution builds with no warnings;
- every test passes;
- a new migration applies cleanly;
- the compiled model is regenerated after a model change;
- the user manual follows a change users can see;
- this manual follows a change to anything it describes.

## 3. The solution

| Project | Target | References | Contents |
|---|---|---|---|
| `src/TinapayanBMS.Domain` | `net11.0` | Nothing | `Entities/`, `Enums/` |
| `src/TinapayanBMS.ApplicationCore` | `net11.0` | Domain | `Interfaces/`, `Planning/`, `Rms/`, `Rules/` |
| `src/TinapayanBMS.Infrastructure` | `net11.0` | Domain, ApplicationCore; EF Core on Npgsql | The DbContext pair at the root; `Configurations/`, `Migrations/`, `CompiledModels/`, `Repositories/`, `Services/`, `Rms/` |
| `src/TinapayanBMS.Maui` | (being ported) | | Until the window arrives, only `appsettings.json` (Tests.Common links it) and `Resources/AppIcon/`. The WPF app (`src/TinapayanBMS.UI`) is at the tag `wpf-final`: PLAN.md, "The port to .NET MAUI Blazor Hybrid" |
| `tests/TinapayanBMS.ApplicationCore.Tests` | `net11.0` | ApplicationCore | The rules and the planning (`Rules/`, `Planning/`), no database |
| `tests/TinapayanBMS.Infrastructure.Tests` | `net11.0` | Infrastructure, Tests.Common | `Persistence/` (database), `CompiledModels/`, `Services/`, `Rms/` |
| `tests/TinapayanBMS.Tests.Common` | `net11.0` | Infrastructure; Respawn | `DatabaseFixtureBase`, `PersistenceTestBase`, `InMemorySettingsStore`, `FakeRmsRecipeSource`, `TestClock`. A plain library, not a test project. |

**Folders are namespaces**, grouped by kind. Only app-startup plumbing and the DbContext pair sit at a project root.

**Build settings** are in `Directory.Build.props` (target frameworks, analyzers, runtime async), `tests/Directory.Build.props` (the test packages, for `*.Tests` projects only) and `Directory.Packages.props` (every package version, on TinapayanRMS's versions). `.editorconfig` marks `Migrations/` and `CompiledModels/` as generated code.

**Other files**:

- `scripts/Setup-Database.ps1`
- `scripts/Setup-Network.ps1`: `-Server` opens the database to the shop's network on the PC holding it (`listen_addresses`, a `pg_hba.conf` line for the role from `samenet`, a firewall rule for TCP 5432 on private networks, a service restart); `-Client -ServerHost` adds the role's pgpass line on another PC and points `appsettings.json`'s `Host=` there
- `scripts/Test-Changed.ps1` (only the test projects a change reaches, skipping those that passed on it) and `scripts/Watch-Tests.ps1` (a class rerun on each save, by hot reload): TinapayanRMS's.
- `.github/workflows/build.yml` (GitHub CI on every push to `main` and every pull request: the build with warnings as errors, the missing-migration check and the whole suite, on a runner with its own PostgreSQL 18) and `.github/dependabot.yml` (the weekly updates, grouped as the packages must move): TinapayanRMS's.
- `.claude/skills/` (`run-tinapayanbms` for driving the app; Syncfusion's Blazor skills, installed by `apm install` from `apm.yml` and kept out of git) and `.mcp.json` (Syncfusion's Blazor documentation server, `syncfusion-blazor`).

## 4. Architecture

- **Layers** as in RMS:
  - Domain entities.
  - The rules in ApplicationCore. They're pure and throw `BusinessRuleException`. `MixDivider` is a class because it indexes the mixes' parts once.
  - The repositories in Infrastructure.
  - The ViewModels and Views in UI.
- **Dependency injection**: `DatabaseHost.AddTinapayanBMSDatabase` (Infrastructure) registers the database, the repositories and what reaches TinapayanRMS, the one way, as RMS's `DatabaseHost` does; the window's own come with the port. Under the WPF app (`CompositionRoot`, at `wpf-final`):
  - `AddDbContextFactory`, with each repository call making its own short-lived context.
  - The repositories and one `HttpClient`, with `IRmsRecipeSource` (`RmsRecipeClient`) on it and `RmsSync` over that and `IRecipeCopyRepository`.
  - Serilog's logger, the ViewModels and the main window.
  - Everything is a singleton, as ViewModels outlive any screen.
- **Startup** (`App`):
  - The Serilog file log (`logs/tinapayanbms-*.log` beside the exe) and the Syncfusion licence (compiled in, else the environment variable).
  - The control defaults: text centred, boxes 24px tall, numbers right-aligned.
  - The theme, then the host and the main window.
  - A warning when migrations are missing.
- **Failures** never escape a screen:
  - A ViewModel acts through `RunSafelyAsync` and loads through `LoadSafelyAsync` or `LoadLatest` (`ViewModelBase`, copied from RMS).
  - `Failure.Of` (`ApplicationCore/Rules`, TinapayanRMS's since 2026-11-28) words what went wrong: a rule's refusal as written, `RmsUnavailableException` as written, and the database's errors by their SQLSTATE, read through .NET's own `DbException` (its `SqlState` and the fields Npgsql copies into its `Data`), so the screens need no Infrastructure. `FailureTests` checks each case against real errors.
- **The window**:
  - `MainWindow` is a chromeless `AppWindow`, as in RMS.
  - The app's name is on the left of its title bar; on the right, when the copy was made (`SyncViewModel.SyncedText`), Sync and Settings, the buttons built as RMS's title-bar buttons are. The window's DataContext is `SyncViewModel`, and its own toast pair shows the sync's messages.
  - The screens are in a `TabControlExt` under the title bar, coloured as RMS's tab strip. Tabs can't be closed, renamed or dragged.
  - `MainWindow` runs a tab's `LoadCommand` whenever the tab is shown, and again after every sync. On `Loaded` it loads the shown tab from the copy, then syncs quietly (`SyncQuietlyCommand`); a `DispatcherTimer` syncs quietly again every `SyncEvery` (30 minutes); closing Settings syncs quietly too, since the address may be new. The content stays loaded between visits (`IsDisableUnloadTabItemExtContent`), and a load keeps what the screen has picked.
  - `PlanViewModel.WeighRequested` is answered there: the sheet goes to `PrepareViewModel.TakePlanAsync`, and the Prepare tab is shown.
- **Grids grouped in an order of their own** (Mixes): a row's group key is a `ListSection(Order, Title)`. It sorts by `Order` and shows `Title`, so the grid's grouping puts the roles and component groups in their own order rather than alphabetically.
- **A pick saved as it's made** (the group picker on Mixes): set `controls:GridPickSaving.Command` on an `SfDataGrid`, and `Controls/GridPickSaving` does three things:
  - it opens a `GridComboBoxColumn`'s list on the first click (the column's own `StaysOpenOnEdit` does so only for a list that can be typed in);
  - it ends the edit when a pick is made;
  - on `CurrentCellEndEdit`, it runs the command with the row.

  The command compares the row's picked value with its saved one and saves only a change. It puts the old value back if the save fails.
- **A mix divided into groups** (Mixes): a `MixLinePart` is part of one ingredient of one mix in one group. A part with `Grams` takes that much of a batch; the line's one part without them takes the rest, so a recipe changed in RMS changes the rest only. A line with no parts goes whole into the first group, so a mix nobody divided weighs as one pack a batch.
  - `MixDivider.Divide` turns a mix's lines into `GroupedLines` per group, each line carrying its part's grams, and lists the over-split lines (parts taking more than the recipe has).
  - `MixLinePartRules.Move` works out a line's new parts when a part, or some grams of it, moves to another group; the screen saves them with `IMixLinePartRepository.SetAsync`, which replaces the line's parts in one `SaveChanges`. A split line saves its rest part even in the first group, so reordering the groups doesn't move it.
  - The Move box is a `DoubleTextBox` bound to a `decimal?` through `DecimalValueConverter` (RMS's), which goes through the number's shortest text, so 28.35 typed is 28.35.
- **Confirmations**: a view calls `RegisterNativeMessageBoxHandler()` (`ConfirmDeleteHandlerRegistration`, from RMS) to answer its ViewModel's `ConfirmDelete` with a message box. Tests register a handler that answers at once.
- **The worksheet and Record Packs** (Prepare):
  - `WorksheetRules` builds `WorksheetMix`es from a mix picked (`FromMix`) or from a `PlanSheet` (`FromPlan`: its mixes in their batches, then each made ingredient once, as role `PackRules.MadeIngredientRole`). The Product and Saved Plan sources build the sheet with `PlanSheetBuilder` over the copy's `PlanningData`, read at each load.
  - `WorksheetRules.SessionFor` divides each mix through `MixDivider` and makes its packs with `PackRules.PacksFor`. It's refused while there are no groups, or while any line of any mix is split into more grams than it has (`OverSplitNote`, naming them all). A made ingredient's `WorksheetMix.PartScale` is its lines' grams over its mix's batch weight, so its parts, which are per batch, scale with it.
  - `PrepareViewModel` reads the groups and the mixes' parts again just before recording, since another PC may have changed them, and stamps the time from the injected `TimeProvider`.
  - The repository saves the session in one `SaveChanges`. Then the ViewModel asks its `ShowPrintout` interaction, which the view answers by opening `PrintPreviewWindow`.
- **The Packs screen**:
  - `PacksViewModel` reads `GetShelfAsync(status)` (2026-10-31; it read every pack ever weighed): every pack of each session's mix that has a pack on hand or in the status picked, since `PackRules.CompleteBatches` and the batch counts need a batch's used and thrown-away packs too. Picking another status reads again. It filters the status picked in memory.
  - Urgency (`PackRules.UrgencyOf`) is worked out from the injected `TimeProvider` at each read.
  - Each change goes through `SetStatusAsync` with the version the list read, one pack at a time. Use Batch stops at the first one refused. The list is read again after every change, failed or not. `_lastChange` keeps the versions saved, for Undo.
  - The Use by cell is a `GridTemplateColumn` coloured by `PackUrgencyBrushConverter`, whose brushes App.xaml sets from the palette's error and warning tokens. The grid itself isn't restyled.
- **Planning** (`ApplicationCore/Planning/`), moved here from RMS on 2026-10-31, whose Production Plan screen and `POST /plan` were then retired:
  - `ProductionPlanRules` and the parts of `RecipeScalingRules` it uses are RMS's, copied with their dated comments, packaging and sales included; RMS's `ProductionPlanRulesTests` came over with them, every case. Before RMS's was retired, 175 orders planned through RMS's `POST /plan` and 71 through its `ProductionPlanBuilder` (the requisition and sales) came out the same here, on the shop's data.
  - `PlanningData.From` turns the copy's records into the rules' terms. A piece size or source with a name it doesn't know is taken as none, so it shows as a note rather than failing the plan.
  - `PlanSheetBuilder` is RMS's `ProductionPlanBuilder`: the mixes named as RMS's Mixing Sheet names them (`MixName`, `ForText`), the spare, the Use the spare units (`UnitsFromSpare`), the notes, and the purchase requisition priced from the copy's `RecipeMaterial`s (`RequisitionRowOf`). `MoneyOf` gives each line's sales and profit (`ProductionPlanRules.SalesOf`, at the Current Price or else the worked-out one) and the totals.
  - `ProductionResults.Analyse` is RMS's Reports' Production Results, over this app's saved plans and the copy's categories and Wastage %.
  - `PlanViewModel` works the sheet out again after every edit of the table, over `PlanningData` read at load. Saved plans go through `ISavedPlanRepository`, each save checked against the `Version` it opened (`xmin`). The table is kept for the Windows user after every edit (`ISettingsStore.SavePlanDraft`, a `PlanDraft` in settings.json) and put back on the first load; with nothing kept, the first load opens the saved plan whose `MakeOn` is today.
- **Exporting** (`Exporting/`, RMS's): `ExcelExport` writes grids as they're shown through Syncfusion's grid converter (`Syncfusion.DataGridExcelExport.WPF`). A ViewModel asks through `ViewModelBase.ExportToExcel`; its view answers (`RegisterExcelExport`) with the grids to write.
- **Printing** (`Printing/`), as in RMS:
  - Syncfusion's `PrintPreview` pane runs over a `PrintManager` subclass (`LayoutPrintManager`), which lays the printout out again for every change of paper, margins or orientation. A printout is an `IPrintLayout`; `PrintPreviewWindow` offers one or more (`PrintChoice`), picked under the pane.
  - `PlanPrintLayout` is the Plan screen's, as RMS printed its Production Plan: what to make with its sales, the mixing sheet, the purchase requisition, the notes.
  - `PackPrintLayout` builds a session's pages:
    - The weighing sheet is blocks paginated by `PrintPagination` (copied from RMS). A mix's heading stays with its first table, and a table continued on a new page repeats its heading and header row.
    - The labels are a 3 × 7 grid per page.
  - `PrintPaneFit` and `PrintPaneTemplates` are RMS's, unchanged: they fit the pane to the app's 14 px text.
  - The job goes on the printer's own ticket (`JobTicket`), which RMS found Microsoft Print to PDF needs.
  - The window is themed before the pane goes into it. A `PrintPreview` already in a window when it's themed throws.
- **The Vim keys** (`Vim/`), TinapayanRMS's, less what TinapayanBMS has nothing for (undo, adding rows, `dd`, folders, Back and Forward):
  - **On or off**: `VimKeys.State.IsEnabled`. `App` registers the keys at startup (`VimKeys.Register`) and sets the state from `ISettingsStore.LoadVimKeys`. The Settings dialog's Keyboard card is `KeyboardSettingsViewModel`, which saves the choice and sets the state through the callback `CompositionRoot` gives it. While it's off, every handler returns at once.
  - **Where keys are caught**: class handlers on `Window`, so they run before any control, Syncfusion's number boxes included, and work in every window the app opens. Letters come from `PreviewTextInput`, already in the keyboard layout's characters, which beats a grid starting a cell edit for a letter. Keys that type nothing (Esc, Ctrl+R) come from `PreviewKeyDown`.
  - **How a key acts**: in a grid, most keys are raised as the key they stand for (`j` is Down), PreviewKeyDown then KeyDown, as a real press is, so the grid does its own thing. `gg`, `G`, `0` and `$` use the grid's own moves, through `MoveTo`. In a list that picks whole rows (`NavigationMode="Row"`), Syncfusion's `MoveCurrentCell` does nothing at all, so there `MoveTo` sets `SelectedItem` to the row's record, and the current cell follows. `gg` and `G` pass over group headings, and a row's hint uses `MoveTo` too. In a form, `j` and `k` move focus, since an arrow would step a number box. `GridCurrentCell` gives a grid a current cell before a key acts on it, except that a list that opens a row in a form is only given one on its selected row.
  - **The keymap** (`VimKeymap.Bindings`) is the one table: `VimKeySequence` reads keys from it and the cheat sheet (`?`, `:help`) is drawn from it. Where the keyboard is (`Place`) is worked out once per focus change, not per key. A field the keyboard arrives at is in Insert unless `j` or `k` brought it there. The one exception: when the keyboard leaves a window for another, such as a dialog, `VimKeys` remembers the element and its mode for that window (`LeftWindows`). When WPF gives that element the keyboard back as the dialog closes, it gets that mode back.
  - **The overlay** (`VimOverlay`) is one adorner on the window content's adorner layer: the link hints (`HintTargets` finds what's visible, a grid's rows read from its row axis; `HintLabels` makes the labels as Vimium does), the command line and the cheat sheet. `VisualTreeWalk` steps out of popups through `PlacementTarget`, so a cell's dropdown still counts as inside its grid.
  - **The command line**: `VimCommandLine.Parse` reads `:` commands, each with the shortest form it may be typed in. `VimCommands.Run` finds the screen's ViewModel by walking up the DataContexts from where the keyboard was, else from the tab showing (`IVimHost.CurrentScreen`), and runs its own command, so it asks and checks as the button does. A screen opts in through `ViewModels/IRecordScreen.cs`: `IRecordScreen` (`:w`, `:new`, `:delete`: Plan, Groups), `IPrintScreen` (`:print`: Prepare, Plan) and `IOpenByName` (`:e name`: Plan, Mixes, Groups, through `RecordNameMatch`: an exact name, then a start, then a part, ignoring case). `MainWindow` is the `IVimHost`: `gt`/`gT` (`VimTabs`), `:prepare` and the other screens (`AppScreen`), `:settings` and `:sync`.
  - **`VimExpression`** works out Ctrl+R `=`'s sum. Division keeps its decimals, unlike Vim's.
  - **The mode** (`VimModeIndicator`, bound to `VimState`) sits in each window's title bar while the keys are on.

## 5. Talking to TinapayanRMS

- **The contract.** `ApplicationCore/Rms/RmsContracts.cs` copies RMS's `Contracts/RecipeContracts.cs`, the records under `/api/v1`, as JSON in camelCase. A field RMS adds is ignored until it's copied here. RMS promises to add rather than rename or remove, and to start `/api/v2` otherwise. The endpoints are listed in RMS's developer manual, under "The Recipe API".
- **The client** (`Infrastructure/Rms/RmsRecipeClient`):
  - Reads the address and key from the view state (`RmsSettings.ReadFrom`) at every call, and sends the key as `X-Api-Key`.
  - Gives each call 20 seconds.
  - Turns what goes wrong into words for the screen:
    - a connection refused, a timeout, a 401, another error status, or an answer that isn't the API's JSON is `RmsUnavailableException`;
    - a 400 or 404 with RMS's `{ error }` is a `BusinessRuleException` with RMS's message;
    - an address that isn't an http(s) URL is refused before anything is sent.
- **The settings** are the Windows user's view state on this PC, TinapayanRMS's `IViewStateStore` (`JsonViewStateStore`, since 2026-11-28): `%LocalAppData%\TinapayanBMS\Maui\view-state.json`, string lists by key, read once and written whole. The Recipe API's address and key are `recipe-api` (`RmsSettings.ReadFrom` and `WriteTo`), the Vim keys `vim-keys`. A missing or unreadable file reads as empty, which gives `RmsSettings.Default` (`http://localhost:5290` with no key) and the Vim keys off.
  - `ViewStateSeed` copies the WPF app's `%LocalAppData%\TinapayanBMS\settings.json` in once, at the first start: its address and key, its Vim keys, and its Plan table (`kept-plan-table`, a `PlanDraft`), which the Plan screen opens in a New plan tab the first time. The old file is left as it was.
- **The copy** (2026-10-31). The screens read RMS's recipes from this database, never from RMS:
  - `RmsSync` reads everything first: `/categories`, `/ingredients`, `/boms`, `/materials`, `/mixes/details` (every mix with its lines in one call), `/products` and `/products/recipes` (with each product's packaging, price, cost and Wastage %). Only then does it hand the lot (`RmsRecipeCopy`) to `IRecipeCopyRepository.ReplaceAsync`, so RMS failing part way leaves the last copy whole.
  - `RecipeCopyRepository.ReplaceAsync` is one transaction under `pg_advisory_xact_lock`: two PCs syncing at once take turns. It empties the `recipe_*` tables with `ExecuteDeleteAsync`, adds the new rows and keeps the one `recipe_sync` row (when, and the counts). Saved plans are this app's own and aren't touched.
  - Nothing points into the copy: the mixes' parts keep RMS's ids, and packs are snapshots. So a mix taken out of RMS just drops out.
  - Its reads give the `Rms*` records, so the screens and `WorksheetRules.FromMix` read the copy as they read the API.
  - Only Settings (`/status`) and the sync talk to RMS.
- **Snapshots.** What a pack was weighed with, `Pack` and `PackLine` keep for good, whatever later syncs bring.

## 6. Data access

- **The DbContext** is `TinapayanBMSDbContext`. Every caller, from the app and `dotnet ef` to the tests, goes through `Configure`, which sets up:
  - PostgreSQL 18 on Npgsql;
  - snake_case names;
  - the ICU `case_insensitive` collation on every string;
  - `numeric(18,4)` for every decimal;
  - `timestamp without time zone` for every `DateTime`, which is the shop's local time.
- **Configurations** (`Configurations/`, one per entity) hold:
  - lengths;
  - enums stored by name;
  - the seeded Main, Dry and Wet groups;
  - the mix line parts' unique indexes (a part per group, and one rest part, filtered on `grams IS NULL`) and their grams check;
  - the packs' check constraints, and `Version` as `xmin` (`IsRowVersion`), as on saved plans;
  - the copy's tables, keyed by RMS's own ids (`ValueGeneratedNever`), their lines by their parent and order.
- **Repositories**:
  - Reads are `AsNoTracking`.
  - A write is one `SaveChanges`, which is its own transaction. `PackRepository.RecordAsync` saves a session, its packs and their lines together.
  - `SetStatusAsync` sets the `Version` the user's list was read at as the original value, so a concurrent change surfaces as `DbUpdateConcurrencyException`. It's turned into a `BusinessRuleException` (`PackRepository.ChangedElsewhereText`). `SavedPlanRepository` does the same, always writing the plan's row so that a change to its lines alone is checked too.
  - `RecipeCopyRepository.ReplaceAsync` is the one write of several statements, in a transaction of its own (see [Talking to TinapayanRMS](#5-talking-to-tinapayanrms)).
- **Migrations** come only from `dotnet ef migrations add`, never written or edited by hand. The **compiled model** comes only from `dotnet ef dbcontext optimize`, run after every model change. `CompiledModelTests` fail while it's stale.

## 7. Testing

- **TUnit, as TinapayanRMS's tests are** (since 2026-11-28; xUnit v3 before), with AwesomeAssertions, on Microsoft.Testing.Platform. `tests/Directory.Build.props` gives every `*.Tests` project `TUnit.Engine` and compiles in `tests/TestRunSettings.cs` (at most as many tests at once as processors, no HTML report) and `tests/HotReloadReruns.cs`; `Tests.Common` takes `TUnit.Core` only, staying a library. `tests/CLAUDE.md` has the rules for writing one.
- **TUnit runs every test in parallel**, a class's own tests included, unless a `[NotInParallel]` key holds them apart.
- **Real database, nothing mocked but RMS.**
  - Each database-backed project has its own database: `tinapayanbms_test_infrastructure` (and, with the port's screens, `tinapayanbms_test_presentation`), each with its own `DatabaseFixture` and `DatabaseCollection`.
  - The database is migrated once per run, and Respawn empties it before each test with a DELETE of each table, the seeded groups included, so a test adds the groups it needs (`PersistenceTestBase.AddGroupAsync`).
  - Every database test class inherits `PersistenceTestBase` and carries `[NotInParallel(DatabaseCollection.Name)]` and `[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]`.
- **RMS is the one stand-in.**
  - `FakeRmsRecipeSource` holds RMS's data in memory and can be made unreachable, all of it or only the product recipes (RMS going away part way through a sync). `AddProduct` makes a product of one section of a mix it holds.
  - A test fills it, then calls `PersistenceTestBase.SyncAsync`, which runs `RmsSync` into the test database as the app does. The screens then read the copy, so a test sets `Unavailable` after syncing to show a screen working with RMS off.
  - `RmsRecipeClientTests` answer through an `HttpMessageHandler` exactly as the Recipe API writes its JSON, and RMS's own `RecipeApiTests` check that side.
  - One test connects to a port where nothing listens.
- **Decimals** in a test's data come from a `[MethodDataSource]` method as `m` literals, never from an attribute's doubles; a set holding an array comes through a `Func<…>` (TUnit0046).

| Project | What it tests | Needs |
|---|---|---|
| `ApplicationCore.Tests` | `Rules/` (`MixDivider`, `MixLinePartRules`, `PackRules`, `ComponentGroupRules`, `WorksheetRules`); `Planning/` (`ProductionPlanRules` and `RecipeScalingRules`, ported from RMS's tests; `PlanSheetBuilder` with the requisition and money; `ProductionResults`, from RMS's `ProductionResultsAnalysisTests`; `SavedPlanRules`) | Nothing |
| `Infrastructure.Tests` | `Persistence/` (groups, mix line parts, packs, the copy, saved plans, the concurrency checks), `CompiledModels/`, `Services/` (`JsonViewStateStoreTests`, `ViewStateSeedTests`: the WPF app's settings.json brought over once, and the Recipe API kept in the view state; `FailureTests`, on the database), `Rms/` (`RmsRecipeClientTests`; `RmsSyncTests`, on the database) | PostgreSQL for `Persistence/` and `RmsSyncTests` |

The WPF app's `UI.Tests` went with it (at `wpf-final`). Their behaviours are written again as the port brings each screen: the screen states' in `Presentation.Tests`, the printouts' and the Vim keys' C# in `Components.Tests`, the page's scripts in `PageScripts.Tests`.

## 8. Common changes

- **Add a field to an entity**:
  1. Add the property and its configuration.
  2. Run `dotnet ef migrations add`, then regenerate the compiled model.
  3. Update PLAN.md's domain model.
- **Use a new field from the Recipe API**:
  1. Add it to RMS's contract and endpoint, with a test there.
  2. Copy it into `RmsContracts.cs`.
  3. Keep it in the copy: a column on its `Recipe*` entity, set in `RecipeCopyRepository.ReplaceAsync` and read back into the record. Then add the migration and regenerate the compiled model.
  4. Then use it. The screens read it from the copy after the next sync.
- **Add a screen**:
  1. Write a ViewModel on `ViewModelBase` with a `LoadCommand`, and a `UserControl` view whose constructor takes it and which holds an `ErrorToast` and a `SuccessToast`.
  2. Register the ViewModel in `CompositionRoot`. Add a `TabItemExt` to `MainWindow.xaml`. In `MainWindow`'s constructor, set the tab's content to the view and register its `LoadCommand` in `_loadCommands`.
  3. Add it to `AppScreen`, `MainWindow._screenTabs` and a `:` command in `VimCommandLine.Commands`. If it has something to save, print or open by name, implement `IRecordScreen`, `IPrintScreen` or `IOpenByName`.
  4. Write ViewModel tests, update the user manual, and check it in the app through the run skill.
- **Add a Vim key**: add its binding to `VimKeymap.Bindings`, which also puts it in the cheat sheet, and handle its `VimAction` in `VimKeys`. Add a test in `tests/…UI.Tests/Vim/` and a line in the user manual's Vim keys section.
