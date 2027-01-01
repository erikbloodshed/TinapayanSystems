# TinapayanBMS — Developer Manual

How the code is put together and how to work on it. The design decisions and their reasons are in [PLAN.md](../PLAN.md); the app as users see it is in the [user manual](user-manual.md). TinapayanBMS follows [TinapayanRMS](../../TinapayanRMS)'s conventions, and is being ported to the window TinapayanRMS has (PLAN.md, "The port to .NET MAUI Blazor Hybrid"): RMS's developer manual explains the shared parts at length, its "The UI layer" above all.

## Contents

1. [Prerequisites](#1-prerequisites)
2. [Getting started](#2-getting-started)
3. [The solution](#3-the-solution)
4. [Architecture](#4-architecture)
5. [Talking to TinapayanRMS](#5-talking-to-tinapayanrms)
6. [Data access](#6-data-access)
7. [Testing](#7-testing)
. [Releasing](#9-releasing)

---

## 1. Prerequisites

- **Knowledge**: C#, Blazor components and Razor, EF Core, and PostgreSQL basics. .NET MAUI only as far as the window's host (`src/TinapayanBMS.Maui`), which is TinapayanRMS's.
- **Software**:
  - the .NET 11 SDK pinned in `../global.json` (11.0.100), with the .NET MAUI workload (`dotnet workload install maui-windows`);
  - PostgreSQL 19 on `localhost:5432`, with its `postgres` superuser in your `%APPDATA%\postgresql\pgpass.conf` for the setup script;
  - the `dotnet-ef` tool;
  - the `SYNCFUSION_LICENSE_KEY` user environment variable, which the app's build compiles in;
  - Microsoft Edge, which `Tinapayan.Shared.PageScripts.Tests` drives, and Node.js, which the `run-tinapayanbms` skill drives the window with;
  - a checkout of `../TinapayanRMS`, to run its Recipe API.

## 2. Getting started

1. **The database**: `powershell -ExecutionPolicy Bypass -File scripts/Setup-Database.ps1`, TinapayanRMS's.
   - It creates the `tinapayanbms` role (`LOGIN CREATEDB`, with a random password: a restore and a backup's proof make databases of their own) and puts that password in your pgpass.conf.
   - The app makes the `tinapayanbms` database and applies the migrations itself the first time it opens (`DatabaseUpdater`), and asks for a password to set; `dotnet ef database update` does the migrations by hand.
   - Running it again is safe.
2. **The Recipe API**: in `../TinapayanRMS`, run `dotnet run --project src/TinapayanRMS.RecipeApi`, then check it with `curl http://localhost:5290/api/v1/status`.
3. **Build, test, run**: see the commands below. In the app, Settings → Recipe API's **Save and Test** should say TinapayanRMS answered.

| Task | Command |
|---|---|
| Build | `dotnet build TinapayanBMS.slnx` |
| Run the app | `dotnet run --project src/TinapayanBMS.Maui` |
| All tests | `dotnet test --solution TinapayanBMS.slnx` |
| The tests a change reaches | `pwsh -ExecutionPolicy Bypass -File scripts/Test-Changed.ps1` |
| One test class | `dotnet test --project tests/TinapayanBMS.ApplicationCore.Tests --treenode-filter "/*/*/PackRulesTests/*"` |
| Add a migration | `dotnet ef migrations add <Name>` |
| Apply migrations | `dotnet ef database update` |
| Regenerate the compiled model | `dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanBMS.Infrastructure.CompiledModels` |
| Query the database | `& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h localhost -U tinapayanbms -d "dbname=tinapayanbms options=-csearch_path=bms"` |

**A change is done** when:

- the solution builds with no warnings;
- every test passes;
- a new migration applies cleanly;
- the compiled model is regenerated after a model change;
- a screen it changed was checked in the app's window (the `run-tinapayanbms` skill);
- the user manual follows a change users can see;
- this manual follows a change to anything it describes.

## 3. The solution

| Project | Target | References | Contents |
|---|---|---|---|
| `src/TinapayanBMS.Domain` | `net11.0` | Nothing | `Entities/`, `Enums/` |
| `src/TinapayanBMS.ApplicationCore` | `net11.0` | Domain | `Interfaces/`, `Planning/`, `Rms/`, `Rules/` |
| `src/TinapayanBMS.Infrastructure` | `net11.0` | Domain, ApplicationCore; EF Core on Npgsql | The DbContext pair, `DatabaseHost` and `InstallationSettings` at the root; `Configurations/`, `Migrations/`, `CompiledModels/`, `Repositories/`, `Services/`, `Rms/` |
| `src/TinapayanBMS.Presentation` | `net11.0` | Domain, ApplicationCore; DynamicData, System.Reactive | The screens' states: `App/` (`MainWindowState`, `SyncState`, RMS's sign-in, backups and `QuickFindState`), `Settings/` (`RecipeApiState`, `KeyboardState`, `OrderSettingsState` (the stores and the cut-off), `StaffSettingsState`, RMS's `SecurityState` and `DatabaseBackupsState`), `Groups/` (the first record view), `Orders/`, `StandingOrders/`, `BatchSheets/`, `DailyChecks/`, `Batches/`, `Mixes/`, `Products/`, `Packs/`, `Trees/` (RMS's lists), `Shared/` (TinapayanRMS's `ObservableState`, `ScreenState`, `RecordViewState`, `RecordScreenState`, `ScreenCommand`, `TableRows`, `UndoHistory`, `RecordTabs` and the rest; `AppScreen`, `AppIcon`) |
| `src/TinapayanBMS.Components` | `net11.0`, a Razor class library | Presentation, Infrastructure; Syncfusion Blazor | The screens: `Pages/`, `Layout/`, `Shared/`, `Vim/`, `wwwroot/` (`app.css`, `css/`, `syncfusion.js`; `base.css`, `app.js` and `vim.js` are `Tinapayan.Shared.Components`'); `ServiceRegistration` and `StartupTasks` at the root |
| `src/TinapayanBMS.Maui` | `net11.0-windows10.0.19041.0` | Components; .NET MAUI | The window: `MauiProgram`, `App` and `Platforms/Windows/`, over `Tinapayan.Shared.Windows`; `wwwroot/index.html`, `appsettings.json` (built in, and linked by Tests.Common), `Resources/AppIcon/` |
| `tests/TinapayanBMS.ApplicationCore.Tests` | `net11.0` | ApplicationCore | The rules and the planning (`Rules/`, `Planning/`), no database |
| `tests/TinapayanBMS.Infrastructure.Tests` | `net11.0` | Infrastructure, Tests.Common | `Persistence/` (database), `CompiledModels/`, `Services/`, `Rms/`, `InstallationSettingsTests` |
| `tests/TinapayanBMS.Presentation.Tests` | `net11.0` | Presentation, Tests.Common | The screen states, on their own database: `App/`, `Settings/`, `Shared/`, `Fixtures/` (`UiThread`, `Settle`) |
| `tests/TinapayanBMS.Components.Tests` | `net11.0` | Components, Tests.Common; bUnit | The components rendered with bUnit, no database: `Architecture/`, `Layout/`, `Printing/`, `Shared/`, `Vim/`, `Fixtures/` (`AppServices`, `FakeAppWindow`) |
| `tests/TinapayanBMS.Tests.Common` | `net11.0` | Infrastructure; Respawn | `DatabaseFixtureBase`, `PersistenceTestBase`, `InMemoryViewStateStore`, `FakeRmsRecipeSource`, `TestClock`. A plain library, not a test project. |

The WPF app, the projects TinapayanBMS.UI and TinapayanBMS.UI.Tests, is at the tag `wpf-final`: read it with `git show wpf-final:<path>`.

**Folders are namespaces**, grouped by kind. Only app-startup plumbing and the DbContext pair sit at a project root.

**Build settings** are in `../Directory.Build.props` (target frameworks, analyzers, runtime async, code style and doc comments checked in the build, the banned APIs of `../BannedSymbols.txt`), `tests/Directory.Build.props` (the test packages, for `*.Tests` projects only) and `../Directory.Packages.props` (every package version, shared by the business's four apps, so on TinapayanRMS's). `../.editorconfig` and `../.globalconfig` are RMS's; `../.editorconfig` marks `Migrations/` and `CompiledModels/` as generated code.

**Other files**:

- `scripts/Setup-Database.ps1` (the role and its pgpass line; with `-Backup`, a new PC's data from a backup) and `scripts/Reset-Password.ps1` (clears a forgotten password): TinapayanRMS's.
- `scripts/Remove-TinapayanBMS.ps1` takes the app and its data off a PC for good, `scripts/Undo-Update.ps1` goes back from a bad update and `scripts/Test-Setup.ps1` tries the setup on a test copy. These, `Setup-Database.ps1` and `Reset-Password.ps1` are the business's shared ones in `../Shared/installer/scripts`, told what this app is by `installer/app.psd1`.
- `scripts/Test-Changed.ps1` (only the test projects a change reaches, skipping those that passed on it), `scripts/Watch-Tests.ps1` (a class rerun on each save, by hot reload) and `scripts/Watch-App.ps1` (the window under `dotnet watch`, a saved screen shown in it within seconds, on `tinapayanbms_watch`, a working copy of the dev database, which installing the app makes read-only): the repository's `../scripts/`, for this app.
- `../.github/dependabot.yml` (the weekly updates, grouped as the packages must move, for the business's four apps). Before every push the repository's `../scripts/Check-BeforePush.ps1` runs the tests it can affect, in every app it reaches; after it GitHub checks the build with warnings as errors, the missing-migration check and the whole suite: `../.github/workflows/ci.yml` (the repository's ADRs 0009 and 0010).
- `.claude/skills/` (`run-tinapayanbms` for driving the window: TinapayanRMS's driver, on port 9223, with the window on the secondary monitor and the user's view state put back after; Syncfusion's Blazor skills, installed by `apm install` from `apm.yml` and kept out of git) and `.mcp.json` (Syncfusion's Blazor documentation server, `syncfusion-blazor`).

## 4. Architecture

### Layers

As TinapayanRMS's, without its UseCases and Pricing layers (the user's choice for the port): the screen states hold ApplicationCore's interfaces.

- **Domain**: the entities.
- **ApplicationCore**: the rules, pure, throwing `BusinessRuleException` (`MixDivider` is a class because it indexes the mixes' parts once); the repository interfaces; the planning; the Recipe API's records, `IRmsRecipeSource` and `RmsSync`.
- **Infrastructure**: the DbContext, the repositories, the view-state file, the Recipe API client.
- **Presentation**: the screens' states, plain classes with no UI framework.
- **Components**: the Blazor pages, the layout and what the screens share, and `ServiceRegistration`, the composition root, the one place above Infrastructure that sees it.
- **Maui**: the window.

`LayerTests` holds the references there, and checks that no layer below Components uses a UI framework, nor one below Presentation the screens' Rx or DynamicData.

### Startup

TinapayanRMS's (its developer manual, "Startup"). Windows starts the WinUI app (`Platforms/Windows/App.xaml.cs`), which claims the one copy (below) and hooks the window thread's unhandled exceptions, then `MauiProgram.CreateMauiApp`:

1. turns Syncfusion's telemetry off, and gives the app its number culture (`NumberCulture.Apply`);
2. starts the Serilog log in `%LocalAppData%\TinapayanBMS\Maui\logs\tinapayanbms-<day>.log` (31 days kept), and watches what fails with nothing to catch it (`UnhandledFailures.Watch`);
3. points WebView2 at a folder of this copy's own, `%LocalAppData%\TinapayanBMS\Maui\WebView2\<the copy's key>`;
4. registers the Syncfusion licence, the key the build compiled in, else `SYNCFUSION_LICENSE_KEY`;
5. reads the configuration: `appsettings.json`, built into the app; then `installation.ini` beside the app, whose `[Database] Name=` and `Server=` go over its connection string (`InstallationSettings`, in `Tinapayan.Shared.Postgres`; setup writes it); then environment variables (`ConnectionStrings__Default`) over both;
6. registers the services (below), and the window's own: the file dialogs (`IFileDialogs`) and its frame (`AppWindowChrome`, as `IAppWindow`); and hooks the window's creation and messages (`WindowsWindow`: chromeless, 1400 × 800 in the middle of the monitor the mouse is on, and asking about unsaved changes before it closes);
7. in a Debug build, starts signed in when `TINAPAYANBMS_SIGNED_IN` is `1`, with no auto-lock, for a check driven by script (the run skill), which can't know the password; a Release build has no such path;
8. starts the background work (`BackgroundWork`), the hosted services a web host would start: `StartupTasks`, which makes the database ready for this version, then syncs, and beside that takes the day's backup (below).

A failure in any of that is logged, a message box says why and where the log is (`StartupMessage`), and the app ends. The window is `App`'s, over `MainPage`, a `BlazorWebView` filling it with `wwwroot/index.html`, which links the screens' styles and scripts from `_content/TinapayanBMS.Components/`. Blazor starts once Syncfusion's scripts for the screens' components are in: `syncfusion.js` lists them, and the screens' JS initializer (`TinapayanBMS.Components.lib.module.js`) holds Blazor's start for them. As the window closes, `App` stops the background work, flushes the log and ends the process.

**One copy at a time**, as in RMS: one copy per folder within a Windows sign-in (`SingleInstance`, a named mutex: a second copy brings the first one's window forward and exits), and one for the PC across sign-ins (`OneCopyPerPc`: the app open in another Windows session refuses the start, saying so). A copy built from source runs beside an installed one.

### Services, scopes and lifetimes

`ServiceRegistration.AddTinapayanBMS`:

- **The database** through `DatabaseHost.AddTinapayanBMSDatabase` (Infrastructure): the DbContext factory, the repositories, one `HttpClient` (its connections renewed every 5 minutes) with `IRmsRecipeSource` (`RmsRecipeClient`) on it, `RmsSync`, and `TimeProvider.System`. Each repository call makes its own short-lived context from the factory: a screen state outlives any one call, and two screens loading at once would otherwise share a context.
- **The view state** (`IViewStateStore`, `JsonViewStateStore`), seeded once from the WPF app's settings (`ViewStateSeed`), and Serilog's logger: singletons.
- **`SyncState`, `AppStatus`, `AppLock`, `DatabaseReadiness` and `AutomaticBackups`**: singletons, so every page shows the one sync, the one set of banners and the one lock, and the database is made ready once. So are `IDatabaseBackups` (`DatabaseBackups`, in `DatabaseBackups.DefaultFolder`, with pg_dump and pg_restore from `Backups:ToolsFolder` when it's set) and `IDatabaseUpdater` (`DatabaseUpdater`), registered here rather than in `DatabaseHost`, as RMS's are.
- **The screen states**, scoped: in Blazor Hybrid a scope is a page the web view loads, so a screen keeps its state from one visit to the next until the page is loaded again. `DatabaseBackupsState` is an `IBusyWork` too, which keeps the window open while it works.
- **The page's hosts**, scoped: `Notices` (toasts), `Confirmations`, `Prompts`, `ScreenReloads`, `UnsavedChangesGuard`, and `IPagePrinter`.
- **`StartupTasks`**, a hosted service, started once the app is built.

`ServiceRegistrationTests` resolves each one, so a missing registration fails a test rather than the window. The components run on the window's UI thread, and so do the screen states; what changes on another thread (`SyncState`'s `Finished`, raised on the sync's thread) is handled through `InvokeAsync`, or a `RedrawGate`.

### Failures

A failure never escapes a screen, as in RMS:

- A screen state acts through `RunSafelyAsync` and loads through `LoadSafelyAsync` or `LoadLatest` (`ScreenState`): what went wrong shows on its screen, worded by `Failure.Of`, and is logged, a refusal as a warning and anything else as an error.
- `Failure.Of` (`Tinapayan.Shared.Core`) words it: a rule's refusal as written, an `UnavailableException` (RMS, SMS or MMS out of reach) as written, and the database's errors by their SQLSTATE, read through .NET's own `DbException`, so the screens need no Infrastructure. `FailureTests` checks each case against real errors.
- A component that throws as it draws is caught by `ScreenErrorBoundary`, around each screen, which says so in the screen's place; the window goes on. What nothing catches is logged (`UnhandledFailures`).

### The window

`Layout/MainLayout` wraps every screen:

- **The title bar** (`TitleBar`), drawn by the page, as the window is chromeless: the heading (`MainWindowState.Heading`) on the left; on the right, the Vim keys' mode while they're on, when the copy of RMS's recipes was made (`SyncState.SyncedText`), **Sync**, **Lock**, **Back** and **Forward**, then **Minimize**, **Maximize** and **Close**. Locked, it keeps only the app's name and the window's buttons. `app.js` (`watchTitleBar`) tells the window where the bar and its buttons are, and the window makes the rest of the bar its caption, which Windows itself drags, snaps and double-clicks. So anything clickable added to the bar must be a `button`, `a` or `input`, and nothing else on it shows a tooltip.
- **The activity bar** (`ActivityBar`): an icon a screen down the left edge, **Orders**, **Standing Orders**, **Prepare**, **Batch Sheets**, **Daily Checks**, **Stock**, **Plan**, **Packs**, **Batches**, **Mixes**, **Groups**, **Products**, then **Settings** at the foot, each a `NavLink` matched by the address's start, its name in a tooltip read from its `data-title`.
- **The banners** (`AppStatus`), shown once signed in: the database not ready, automatic backups failing, a backup that wouldn't prove, and the reminder to set Also Copy To. **The hosts** for what any screen can show: `NoticeHost`, `ConfirmationHost`, `PromptHost`, and the tooltips (`Tooltips`).
- **The sign-in gate**: until the window has been signed in to, `MainLayout` draws no screen at all, only `SignInScreen`; locked again after that, the screens stay as they were but `inert`, under the panel, and no address can be moved to.

**Every screen is an address** (`prepare`, `plan`, `packs`, `mixes`, `groups`; `/` opens Prepare), and Back and Forward are the web view's history: the title bar's arrows, Alt+Left and Alt+Right, and the Vim keys' `H` and `L`. **Settings** is a screen too, under the gear: `SettingsLayout` lists its pages down the left (`SettingsTabs`), each at an address of its own (`settings/recipe-api`, `settings/keyboard`), beside the one showing under its name. `Pages/Settings/_Imports.razor` puts every page there in that layout, so a new one only goes on `SettingsTabs`' list.

**Closing the window** asks `UnsavedChangesGuard` first (`WindowsWindow`): about each record tab with changes, and it stays open while work that closing would cut short runs (`IBusyWork`). Windows' own shutdown gets the same answer.

### The sync

- **`SyncState`** (Presentation, one for the app) runs `RmsSync`, then TinapayanSMS's sales orders (`SmsOrderImport`, below in "Taking sales orders from TinapayanSMS"), one sync at a time: a sync asked for while one runs is the one running. It keeps the last sync (`Last`, read with `LoadAsync`) and says what each one came to through `Finished`: what an announced one copied, or why any one failed. A failure no page heard of, such as the start's, before the window has drawn, it keeps for the first page that asks (`TakeUnshownFailure`).
- **When**: once the database is ready (`DatabaseReadiness`), `StartupTasks` reads when the copy was last made and syncs quietly, then every 30 minutes (`SyncEvery`), asking each time whether the database is ready, so nothing is synced into one a newer copy updated, and a Try Again on the sign-in panel that makes it ready lets the syncs start; the title bar's **Sync** and the Vim keys' `:sync` sync and say what they copied (`SyncCommand`); Settings → Recipe API's **Save and Test** syncs quietly after saving, as the address may be new.
- **After each sync**, `MainLayout` shows its message as a toast, then asks `ScreenReloads` to reload the screen showing (`ScreenBase` runs its `LoadCommand`), so a recipe changed in RMS shows. A failure that comes while the window is locked is held, and shown once it's signed in to.

### Signing in

TinapayanRMS's (its developer manual, "Signing in"):

- **One password for the app**, in `access_settings` (`AccessSettings`, one row), kept as a salted PBKDF2-HMAC-SHA256 hash with the iterations it was made with (`PasswordRules`: 600,000 now, so raising them leaves older hashes working), checked in constant time, off the UI thread. `AccessSettingsRepository` sets the first one, refuses a second "first", and changes it given the current one.
- **`AppLock`**, one for the process, is whether the window is locked, and whether it was ever signed in to. The window opens locked; `SignInState` (the panel's state) waits for `DatabaseReadiness`, then asks for the password, or for one to be set while there's none. Five wrong tries make the next wait 30 seconds.
- **Locking again**: the title bar's Lock, or the auto-lock: `MainLayout` hears of a key, click, scroll or mouse move every ten seconds at most (`app.js`, `watchActivity`), and checks every half minute whether the window has been idle for Settings → Security's minutes (`AutoLockMinutes`, 0 for never). While locked, `app.js`'s `lockKeys` lets no key reach the screens under the panel.
- **A forgotten password** is cleared by `scripts/Reset-Password.ps1`, on the PC that holds the database.

### The database updating itself, and backups

TinapayanRMS's (its developer manual, "The app updates its own database" and "Backups"), without its data upgrades, which TinapayanBMS has none of:

- **`DatabaseReadiness`** runs `IDatabaseUpdater` once per start, before anything reads the database: `DatabaseUpdater` puts back a restore a version from before 2026-12-12 left cut short (`IDatabaseBackups.RecoverInterruptedRestoreAsync`), makes a database that isn't there with every migration, gives one that holds only other apps' sections the app's own, takes one from before the app had a section in (its tables in `public`, after a backup: `DatabaseSections.TakeInAsync`), backs one that's behind up (`BackupKind.BeforeUpdate`) before it migrates it, and refuses one a newer copy updated, or another app's (`BackupRules`), with nothing changed. EF Core's migration lock keeps two PCs opening at once from both applying them. A failure shows in the sign-in panel, with Try Again, and in the banner.
- **`DatabaseBackups`**, over the shared `PostgresBackups` (`../Shared/src/Tinapayan.Shared.Postgres`), runs pg_dump and pg_restore (`PostgresTools`) on connections of its own to the maintenance database, into `%ProgramData%\TinapayanBMS\Backups`, private to the Windows user who uses the app, SYSTEM and the Administrators (`BackupFolder`: a backup holds the whole database, and restoring one runs whatever SQL it holds). A folder open to every Windows user, as the app made it until 2026-12-12, is closed by its owner's next backup, the files in it too; one another Windows user owns isn't used, even by an administrator, and says so. A restore goes into a scratch database first, is checked and brought up to date there, and only then is brought across and takes the app's section's place; a safety backup (Before restore) is taken first. A backup is of the app's section of the database alone (the schema `bms`, which every connection names as its Search Path: the repository's `../docs/adr/0002-one-database-a-section-an-app.md`), and a restore swaps that section alone, in one transaction (`SwapInAsync`), so one cut short changes nothing and the business's other apps carry on. `RecoverInterruptedRestoreAsync` puts back what a restore by a version from before 2026-12-12 left when it was cut short. Backups and copies out take turns.
- **`AutomaticBackups`** takes the day's backup as the app starts and checks hourly (the newest 14 automatic ones kept), copies a new one to Also Copy To's folder (kept in the view state), and once a week proves the newest by restoring it into `<database>_proving` and counting its groups, packs, saved plans and copied mixes (`BackupProof`), under an advisory lock of its own ("TBMP"): only ever a backup the app recorded taking for this Windows user, with its SHA-256, in the view state (`TakenBackups`, key `backups-taken`), restored from a private copy that still matches it (`BackupRules.NotAsTakenText` otherwise), since nobody asks for that restore. A file dated more than a day ahead counts for nothing (`BackupRules.IsFutureDated`). What failed is kept in the view state, so a banner still says it after a restart.
- **Settings → Database** is `DatabaseBackupsState`: Back Up Now, Copy To, Restore, Restore from File, Also Copy To. After a restore the page loads again (`AppStatus.AnnounceRestore`, `Restored`), so every screen is built afresh over the restored data.

### Screen states and pages

- **A screen's state** is a `ScreenState` (`Tinapayan.Shared.Presentation`), with RMS's rules (its developer manual, "Screen state"): a property's setter only does what follows a write; the user's edit is a method the page calls; a load fetches, then merges into what's shown; an `SfGrid`'s rows are a `TableRows` filled with `ReplaceWith`, inside a `SelfDrawn`. A part with a job of its own is a class of its own over `IScreenPartHost`, so a state takes at most 6 things through its constructor and a file is at most 700 lines (`ConstructorDependencyTests`, `FileSizeTests`).
- **A screen's page** inherits `ScreenBase<TState>`, which injects the state as `State`, redraws when it says it changed (through a `RedrawGate`, which takes a burst of changes as one redraw), runs its `LoadCommand` as the page first draws and after each sync, and tells the Vim keys it's the screen on show.
- **What the screens type into** is RMS's shared components (`TextField`, `NumberField`, `PickField`, `LineGrid`), never a Syncfusion input or an `<input>` of the page's own; buttons are `CommandButton`s over a `ScreenCommand`. CLAUDE.md's "UI work" has the rules.

### Record views

TinapayanRMS's (its developer manual, "Pages and their parts" and "Editing, undo and Save"), with saved versions on `xmin`:

- **A record view** (`RecordViewState<TForm>`) is a list beside a strip of tabs (`RecordTabs`), each tab a form of its own (`RecordScreenState<TSnapshot>`, an `ITabForm`) with its own undo and unsaved changes. A pick in the list opens in the preview tab, which the next pick takes over while it holds nothing unsaved (`PreviewSlot`); a double-click keeps a tab. Each tab has an address (`groups/2`, `groups/new/1`, `RecordViewBase`), which Back, Forward and Find open. Closing a tab asks about its changes; the window asks about every tab's (`IOpenForms`).
- **The view's load** reads its records, merges them into the list, and lets each form follow its record in three steps (`BeginLoad`, `TakeLoad` within the form's refresh, so nothing it writes counts as an edit, then `EndLoad`), so what's typed stays.
- **A form's undo** (`UndoHistory`) is a step per finished change: the fields record theirs through `IUndoRecorder`, cascaded by the form's page (`GroupFormView`), and `UndoKeys` takes Ctrl+Z and Ctrl+Y. Save is enabled while the form differs from what it last settled on (`History.IsDirty`).
- **Saved versions**: a form keeps the version of the record it opened (`RecordScreenState.SavedVersion`, PostgreSQL's `xmin`, where RMS keeps its records' UpdatedAt) and its Save sends it (`SavedVersionToSend`); the repository makes it the row's original version, so PostgreSQL refuses a write over a newer one, and `SavedVersionRules.SavedSince` says so, naming the record as it's saved now. The form keeps what's typed and reads its lists again (`OnActionFailedAsync`). A rename from the list sends a `SavedVersionCheck` for each tab holding the record with changes (`SavedVersionsFor`). A load that finds the record saved since, with nothing typed, fills the form again (`FollowSavedVersion`).
- **The list** (`RecordList`, drawn by `FolderTree`) keeps the rows picked (`TreeSelection`), names a row in place (`TreeNaming`, `TreeNameBox`: F2, a second click, or a new record's row), and offers each row's menu and shortcuts (`IListTreeScreen`: `TreeMenuFor`, `TreeShortcut`). Groups' is flat; RMS's file records in folders, which `FolderMemory` remembers in the view state.
- **Groups** is the first: `GroupsState`, `GroupsList` and `GroupForm`, whose form holds no more than its list's row, so a pick fills it at once.
- **Mixes** (`MixesState`, `MixesList`, `MixForm`) is a record view over records it can't change: RMS's mixes, filed in a folder for each role by `MixTree` (as RMS's `SubAssemblyTree`, its closed folders kept by `FolderMemory` and `FolderStateWriter` under `Mixes.ClosedFolders`), and searched by name or role. Its form edits only the mix's division: a pick reads the mix's lines and its saved parts (`LoadLatest`, so a newer pick drops an older read), a move (`MixLinePartRules.Move`) is one undo step over the form's own parts, laid out by `MixDivider`, and Save writes them all (`IMixLinePartRepository.SaveMixAsync`). Its version is the mix's `DividedMix` row's `xmin`, null for a mix never divided, so a first Save is refused too if another got there first. A load reads each open mix's lines again, as a sync may have changed the recipe, and lays what's typed over them.
- **Products** (`ProductsState`, `ProductsList`, `ProductForm`, 2026-11-29) is built as Mixes is, over RMS's production-stage products (`RmsStages.Production`), the *current product list* an order is checked against, filed by category by `ProductTree` (closed folders under `Products.ClosedFolders`). Its form edits TinapayanBMS's `ProductRule` for the product. A pick fills the form from the list's row with nothing read, as a group's does. The version is the rule's `xmin`, null for a product with none, and `IProductRuleRepository.SaveAsync` takes it as it was opened, so a rule made or saved since on another PC refuses the Save.
- **Orders** (`OrdersState`, `OrdersList`, `OrderTree`, `OrderForm` with its fields in `OrderForm.Fields.cs`, 2026-11-29) is the Order Register: orders filed by the day they're needed (`OrderTree`, every folder open, nothing kept), filtered by `OrderShow`. A pick reads the order (`LoadLatest`). The form's checks are `OrderCheckRules` over the order as typed and an `OrderCheckData` read again (`LoadLatest`) whenever the needed date changes or the form loads, so the day's other accepted orders count. Accept, Offer Alternative, Customer Agrees, Not Accepted and Release each save the form at a new status through `IProductionOrderRepository.SaveAsync`, which checks the move (`OrderStatusRules`) and checks an acceptance again under its lock. A new order is saved as received first. Offer Alternative and Not Accepted ask through `AskText`, which the form view answers with the `Prompts` dialog. Change opens a draft (`OrdersState.StartChange`) carrying `ChangeOfOrderId`. Print sends an `OrderPrintout` through `PrintRequests`, which `ScreenLinks` shows as `OrderPrintoutSheet`.
- **Standing Orders** (`StandingOrdersState`, `StandingOrdersList`, `StandingOrderForm`, 2026-11-29) is built as Plan's saved plans are: a flat list, a form with the order form's lines (`OrderLineRow`), and its days as flags (`OrderDays`) ticked one at a time (`SetDay`, an undo step each). Generate is the view's own command over `IStandingOrderRepository.GenerateAsync` (TinapayanSOC's `StandingOrderRules.DatesToMake`), so its message and failure show on the view, not the form.
- **Packs** (`PacksState`) is a screen, not a record view: a pack is only used, thrown away or put back, each saved at once and checked against its `xmin`, so there's nothing to hold in a tab. Its packs are a table for each mix (`PackSection`, a read-only `LineGrid`); Show and a pick are methods the page calls, each read through `LoadLatest`. It's an `IRecordOpener` all the same, so `packs/41` picks a pack, as Find opens it.
- **Prepare** (`PrepareState`) is a screen too, its worksheet kept as long as the window (the state is scoped to it). It reads the groups and every mix's parts in one go (`IMixLinePartRepository.GetDivisionAsync`, one RepeatableRead snapshot), which keeps it to six dependencies and makes Record Packs' packs from one moment's division. Its worksheet is a card for each mix (`WorksheetMixSection`) with a read-only `LineGrid` for each group. `TakePlanAsync` is what Plan's Weigh this Plan will call.
- **Printing** is RMS's, its printouts BMS's own: a screen asks for a printout (`PrepareState.PrintRequests`), `ScreenLinks` answers by opening the Print dialog (`PrintPreviews.Show`) on `PrintChoice`s, each a label, a PDF file name and the document it draws (`SessionPrintouts.For`: `WeighingSheet`, `LabelSheet`). The dialog reads Settings → Printing again as it opens (`PrintPage`), and `PrintDocument` lays the page out from it (`@page`, the sheets' size, `--printed-height`); `app.js` breaks a printout's pages as RMS's does. `PrintPane`'s Print and Export to PDF print the window's page (`IPagePrinter`, `IAppWindow.SavePageAsPdfAsync`), `print.css` hiding all but the document. The labels are a 3 × 7 grid filling the printed area on a print-sheet of their own for each page, which `app.js` never breaks.
- **Plan** (`PlanState`, `PlansList`, `PlanForm`) is the third record view. A plan's form holds its lines (`PlanLineRow`, whose typed changes call back to the form to work the plan out again) and works the mixing sheet, requisition and money out after every change (`PlanSheetBuilder`); its snapshot is the name, day, half batches and lines. The view reads the copy's planning data and the saved plans on each load, and Production Results over them. Its first load opens the WPF app's table (`IKeptPlanTable`), or today's plan, or a new one. Weigh this Plan and Print are the view's `WeighRequests` and `PrintRequests`, answered by `ScreenLinks`; Export to Excel is answered by its pages through `PlanWorkbook`, whose mixing sheet groups each mix's ingredients under it (`ExcelSheet.DetailRows`).
- **The Production Schedule** (2026-11-29) is the Plan view's, in `PlanForm.Schedule.cs`: a saved plan with `Orders` (`saved_plan_orders`, an order on one plan at most) is a schedule. `TakeOrdersCommand` reads the day's accepted orders on no other plan (`IProductionOrderRepository.GetForScheduleAsync`) and combines them (`ConsolidationRules.Combine`) as one undo step. `SavedPlanRepository.SaveAsync` checks the orders are accepted and on no other plan, takes the number (PS-YYYY-####) from `form_series` under `SELECT … FOR UPDATE` in the save's transaction, and refuses any change to what an approved schedule makes (`ScheduleRules.ChangesWhatsMade`). `ApproveAsync` (`ScheduleRules.EnsureCanApprove`: not by whoever prepared it) and `ReviseAsync` are checked against the plan's `xmin`. The printout is `SchedulePrintout`, through `PlanState.ScheduleRequests` and `ScreenLinks` to `ScheduleSheetPrintout`.
- **Batch Sheets** (2026-11-29, `BatchSheet`, migration `AddBatchSheets`) are the schedule's: `ISavedPlanRepository.IssueSheetsAsync` (`BatchSheetRules.Drafts` from the mixing sheet, a sheet for each whole batch, each mix's `SheetMix.ProductIds` naming the orders it serves) holds the plan's row (`SELECT *, xmin … FOR UPDATE`, as `SELECT *` leaves the system column out) and numbers them from `form_series`, and `ReviseAsync` voids them once the revision is saved. They're on the plan repository, not one of their own, as `PlanState` and `PrepareState` are at the six constructor parameters `ConstructorDependencyTests` allows. Prepare's `PrepSource.Schedule` (`PrepareState.Schedules.cs`) reads `GetSheetsToWeighAsync` (approved schedules' standing sheets), makes a `WorksheetMix` of one batch for each sheet not weighed (its `BatchSheetId` and `FirstBatch`, which `PackRules.PacksFor` stamps on the packs), and prints them (`BatchSheetPrint` through `PrepareState.SheetRequests` to `BatchSheetPrintout`), each kit a group of the mix's division. A pack reads its `BatchSheet` with it, for the number its details show.
- **Staff** (2026-11-29, `StaffMember` with `StaffRoles` flags, migration `AddStaff`, Settings → Staff): whoever signs for a step is picked from the active staff holding its role (`StaffRules.Holding`), and the repository checks it as it writes (`StaffRules.EnsureSigns`): QA's decision on an order, a schedule's preparer and approver. Records keep the name signed, so staff can be renamed or deleted. `PlanState` takes `IStaffRepository`, the orders it shows coming from the plan repository instead (`GetOrdersToScheduleAsync`, `GetScheduledOrdersAsync`) to stay within six constructor parameters.
- **Batch Sheets and Daily Checks** (2026-11-29, migration `AddSheetStepsAndDailyChecks`) are plain screen states, as Packs is. A sheet's kits are the packs weighed against it: a pack line gained `ActualGrams`, `Lot` and `Expiry`, and a pack `WeighedBy`. A `BatchSheet` gained QA's check (`CheckedBy`, `CheckedAt`, `CheckPassed`, `CheckNote`), the release and the receipt, and an `xmin` `Version`, which every step of `IBatchSheetRepository` is checked against. `SheetStepRules` names a sheet's step and refuses one out of turn, or a check by whoever weighed a kit. `ReceiveAsync` releases the schedule's accepted orders once all its standing sheets are received. The Daily Check Log is `DailyCheck` and `DailyCheckReview` (one a day, after which `DailyCheckRules.EnsureOpen` refuses changes), through `IDailyCheckRepository`.
- **Made ingredients' Batch Sheets and a pack's recipe fingerprint** (2026-11-29, migration `AddMadeIngredientSheetsAndFingerprints`). A sheet with an `RmsIngredientId` is a made ingredient's, one for the whole schedule; Prepare finds what it weighs in the plan's `Prepared` (`PrepareState.ToWeigh`). Record Packs stamps each pack with `MixFingerprints.Of` its mix's lines in the copy (`IRecipeCopyRepository.GetMixFingerprintsAsync`), and `PacksState.MixChangeNote` compares it with the copy's now (`MixFingerprints.ChangeOf`).
- **Allergens, tolerances and recipe versions** (2026-11-29, migration `AddAllergensTolerancesAndRecipeVersions`) come from RMS's Recipe API (`RmsIngredient.Allergens`, `TolerancePercent`; `RmsProductRecipe.RecipeVersion`, `RecipeVersionSavedAt`), each optional so an older RMS reads as none. `PlanningData` holds them (`Allergens`, `Tolerances`, `AllergensOf`, `PlanProduct.VersionText`). `BatchSheetRules.Drafts` orders the plain mixes first and the sheet keeps its `Allergens` and `RecipeVersion` as issued; Record Packs stamps each `PackLine.TolerancePercent`, and `SheetStepRules.IsWithinTolerance` is what QA's Passed is checked against.
- **Stock** (2026-11-29; the warehouse's side gone to TinapayanMMS 2026-12-13, migration `MoveTheWarehouseToMms`; SOP-PRD-001's steps 6–14) is plain screen states under one activity-bar icon, tabbed as Settings is (`StockTabs`). `StockState` is pre-weigh's stock cards (`stock/12` picks a material). A stock card is `StockMovement` lines, one material's one lot, in grams, signed (in above 0, out below), never changed once posted; a lot's balance is their sum (`IStockRepository.GetLotsAsync`, grouped in SQL). They're all at the one seeded `StockLocation`, pre-weigh. A lot MMS tracks no expiry for has `StockMovement.NoExpiry`, worded by `StockRules.ExpiryText`. The materials are the copy's purchased ingredients (`GetMaterialsAsync`). `RecordLossAsync` checks the lot's balance (`StockRules.EnsureCanTake`). Every post holds the stock's advisory lock (`StockRepository.StockLock`) for its transaction, so two PCs never take the same grams. A Storekeeper posts (`StockRules.Custodian`), and QA initials a loss.
  - **The Material Requirement** (migration `AddMaterialRequirementsAndAdjustments`; `RequirementsState`, `stock/requirements`): Work Out builds the schedule's `PlanSheet` (`PlanSheetBuilder` over the copy's planning data) and takes its requisition's ingredients (`MaterialRequirementRules.Drafts`); `IMaterialRequirementRepository.CreateAsync` numbers it MRQ-YYYY-####, one a schedule's revision (a unique index), each line's `Kits` the groups its parts put it in (the first group for a material no mix divides). The screen reaches it through `WarehouseRequirements`, which reads the warehouse's stock from MMS as one is worked out and on Read Again (`TakeWarehouseAsync`; besides what's promised to the schedule's own requisition; a line's `WarehouseGrams` is null for a material MMS has no item for). `RecordCountAsync` keeps pre-weigh's count with its cards' balance of lots in date on the production day, always writing the requirement's row so a count over another PC's is refused by its `xmin`. The state keeps a count typed and not recorded yet when the requirement is read again.
  - **Stock Adjustment Requests** (`StockAdjustment`; `AdjustmentsState`, `stock/adjustments`) are on `IStockRepository`: raised (SAR-YYYY-####, the card's balance as raised), investigated, decided and posted, each step checked against its `xmin` and its signer's role; `StockAdjustmentRules.StepOf` names the step and `EnsureCanDecide` refuses whoever raised or investigated it. One can be raised for a lot no card has yet (`StockRules.TidyNewLot`), its card's grams 0: the first count. Only `PostAdjustmentAsync` writes to the card, an `Adjustment` line of the difference, under the stock's lock.
  - **The Material Requisition & Transfer** (`MaterialRequisition`; `RequisitionsState`, `stock/requisitions`) is issued and counted in here, and approved and released in MMS: see [Asking TinapayanMMS's warehouse](#asking-tinapayanmmss-warehouse).
  - **Usage** (`UsageState`, `stock/usage`): `IStockRepository.GetUsageToPostAsync` lists the recorded kits' lines of purchased ingredients with no `StockMovement.PackLineId` yet (unique, so a line is posted once); `PostUsageAsync` takes a sheet's lines off pre-weigh's cards (`Used`) all or none, under the stock's lock. `BatchSheetRepository.RecordAsync` refuses a kit any of whose lines is posted.
- **Batches** (2026-12-07, TinapayanRMS's Batches screen and saved batches, brought here when RMS dropped them) is tabbed as Stock is (`BatchesTabs`). Its Worked Out tab is a plain screen state, `BatchesState` (`batches`): `BatchRules.Of` makes a `Batch` of each production product's section with lines, shared by `ProductionPlanRules.MixKey` (the mix and its add-ins, as the plan shares a mix's batches), named as the mixing sheet names a mix, with the add-ins' grams where two batches of one mix add the same at other grams; `BatchRules.KitsFor` divides one through `MixDivider` (the kits are the component groups, add-ins included, so there's no Kit column or Move to as RMS had: a line's kit is changed on Mixes) for the batches typed, whole or a half on top (`PackRules.BatchFractions`). Print Kit Sheet raises a `KitSheet` (`PrintRequests`), which `ScreenLinks` hands the Print dialog as `KitSheetPrintout`. A made ingredient makes no batch: Prepare prepares it by grams. Its Saved tab is a record view, `SavedBatchesState` (`batches/saved`, with `SavedBatchesList` and a `SavedBatchForm` a tab), on `ISavedBatchRepository`: a `SavedBatch` is a name, a mix (`RmsSubAssemblyId`, fixed once saved, its name cached), a multiplier and its `SavedBatchMember`s, each carrying the mix too so the unique (mix, product) index keeps a product in one saved batch of a mix; its `xmin` refuses a save over another PC's. `BatchRules.RecipesOf` gives each mix the production products use, with each product's add-ins; `SavedBatchRules.LayOut` lays a saved batch out: the mix's lines times the multiplier and the batches, divided as Worked Out divides them, then each member's share (its add-ins per one batch of the mix, each with the kit `MixDivider.GroupOfWhole` weighs it into), and the members that no longer use the mix, which `SavedBatchRules.EnsureNoneStale` refuses at Save. Its kit sheet goes through `ScreenLinks` as Worked Out's does, a share's table with a Kit column (`KitSheetTable.ShowsKit`).
- **Find** (`QuickFindState`, `Layout/FindHost`: Ctrl+K, or the magnifier) reads every record's name each time it opens and opens the one picked at its address: the groups, the mixes and the packs (by number) for now, the saved plans as their screen comes.

### The rules beneath the screens

What the screens stand on (the WPF app's screens, at `wpf-final`, show how each behaved before the port):

- **A mix divided into groups** (Mixes): a `MixLinePart` is part of one ingredient of one mix in one group. A part with `Grams` takes that much of a batch; the line's one part without them takes the rest, so a recipe changed in RMS changes the rest only. A line with no parts goes whole into the first group, so a mix nobody divided weighs as one pack a batch.
  - `MixDivider.Divide` turns a mix's lines into `GroupedLines` per group, each line carrying its part's grams, and lists the over-split lines (parts taking more than the recipe has).
  - `MixLinePartRules.Move` works out a line's new parts when a part, or some grams of it, moves to another group; `IMixLinePartRepository.SaveMixAsync` replaces every recipe line's parts, and writes the mix's `DividedMix` row, in one `SaveChanges`. A split line saves its rest part even in the first group, so reordering the groups doesn't move it.
  - **An add-in's kit** (2026-12-07, from TinapayanRMS's kits): what a product's section or a made ingredient's BOM puts on top of a mix (`IRecipeCopyRepository.GetMixAddInsAsync`, a `MixAddIn` with each `AddInUse`) is kept per mix and ingredient as the mix's own lines are, a `MixLinePart`, but only ever whole: one rest part in its group, none in the first. The Mixes form lists them under the groups (`MixForm.AddIns`, `PickAddInGroupAsync`) and its Save sends them with the lines. An add-in of one of the mix's own ingredients has no group of its own: `MixDivider` takes a repeated ingredient's parts with grams from its first line only and puts the next whole into the line's rest group.
- **The worksheet and Record Packs** (Prepare):
  - `WorksheetRules` builds `WorksheetMix`es from a mix picked (`FromMix`) or from a `PlanSheet` (`FromPlan`: its mixes in their batches, then each made ingredient once, as role `PackRules.MadeIngredientRole`). The Product and Saved Plan sources build the sheet with `PlanSheetBuilder` over the copy's `PlanningData`.
  - `WorksheetRules.SessionFor` divides each mix through `MixDivider` and makes its packs with `PackRules.PacksFor`. It's refused while there are no groups, or while any line of any mix is split into more grams than it has (`OverSplitNote`, naming them all). A made ingredient's `WorksheetMix.PartScale` is its lines' grams over its mix's batch weight, so its parts, which are per batch, scale with it.
  - The groups and the mixes' parts are read again just before recording, since another PC may have changed them. `PackRepository.RecordAsync` saves the session, its packs and their lines in one `SaveChanges`.
- **The packs** (Packs): `GetShelfAsync(status)` reads every pack of each session's mix that has a pack on hand or in the status picked, since `PackRules.CompleteBatches` and the batch counts need a batch's used and thrown-away packs too. Urgency (`PackRules.UrgencyOf`) is worked out from the injected `TimeProvider` at each read. Each change goes through `SetStatusAsync` with the version the list read, so one made over another PC's is refused.
- **Planning** (`ApplicationCore/Planning/`), moved here from RMS on 2026-10-31, whose Production Plan screen and `POST /plan` were then retired:
  - `ProductionPlanRules` and the parts of `RecipeScalingRules` it uses are RMS's, copied with their dated comments, packaging and sales included; RMS's `ProductionPlanRulesTests` came over with them, every case. Before RMS's was retired, 175 orders planned through RMS's `POST /plan` and 71 through its `ProductionPlanBuilder` (the requisition and sales) came out the same here, on the business's data.
  - `PlanningData.From` turns the copy's records into the rules' terms. A piece size or source with a name it doesn't know is taken as none, so it shows as a note rather than failing the plan.
  - `PlanSheetBuilder` is RMS's `ProductionPlanBuilder`: the mixes named as RMS's Mixing Sheet names them (`MixName`, `ForText`), the spare, the Use the spare units (`UnitsFromSpare`), the notes, and the purchase requisition priced from the copy's `RecipeMaterial`s (`RequisitionRowOf`). `MoneyOf` gives each line's sales and profit (`ProductionPlanRules.SalesOf`, at the Current Price or else the worked-out one) and the totals.
  - `ProductionResults.Analyse` is RMS's Reports' Production Results, over this app's saved plans and the copy's categories and Wastage %.
  - Saved plans go through `ISavedPlanRepository`, each save checked against the `Version` it opened (`xmin`).

### The Vim keys

TinapayanRMS's, whole (its developer manual, "Vim keys"), off unless each Windows user ticks them on in Settings → Keyboard (`KeyboardState`, kept in the view state as `vim-keys`):

- **`vim.js` reads the keys** in the page, before any control sees them, in NORMAL and INSERT, with the link hints (`f`), the command line (`:`), the cheat sheet (`?`) and Ctrl+R `=` sums. Keys stand for what a hand would do: `j` in a list is the Down arrow on it, so the control does its own thing.
- **`Vim/`** is the C# side: the key table (`VimKeymap`), which the cheat sheet is drawn from; the commands (`VimCommandLine`); the hint labels (`HintLabels`); the sums (`VimExpression`); and `VimKeysState`, which runs a command line on the screen on show. `Layout/VimKeys` joins the two, handing `vim.js` the table, the commands and the screens as the keys are turned on.
- **A command runs the screen's own command**, as its button does: `:w`, `:new`, `:delete` and `:e name` on a screen of records (`IRecordScreen`); `:print` on a screen that prints (`IPrintScreen`: Prepare, Plan, Orders, Batches and its Saved tab); `:sync` the title bar's Sync; `:prepare`, `:plan`, `:packs`, `:batches`, `:mixes`, `:groups` and `:settings` an address. RMS's `:revert`, which only its Products form had, isn't here.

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
  - Only Settings → Recipe API's Save and Test (`/status`) and the sync talk to RMS.
- **Snapshots.** What a pack was weighed with, `Pack` and `PackLine` keep for good, whatever later syncs bring.

### Taking sales orders from TinapayanSMS

TinapayanSMS (`../TinapayanSMS`, 2026-12-07) is the business's sales order app. Its confirmed orders come into the Order Register through its read-only **Sales Order API** (port 5291), pulled as the recipes are, never pushed:

- **The contract**: `ApplicationCore/Sms/SmsContracts.cs` copies what BMS reads of SMS's `SalesOrderApi/Contracts/SalesOrderContracts.cs`. SMS adds fields rather than rename or remove them within `/api/v1`.
- **The client** (`Infrastructure/Sms/SmsOrderClient`, `ISmsOrderSource`) is `RmsRecipeClient`'s twin: the address and key from the view state (`SmsSettings`, key `sales-order-api`) at each call, `X-Api-Key`, 20 seconds, and `SmsUnavailableException` (worded by `Failure`) or SMS's own 400 as a `BusinessRuleException`. It asks `/status`, refusing an answer whose `app` isn't TinapayanSMS (TinapayanRMS's Recipe API, on the next port, answers `/status` too), `/sales-orders?since=&limit=`, and `/sales-orders/{number}`, whose 404 is null.
- **The settings**: Settings → Sales Order API (`SalesOrderApiState`, `settings/sales-order-api`). With no address, the import does nothing at all; a new address clears where the last import got to, and its lists of orders to try again and of what it has told.
- **The import** (`ApplicationCore/Sms/SmsOrderImport`, a singleton) runs in `SyncState` after the recipes, whatever they did, and is told on its own (`OrdersFailureContext`). It:
  - asks from 5 minutes (`Overlap`) before the last page's `nextSince`, kept per PC in the view state (`sales-order-api-since`), page by page of 200, since orders saved at once on two PCs can commit out of order. That place never moves back: SMS answers a quiet ask with the `since` it was given, which is already 5 minutes early;
  - asks for each page after the first from a tick before the last one's `nextSince`, as SMS gives the orders changed *after* a time and another saved in the same microsecond would fall between the pages (from `nextSince` itself only when a whole page changed at that one time, so it never asks for the same page forever). An order that comes twice in one import is taken once;
  - matches orders by SO number within the store **TinapayanSMS** (`StoreName`, added through `IStoreRepository` the first time);
  - adds a **Confirmed** order as a `ProductionOrder` of kind SalesOrder, status Received, its lines those with an RMS product summed by product (`OrderOf`), the rest named in its notes; one with none isn't taken;
  - follows a later change while `OrderStatusRules.CanEdit`, and marks a **Cancelled** one NotAccepted with "Cancelled in TinapayanSMS: <reason>"; once answered, a change or cancellation is only reported (`SmsImport.NeedsAttention`), as a red toast;
  - ignores **Completed**, and an order it already holds unchanged;
  - on a refusal (`BusinessRuleException`, a `SavedSinceException` among them) names the order, keeps its number (`sales-order-api-retry`) and moves on past it; each later import asks for it by its number (`GetOrderAsync`) until it's taken, or SMS cancels or completes it, or has none by that number. Anything else ends the import with its place unchanged;
  - says what needs a person once for each change of an order in SMS, keeping what it has said (`sales-order-api-told`, the order's number and `changedAt`) for as long as the order can still come again, so the overlap and the retries don't repeat it at every sync.
- **Tests**: `Infrastructure.Tests/Sms/` (`SmsOrderClientTests` over a handler answering as SMS writes its JSON, `SmsOrderImportTests` over the test database with `FakeSmsOrderSource`), and `SyncStateTests`. SMS's `SalesOrderApiTests` check its side.

### Asking TinapayanMMS's warehouse

TinapayanMMS (`../TinapayanMMS`) runs the warehouse and its purchasing (MMS's ADR 0019). BMS asks MMS Server for production's materials over `/api/v1/production` (MMS's ADR 0038), at once when someone acts, never in the background:

- **The contract**: `ApplicationCore/Mms/MmsContracts.cs` copies MMS's `UseCases/Production/ProductionRecords.cs`. Change them together. Quantities are in grams both ways: MMS's `ProductionUnits` converts for an item kept in kilograms, as its import makes them.
- **The client** (`Infrastructure/Mms/MmsWarehouseClient`, `IMmsWarehouse`): the address, key and accepted fingerprint from the view state (`MmsSettings`) at each call, HTTPS alone, 20 seconds. The server's certificate is its own, so it's trusted by its fingerprint (`FingerprintRules`, Shared.Core): an unknown one is an `UntrustedMmsException`. MMS's own refusal is a `BusinessRuleException` in its words; anything else, a wrong address or key among them, is an `MmsUnavailableException`. The difference matters: a slip MMS refuses is deleted, and one it couldn't be asked about is kept.
- **The settings**: Settings → MMS Server (`MmsServerState`, `settings/mms-server`).
- **A requisition** (`WarehouseRequisitions` over `IRequisitionRepository`):
  - `IssueAsync` saves the slip first, with its `SourceId`, then files it. MMS files one id once, so a lost answer or a server that's off leaves it *Not sent yet*, to send again safely. Its lines are what pre-weigh's in-date stock covers and the rest (`RequisitionRules.Lines`); one that pre-weigh covers whole is never sent.
  - One slip a schedule's revision is the schedule's own: `ReplacedBy` names the one that took another's place, and a unique index leaves those out. Another can be issued once the last is rejected, cancelled or closed short (`RequisitionRules.Stands`), or for a later revision. Lots released and not counted in are taken off what's asked for (`OnTheWayAsync`).
  - The new slip is filed first, then what it replaced is called off in MMS (`CallOffAsync`: cancelled, or closed short once something is released), so the warehouse always has one to work from. A slip MMS refuses is deleted, and the one it replaced is the schedule's again. One MMS has no record of is closed here (`MarkGoneAsync`).
  - `RefreshAsync`, as the tab opens and on Refresh, brings every slip up to date: sends those not sent, calls off those replaced, tells what was short, and asks after each that isn't finished (`RequisitionRules.IsOpen`), taking its number, status, reason, approved quantities and released lots (`RequisitionRules.Take`, each `MmsReleaseLineId` once). Its step is worked out from those (`StepOf`). A slip MMS refuses doesn't stop the others.
  - `CountInAsync` posts a `TransferIn` of what came, under the stock's lock, and marks what was short with a `ReturnId`. It writes only the lots, never the slip's row, so the answers other PCs ask for meanwhile don't refuse it. `RefreshAsync` then tells MMS, which files that return once, as a draft for the warehouse to post; one it refuses is said, and not told again. A slip can be counted in more than once, as the warehouse releases the rest.
- **Tests**: `Infrastructure.Tests/Mms/` (`MmsWarehouseClientTests` over a handler answering as MMS writes its JSON; `WarehouseRequisitionsTests` over the test database), with `FakeWarehouse` standing in for MMS. MMS's `ProductionDeskWireTests` check its side.

## 6. Data access

- **The DbContext** is `TinapayanBMSDbContext`. Every caller, from the app and `dotnet ef` to the tests, goes through `Configure`, which sets up:
  - PostgreSQL 19 on Npgsql;
  - snake_case names;
  - the ICU `case_insensitive` collation on every string;
  - `numeric(18,4)` for every decimal;
  - `timestamp without time zone` for every `DateTime`, which is the business's local time.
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
  - `RecipeCopyRepository.ReplaceAsync` is a write of several statements, in a transaction of its own (see [Talking to TinapayanRMS](#5-talking-to-tinapayanrms)). So are the stock's posts (`StockRepository`), each under the stock's advisory lock, and the numbered forms', whose number is taken from `form_series` in the same transaction.
- **Migrations** come only from `dotnet ef migrations add`, never written or edited by hand. The app applies them itself as it opens, after a Before-update backup (`DatabaseUpdater`), on every PC, so an update is the app alone. The **compiled model** comes only from `dotnet ef dbcontext optimize`, run after every model change. `CompiledModelTests` fail while it's stale.

## 7. Testing

- **TUnit, as TinapayanRMS's tests are** (since 2026-11-28; xUnit v3 before), with AwesomeAssertions, on Microsoft.Testing.Platform. `tests/Directory.Build.props` gives every `*.Tests` project `TUnit.Engine` and compiles in `../Shared/testing/TestRunSettings.cs` (at most as many tests at once as processors, no HTML report) and `../Shared/testing/HotReloadReruns.cs`; `Tests.Common` takes `TUnit.Core` only, staying a library. `tests/CLAUDE.md` has the rules for writing one.
- **TUnit runs every test in parallel**, a class's own tests included, unless a `[NotInParallel]` key holds them apart.
- **Real database, nothing mocked but RMS.**
  - Each database-backed project has its own database, `tinapayanbms_test_infrastructure` and `tinapayanbms_test_presentation`, each with its own `DatabaseFixture` and `DatabaseCollection`.
  - The database is migrated once per run, and Respawn empties it before each test with a DELETE of each table, the seeded groups included, so a test adds the groups it needs (`PersistenceTestBase.AddGroupAsync`), and the stock's place, materials and people theirs (`AddStockSetupAsync`: pre-weigh at its seeded id, Flour and Sugar purchased and Icing made, the P&W Officer, both Storekeepers and QA).
  - Every database test class inherits `PersistenceTestBase` and carries `[NotInParallel(DatabaseCollection.Name)]` and `[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]`.
  - A test that backs up or restores a whole database makes one of its own (`ThrowawayDatabase`, migrated, and dropped after), as a restore puts everyone out of the database it replaces. `TestDbContextFactory` is a context factory on any connection string. Their data goes in `saved_plans`, which a new database has empty.
- **RMS is the one stand-in.**
  - `FakeRmsRecipeSource` holds RMS's data in memory and can be made unreachable, all of it or only the product recipes (RMS going away part way through a sync). `AddProduct` makes a product of one section of a mix it holds.
  - A test fills it, then calls `PersistenceTestBase.SyncAsync`, which runs `RmsSync` into the test database as the app does. The screens then read the copy, so a test sets `Unavailable` after syncing to show a screen working with RMS off.
  - `RmsRecipeClientTests` answer through an `HttpMessageHandler` exactly as the Recipe API writes its JSON, and RMS's own `RecipeApiTests` check that side.
  - One test connects to a port where nothing listens.
- **Screen states** are driven as the window drives them, in `Presentation.Tests`: on `UiThread.RunAsync`, a thread that runs one thing at a time, as the window's does, and waiting for what a screen started in the background with `Settle.UntilAsync` (the screen's own count of its work, `ScreenState.WhenIdleAsync`), over real repositories.
- **Components** are rendered with bUnit in `Components.Tests`, over the app's own registrations (`AppServices.NewContext`): no database (the connection string is never opened), the view state in memory (`InMemoryViewStateStore`) and the window stood in for (`FakeAppWindow`). A test that syncs registers a `FakeRmsRecipeSource` as `IRmsRecipeSource` before the first render. `Architecture/` holds the codebase's rules: the layers, no `double` below the screens and none turned into a decimal (the app's IL read from its build), every rounding naming its midpoint mode, and the size limits.
- **The page's own scripts** run in `Tinapayan.Shared.PageScripts.Tests` (`../Shared/tests`): `app.js` and `vim.js` loaded into a page of a few lines of markup shaped as the components draw it, in headless Edge (the one installed, through Playwright's msedge channel), with keys, clicks and typing as a person's.
- **Decimals** in a test's data come from a `[MethodDataSource]` method as `m` literals, never from an attribute's doubles; a set holding an array comes through a `Func<…>` (TUnit0046).

| Project | What it tests | Needs |
|---|---|---|
| `ApplicationCore.Tests` | `Rules/` (`MixDivider`, `MixLinePartRules`, `BatchRules`, `SavedBatchRules`, `PackRules`, `ComponentGroupRules`, `WorksheetRules`, `PasswordRules`); `Planning/` (`ProductionPlanRules` and `RecipeScalingRules`, ported from RMS's tests; `PlanSheetBuilder` with the requisition and money; `ProductionResults`, from RMS's `ProductionResultsAnalysisTests`; `SavedPlanRules`) | Nothing |
| `Infrastructure.Tests` | `Persistence/` (groups and their versions, mix line parts and a mix's whole Save with its version, packs, the copy, saved plans, saved batches, the concurrency checks, the password), `CompiledModels/`, `Services/` (`DatabaseBackupsTests` and `DatabaseUpdaterTests`, on throwaway databases; `ViewStateSeedTests`: the WPF app's settings.json brought over once, and the Recipe API kept in the view state; `FailureTests`, on the database), `Rms/` (`RmsRecipeClientTests`; `RmsSyncTests`, on the database), `Mms/` (`MmsWarehouseClientTests`; `WarehouseRequisitionsTests`, on the database), `InstallationSettingsTests` | PostgreSQL for `Persistence/`, `FailureTests`, `RmsSyncTests` and the backups, which need pg_dump and pg_restore too |
| `Presentation.Tests` | `App/SyncStateTests` (the title bar's Sync: what it copied, its failure, the start's failure kept for the page), `AppLockTests`, `SignInStateTests`, `DatabaseReadinessTests`, `AutomaticBackupsTests`, `QuickFindStateTests`; `Plan/PlanStateTests` (the WPF Plan screen's tests, ported, and the record view's); `Prepare/PrepareStateTests` (the WPF Prepare screen's tests, ported, with its print requests); `Packs/PacksStateTests` (the WPF Packs screen's tests, ported, and a pack opened by its address); `Mixes/MixesStateTests` (the WPF Mixes screen's tests, ported, and the record view's: undo, a Save refused over another PC's, a sync under unsaved moves; the add-ins' groups); `Batches/BatchesStateTests` (the batches worked out, their kits and kit sheet), `Batches/SavedBatchesStateTests` (a batch saved by name: its mix, products held by another or stale, its kits and shares, a Save refused over another PC's); `Groups/GroupsStateTests` (the WPF Groups screen's tests, ported, and the record view's: the preview tab, undo, closing with changes, a Save and a rename refused over another PC's); `Trees/` (RMS's), `Settings/` (`RecipeApiStateTests`, `KeyboardStateTests`, `SecurityStateTests`, `DatabaseBackupsStateTests`), `Shared/` (TinapayanRMS's tests of the screen states' machinery: `ScreenCommand`, `TableRows`, `CollectionMerge`, `Derived`, `UndoHistory`, `BackgroundWork`, `RecordNameMatch`) | PostgreSQL for the states that read or write, and pg_dump and pg_restore for `DatabaseBackupsStateTests` |
| `Components.Tests` | `Architecture/` (`LayerTests`, `DecimalNumbersTests`, `RoundingModeTests`, `ConstructorDependencyTests`, `FileSizeTests`), `Printing/SessionPrintoutsTests` (the weighing sheet, the labels 21 to a page, the page and the business's heading), `Printing/PlanWorkbookTests` (the plan's workbook read back), `Layout/` (the title bar, Sync among it, the activity bar, the sign-in panel and the backup banners), `Shared/` (the fields, `LineGrid`, `ScreenBase`, `RedrawGate`, `SelfDrawn`, `UnsavedChangesGuard`, `FolderTree`, `TreeNameBox`, `RecordTabStrip`, `RecordViewBase`, `UndoKeys`, and the rest of what the screens share), `Vim/`, `ServiceRegistrationTests`, `SyncfusionScriptsTests` (the page loads the scripts of every Syncfusion component the screens use), `DocPathsTests` (every path the guides name is there), `OneCopyPerPcTests`, `UnhandledFailuresTests` | Nothing |

The WPF app's `UI.Tests` went with it (at `wpf-final`). Their behaviours were written again as the port brought each screen: each screen state's tests (`GroupsStateTests`, `MixesStateTests`, `PacksStateTests`, `PrepareStateTests`, `PlanStateTests`, `RecipeApiStateTests`, `SyncStateTests`), the printouts' (`SessionPrintoutsTests`, `PlanWorkbookTests`), and TinapayanRMS's own Vim tests for the Vim keys.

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
  1. Write its state in Presentation, in a folder of its own: a `ScreenState` with a `LoadCommand`, following RMS's rules for screen states. A part with a job of its own is a class of its own over `IScreenPartHost`. A screen of records is a record view: a `RecordViewState` with its list (a `RecordList`) and its form (a `RecordScreenState`), and its records' `Version` on `xmin`; Groups is the one to copy.
  2. Write its page in `Components/Pages/`: `@page "/<address>"`, `@inherits ScreenBase<TState>`, with `LoadCommand` the state's.
  3. Register the state, scoped, in `ServiceRegistration`, and add it to `ServiceRegistrationTests`.
  4. A screen new to the app also needs an `AppScreen`, an `AppIcon` and its `AppIcons` mapping, an item on `ActivityBar`, a command in `VimCommandLine.Commands` and its address in `VimKeysState.UrlOf`, and its address in the run skill's `smoke` (`.claude/skills/run-tinapayanbms/driver.js`).
  5. If it has something to save, start, delete or open by name, implement `IRecordScreen`; if it prints, `IPrintScreen`.
  6. A Syncfusion component new to the screens goes in `wwwroot/syncfusion.js`'s list, or it fails in the window (`SyncfusionScriptsTests` checks).
  7. Write its state's tests in `Presentation.Tests` and its page's in `Components.Tests`, update the user manual, and check it in the window through the run skill.
- **Add a Vim key**: add a `VimKeyBinding` to `VimKeymap` (and a `VimAction` if it's a new one), which also puts it in the cheat sheet, and handle it in `vim.js`. Add tests in the shared `Components.Tests/Vim/` and `PageScripts.Tests`, and a line in the user manual's Vim keys section.
- **Add a Vim command**: add a `VimCommandDefinition` to `VimCommandLine.Commands` and handle its kind in `VimKeysState.Run`, with tests in `VimCommandLineTests` and `VimKeysStateTests`, and a line in the user manual's commands.

## 9. Releasing

As TinapayanRMS releases (its developer manual, "Releasing"), less its Recipe API:

1. **Check the window**: `scripts\Test-Window.ps1`, with TinapayanRMS's Recipe API running (its sync's toast counts as a failure otherwise) and every copy of the app closed. It copies the app's database into `tinapayanbms_window` (`CREATE DATABASE … TEMPLATE`, so nothing may be connected to it), starts the Debug app on it signed in, on the secondary monitor, and runs the driver's `smoke`; then the soak rounds (`-Rounds`, 4 by default), which count the app's live objects with `dotnet-dump` and fail on any type that keeps growing; then the close question both ways over a group renamed (`closecheck`), checking No saved nothing; then the log. It puts the view state back and drops the copy and its backups.
2. `scripts\Build-Installer.ps1` builds the setup, `artifacts\installer\TinapayanBMS-Setup-<version>.exe` (`-Offline`: with the prerequisites inside), by the repository's `../scripts/Build-Setup.ps1`. The version is the app's `ApplicationDisplayVersion` and the count of the commits that reach it. It needs the Syncfusion key, the `maui-windows` workload and Visual Studio's C++ tools (NativeAOT).
3. `scripts\Test-Setup.ps1`, in an administrator PowerShell, tries that setup for real on a test copy beside the business's install: each run failed and cut short at points it reaches, then done.
4. `scripts\Undo-Update.ps1` goes back from a bad update: the Before update backup restored, the updated data kept aside, and the older setup (`-Setup`) or MSI (`-Msi`) installed.
5. **Try the app alone**: `scripts\Install-TinapayanBMS.ps1 -InstallFolder <a folder> -NoDesktopShortcut -NoStartMenuShortcut` installs a Release copy for this Windows user only, which `Test-Window.ps1 -Exe <its TinapayanBMS.Maui.exe>` checks, signing it in through its panel with a password it sets on the copy. `scripts\Uninstall-TinapayanBMS.ps1` removes it.

**The setup is the one the business's apps share** (the repository's [ADR 0003](../../docs/adr/0003-one-setup.md)), in place of the WiX MSI (gone 2026-12-13): `installer/TinapayanBMS.Setup` only says what this app is (`TinapayanBMSApp`: its names, its section `bms`, the MSI's upgrade code, which it takes over from). How it works, its rollback and its steps are in [TinapayanRMS's developer manual](../../TinapayanRMS/docs/developer-manual.md), "The setup". An update moves the data from `tinapayanbms`, the database the app had to itself, into its section of `tinapayan` through `--update-database` (the repository's [ADR 0004](../../docs/adr/0004-the-data-moves-into-one-database.md)), and lets the business's other PCs in, encrypted, where `Setup-Network.ps1` had ([ADR 0005](../../docs/adr/0005-the-other-pcs-open-the-database.md)). `TinapayanBMS.Setup.Tests` runs the app's own update, backups and restore in a database setup's steps made, on a PostgreSQL of its own, and holds `installer/app.psd1`, which the administrator's scripts read, to `TinapayanBMSApp`.

`appsettings.json` still names `tinapayanbms`, so a copy built from source, `dotnet ef` and the tests stay on the dev database.
