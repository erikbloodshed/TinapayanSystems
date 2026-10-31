# TinapayanPreweigh — Project Guide & Build Plan

Preweighing for Tinapayan Festival Bakeshoppe: a mix's ingredients weighed out ahead of mixing, split into component groups, and the packs tracked as inventory until they're used. Recipes come from TinapayanRMS.

## At a glance

- **What it is**: a Windows desktop app (WPF on .NET 11, Syncfusion, ReactiveUI) over PostgreSQL 18 through EF Core, started on 2026-10-31 at the user's request, in a repo of its own beside `../TinapayanRMS`.
- **Where recipes come from**: TinapayanRMS's **Recipe API** (`src/TinapayanRMS.RecipeApi` in the RMS repo), a read-only HTTP API on port 5290 of the PC holding the RMS database. The same PC reaches it at `http://localhost:5290`; another PC on the LAN at that PC's name or address. Each PC keeps the address in its Settings.
- **What it keeps**: its own database, `tinapayanpreweigh`, on whichever PostgreSQL server the shop picks (`Host=` in `appsettings.json`), so several Preweigh PCs can share one. RMS's database is never touched.
- **Status**: Phases 1 to 5 done (2026-10-31): the scaffold, the domain model, the Recipe API client, the Settings dialog, and the Prepare, Packs, Mixes and Groups screens. What comes next is in Open items.

## Decisions

The user's choices on 2026-10-31, over the alternatives offered:

- **A pack is one component group of one batch of one mix**: "Pandesal Dough, batch 1 of 2, Dry" is one pack with its own label and use-by time, "…, Wet" another. Over a pack per whole batch, or per ingredient.
- **The link to RMS is an API in RMS**, over Preweigh reading RMS's database directly. RMS's schema changes often, and the batches of a plan are worked out by RMS's own `ProductionPlanRules`, which Preweigh would otherwise have to copy. The API is read-only, on a connection PostgreSQL itself keeps read-only.
- **What to preweigh comes from any of three places**: mixes picked with their batches; a product and how many units of it; or a Production Plan saved in RMS (its day, its products, half batches or not). The last two ask RMS's `POST /api/v1/plan`, so the batches are the ones the Production Plan screen shows.
- **A repo of its own**, `../TinapayanPreweigh`, with its own solution, PLAN.md and manuals, rather than projects in the RMS solution.
- **No user tracking yet**: who weighed or used a pack isn't recorded.
- **One PC or several, the same PC as RMS or not**: undecided, so the design works either way.

## Tech stack

The same as TinapayanRMS, on the same versions: .NET 11 RC3 (pinned in `global.json`), C# with runtime async on, WPF, Syncfusion 35.1.42 with the Windows11Light theme recoloured to Catppuccin Latte Sky, ReactiveUI 26, EF Core 11 RC3 on Npgsql with snake_case names, Serilog to a rolling file, xUnit v3 with AwesomeAssertions and Respawn. Central Package Management, `latest-recommended` analyzers.

**Not taken from RMS**: Dapper (every read here is a simple EF Core query), FluentValidation (the few checks are `*Rules`), the shared-transaction unit of work (no save spans two repositories yet), and the navigation drawer (a handful of screens fit a tab strip). Each can come over when it's needed.

**Copied from RMS, with their history**: `Controls/AppWindow` and its three helpers (the chromeless window's fixes), `ErrorToast`, `SuccessToast`, `Themes/Palette.xaml`, `ViewModelBase` (without its unsaved-changes and Excel parts), `Failure`, `UnhandledErrorGuard`, `ReactiveUIBootstrapper`, `BusinessRuleException`, `DatabaseFixtureBase`, `ConfirmDeleteHandlerRegistration`, `NotNullToVisibilityConverter`, the printing helpers (`PrintPagination`, `PrintPaneFit`, `PrintPaneTemplates`, and `PackPrintManager` after `ProductPrintManager`), `TestClock`, `StaThread`, and the run skill's `driver.ps1`. Their comments keep RMS's dated notes, which say why each fix is there.

## Solution structure

```
TinapayanPreweigh.slnx
├── scripts/Setup-Database.ps1          — the role, the dev database, its pgpass line, the migrations
├── src/
│   ├── TinapayanPreweigh.Domain         — Entities/ (ComponentGroup, GroupAssignment, PrepSession, Pack, PackLine), Enums/
│   ├── TinapayanPreweigh.ApplicationCore
│   │   ├── Interfaces/                  — the repositories, ISettingsStore
│   │   ├── Rms/                         — the Recipe API's records (RmsContracts), IRmsRecipeSource, RmsSettings, RmsUnavailableException
│   │   └── Rules/                       — GroupResolver, PackRules, WorksheetRules, ComponentGroupRules, BusinessRuleException
│   ├── TinapayanPreweigh.Infrastructure — TinapayanPreweighDbContext and its design-time factory at the root
│   │   ├── Configurations/, Migrations/, CompiledModels/, Repositories/
│   │   ├── Services/                    — JsonSettingsStore
│   │   └── Rms/                         — RmsRecipeClient
│   └── TinapayanPreweigh.UI             — App, CompositionRoot, ReactiveUIBootstrapper, UnhandledErrorGuard, ConfirmDeleteHandlerRegistration at the root
│       ├── Views/                       — MainWindow (the tab strip), PrepareView, PacksView, MixesView, GroupsView, SettingsWindow, PrintPreviewWindow
│       ├── ViewModels/                  — ViewModelBase, Failure, ListSection, BatchText, PrepareViewModel (WorksheetLineRow, SourceOption, PlanOption), PacksViewModel (PackRow, StatusOption), MixesViewModel (MixRow, MixLineRow), GroupsViewModel (GroupRow, CategoryRow, IngredientRow, GroupOption), SettingsViewModel
│       ├── Controls/                    — AppWindow and its helpers, the toasts, GridPickSaving
│       ├── Converters/                  — NotNullToVisibilityConverter, PackUrgencyBrushConverter
│       ├── Printing/                    — PackPrintLayout, PackPrintManager; PrintPagination, PrintPaneFit, PrintPaneTemplates (RMS's)
│       └── Themes/, Assets/Icons/
└── tests/
    ├── TinapayanPreweigh.ApplicationCore.Tests — the rules, no database
    ├── TinapayanPreweigh.Infrastructure.Tests  — Persistence/, CompiledModels/, Services/, Rms/
    ├── TinapayanPreweigh.UI.Tests              — Fixtures/ (its database, StaThread), ViewModels/, Printing/
    └── TinapayanPreweigh.Tests.Common          — DatabaseFixtureBase, PersistenceTestBase, InMemorySettingsStore, FakeRmsRecipeSource, TestClock
```

## Domain model

- **ComponentGroup** (`Id`, `Name` unique ignoring case, at most 50; `SortOrder`; `UseByHours`, null for packs that keep, else 1 to 8,784): what a mix's ingredients are weighed into. **Main, Dry and Wet are seeded** (the user's examples: "wet, dry, main (flour, water, yeast, etc.)"), and like any other can be renamed or deleted. A group can't be deleted while anything is assigned to it (the repository says how many, and the FK is Restrict); a pack weighed into it keeps its `GroupName` (SetNull).
- **GroupAssignment** (`Scope`: `Category`, `Ingredient` or `MixLine`, stored by name; `RmsCategoryId`, `RmsIngredientId`, `RmsSubAssemblyId`, whichever the scope takes, checked by `ck_group_assignments_scope_ids`; `GroupId`; `CachedName`): puts an RMS ingredient category, an ingredient, or one ingredient in one mix in a group. One per thing per scope (three filtered unique indexes). The RMS ids can't be foreign keys: they're another database's. **`GroupResolver.Resolve`** takes the mix line's own, else the ingredient's, else its category's; with none the line is **Unassigned**. `Split` buckets a mix's lines by group in the groups' order, Unassigned last. It's a class rather than a static `*Rules`, because it indexes the assignments once for a whole worksheet.
- **PrepSession** (`PreparedAt`, `Source`: `Mixes`, `Product` or `Plan`; `SourceDescription`; `ForDate`, a saved plan's day): one press of Record Packs.
- **Pack** (`Id`, the label number; `PrepSessionId`; `RmsSubAssemblyId`; `MixName` and `RoleName` as RMS names them; `BatchNumber` from 1; `BatchFraction`, 1 or 0.5; `GroupId`/`GroupName`; `TotalGrams`; `PreparedAt`; `UseBy`, its group's hours after weighing; `Status`: `OnHand`, `Used` or `Discarded`; `ClosedAt`; `DiscardReason`, required for a discard; `Version`, PostgreSQL's `xmin`) and **PackLine** (`RmsIngredientId`, `IngredientName`, `Grams`, `SortOrder`): **a snapshot** of what was weighed, so a pack on the shelf reads the same whatever RMS's recipe becomes, and with RMS off. Check constraints keep `ClosedAt` set exactly when it isn't on hand and `DiscardReason` exactly when discarded.
- **`PackRules`**: `UrgencyOf` (expired, or due within `DueSoonWindow`, 2 hours), `CompleteBatches` (a batch counts while all its packs are on hand), `BatchFractions` (2.5 batches are 1, 1 and 0.5; anything but whole batches and a half is refused), `UseBy`, `PacksFor` (a pack per group per batch, a half batch weighing half of every line; refused while a line is Unassigned, naming the ingredients), `DiscardReason`.
- **Times** are the shop's local time, `timestamp without time zone`, as in RMS. **Grams** are `numeric(18,4)`.

## Application architecture

- **The Recipe API client** (`RmsRecipeClient`, behind `IRmsRecipeSource`) reads the address and key from the settings at every call, so a new address works at once. One `HttpClient` for the app's life, with its connections renewed every 5 minutes; each call times out after 20 seconds (a plan reads every product in RMS). What goes wrong is worded for the screen: nothing listening, too slow, a key refused, or something else at the address (`RmsUnavailableException`); a 400 or 404 is RMS's own refusal (`BusinessRuleException`); an address that isn't a web address is refused before anything is sent.
- **Settings** (`JsonSettingsStore`): `%LocalAppData%\TinapayanPreweigh\settings.json`, this Windows user's on this PC, since each PC may reach the RMS PC by a different address. A file that can't be read gives the defaults. The Settings dialog's **Save and Test** saves and then asks RMS's `/status`; a failure still saves, and says "Saved." first.
- **Several PCs**: they share the one Preweigh database. A pack's status change is checked against the `xmin` the user's list was read at, so one made over another PC's is refused ("Another PC changed this pack since the list was read. Refresh, then try again."). There's no change notification: other PCs see changes when they refresh, as in TinapayanHub. **Each PC needs to reach the database**: on the server, `listen_addresses` and a `pg_hba.conf` line for the LAN, the port open in Windows Firewall, and on each PC a pgpass line for the role. Not set up yet (open item).
- **Startup** is RMS's: the log, the licence, the control defaults, the theme, the host, the main window, and a warning when the database is missing migrations.

## Build plan

| Phase | What | Status |
|---|---|---|
| 0 | RMS's Recipe API (in the RMS repo) | Done 2026-10-31 |
| 1 | The scaffold: solution, build files, domain model, first migration, compiled model, repositories, Recipe API client, Settings dialog, tests, docs, run skill, database setup script | Done 2026-10-31 |
| 2 | **Mixes** screen: RMS's mixes by role, the picked mix's lines split by group, a group picker on a line (a mix-line assignment) | Done 2026-10-31 |
| 3 | **Groups** screen: the groups (name, order, use-by hours), each RMS ingredient's group and where it comes from, each category's default group | Done 2026-10-31 |
| 4 | **Prepare** screen: the three sources, the worksheet by mix and group, Record Packs, the printed sheet and one label per pack | Done 2026-10-31 |
| 5 | **Packs** screen: packs on hand by mix (expired and due-soon highlighted, complete batches counted), Use, Discard with a reason, Undo, a pack's lines | Done 2026-10-31 |

### Log

| Date | What |
|---|---|
| 2026-10-31 | **Phase 1.** The repo, git initialised on `main`. Domain model and `InitialCreate` (component groups seeded Main, Dry, Wet), compiled model. Repositories for groups, assignments and packs; `GroupResolver`, `PackRules`, `ComponentGroupRules`; `RmsRecipeClient` and `JsonSettingsStore`; the shell window with a Getting Started card and the Settings dialog. 40 tests pass without a database (rules, compiled model, settings file, the Recipe API client, the Settings ViewModel). The 12 persistence tests wait on the database: creating its role and pgpass line needs the user (`scripts/Setup-Database.ps1`). |
| 2026-10-31 | The database was set up, and all 52 tests pass, the persistence ones included. **Phase 2, Mixes.** <ul><li>The main window's Getting Started card gave way to a tab strip, as RMS's. A tab loads whenever it's shown, and again after Settings closes.</li><li>`MixesViewModel` lists RMS's mixes by role, and splits the picked mix's lines by group through `GroupResolver`, Unassigned last, with a note naming the unassigned ingredients. Each line says where its group comes from.</li><li>A line's group picker saves a mix-line assignment at once. Picking the group its ingredient or category gives it anyway takes that assignment away rather than storing a duplicate. **Use Ingredient's Group** takes it away too.</li><li>Both grids are grouped by `ListSection` keys, which sort by their own order.</li><li>The UI tests have their database now (`tinapayanpreweigh_test_ui`): 8 Mixes tests. Checked in the app against the shop's RMS data; the dev database was left as it was.</li></ul> |
| 2026-10-31 | **Phase 3, Groups.** <ul><li>The groups' list and form (name, order, use-by hours or *Keeps*), with New, Save and Delete. Delete asks first, and the repository refuses it while anything is assigned to the group.</li><li>RMS's categories, each with a group picker (or *No group*), and RMS's ingredients, each with a picker for a group of its own (or *Its category's*), where it goes, where that comes from, and how many mixes pick otherwise. The ingredients can be searched and narrowed to the unassigned.</li><li>The groups show even when RMS can't be reached.</li><li>The Mixes screen's pick-and-save code became `Controls/GridPickSaving`, used by all three picker grids. "None" in a picker is `GroupOption.NoneId` (0), since a ComboBox matches null values unreliably.</li><li>`ConfirmDeleteHandlerRegistration` copied from RMS.</li><li>10 Groups tests. The screen was checked in the app; its pickers weren't clicked through, as the PC's screen locked, but they run on the steps already checked on Mixes.</li></ul> |
| 2026-10-31 | **Phase 4, Prepare.** <ul><li>The worksheet from mixes picked (whole batches and a half on top), a product and its units, or a saved plan, the last two through RMS's `POST /plan`, made ingredients included as `Made ingredient` mixes of 1 batch. Each mix's lines are grouped by mix, then by group.</li><li>A note names the unassigned ingredients, and another shows what RMS noted while planning.</li><li>`WorksheetRules` (`FromMix`, `FromPlan`, `SessionFor`): Record Packs is refused while any line of any mix is Unassigned, naming them all at once. It confirms first, reads the groups again, stamps the time from a `TimeProvider`, saves, empties the worksheet and opens the printout.</li><li>Printing as RMS prints: Syncfusion's `PrintPreview` over `PackPrintManager`. The weighing sheet has a table per mix and group, with a whole batch's and a half batch's grams, the pack numbers and the use-by, paginated by RMS's `PrintPagination`. The labels go 21 to an A4 page.</li><li>`PrepSession.SourceDescriptionMaxLength` moved to the domain; the model is unchanged.</li><li>6 worksheet rules tests, 9 Prepare tests (recording into the test database), 2 layout tests.</li><li>Checked in the app against the shop's RMS: a mix added, a product (Asado Roll × 40) planned. Nothing was recorded in the dev database, since all its ingredients are Unassigned and the packs would be real. The sheet and labels were checked as rendered pages, not through a printer.</li></ul> |

| 2026-10-31 | **Phase 5, Packs.** <ul><li>The packs by mix, those on hand by default (or used, thrown away, all), with each mix's complete batches (`PackRules.CompleteBatches`) and a count of the on hand, expired and due soon.</li><li>The Use by cell is red with *Expired* once past, and yellow with *Due soon* in its last 2 hours (`PackRules.UrgencyOf`), drawn by a template column through `PackUrgencyBrushConverter` from the palette's tokens.</li><li>The pack picked shows its details and lines. Use, Use Batch (the batch's other packs on hand too), Discard with a reason, Undo (the last of those), and Put Back (any closed pack picked). Each change is checked against the version the list read; the list is read again after every change.</li><li>2 more rules tests, 7 Packs tests.</li><li>Checked in the app on the UI test database, seeded with sample packs (the build's settings pointed there for the check, then put back): the marking, the details, Use, Use Batch, Undo and the Used view. The dev database wasn't touched.</li></ul> |

### Open items

- **Packs reads every pack** to count complete batches, used and thrown away ones included. Fine for now; once there are many thousands, read only the batches with a pack on hand, or archive old sessions.
- **Every ingredient is Unassigned in the dev database**, since nothing has been assigned yet: the shop gives each category its group on the Groups screen.
- **The print window and a real printer** haven't been tried, since that needs packs recorded in the shop's database. The first real Record Packs will show it. The labels assume A4 label sheets of 3 × 7; a label printer would want a page per label (open).
- **Several PCs on one database**: `listen_addresses`, `pg_hba.conf`, the firewall, and a pgpass line on each PC, written up as a script or a manual section once the shop decides where Preweigh runs.
- **An icon of its own** (it has RMS's for now).
- **Later, from the plan**: recording the actual weighed grams against the target; a scale connection; barcode labels; staff names; linking packs to TinapayanHub stock; RMS showing packs on hand in its Production Plan; telling when a mix changed in RMS since a pack's snapshot.

## Conventions

TinapayanRMS's, unless this file says otherwise: folder = namespace, grouped by kind; migrations only from `dotnet ef migrations add`; the compiled model regenerated after every model change; a failure shown on its screen, never escaping it; labels on the left of their inputs; a Syncfusion control never restyled with a `Style`; tests on a real database, the only stand-in being RMS itself; decimals never from a `double`; a user-visible change updates the user manual in the same change.
