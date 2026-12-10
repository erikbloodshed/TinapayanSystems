# TinapayanMMS Developer Manual

How TinapayanMMS is built and how to work on it, for a developer who knows C# but not this codebase.

> **PLAN.md is the source of truth** for the tech stack, the domain model, the architecture and the conventions; the
> records in `docs/adr/` say why. This manual follows the code. Where they disagree, the code and PLAN.md win: fix this
> manual.

| Document | Written for | What it covers |
|---|---|---|
| `docs/user-manual.md` | The warehouse's and the departments' staff | Each screen and the everyday jobs |
| `docs/developer-manual.md` | Developers | Setting up, the solution, the patterns, testing, common changes |
| `PLAN.md` and `docs/plan/` | Developers and Claude Code | The design, the build plan and its log |
| `docs/adr/` | Developers | Why it's built as it is |
| `CLAUDE.md`, `tests/CLAUDE.md` | Claude Code | Commands and what to know before changing code |

> **The app is being built a phase at a time** (`docs/plan/build-plan.md`). This manual describes what's built.

## 1. The application

TinapayanMMS is the warehouse's app for raw materials. It's client and server (ADR 0002): MMS Server, an ASP.NET Core
Windows service, holds the PostgreSQL 19 database and the rules; the MMS app, a .NET MAUI Blazor Hybrid window, runs on
every PC and calls the server's use cases over HTTPS with a pinned certificate (ADR 0003). Each person signs in with
their own account (ADR 0004), and every app hears of every change as it's made (ADR 0005).

## 2. Prerequisites

- Windows 11, the .NET 11 SDK (11.0.100, `global.json`) and the `maui-windows` workload
  (`dotnet workload install maui-windows`, from an administrator terminal).
- PostgreSQL 19 (EDB's installer, service `postgresql-x64-19`), with a `tinapayanmms` role that can create databases,
  its password in `%APPDATA%\postgresql\pgpass.conf`.
- `dotnet-ef` 11 as a global tool (`dotnet tool install --global dotnet-ef --version 11.0.0`).
- The `SYNCFUSION_LICENSE_KEY` user environment variable.

## 3. Getting started

```sh
dotnet build TinapayanMMS.slnx
dotnet test --solution TinapayanMMS.slnx
dotnet run --project src/TinapayanMMS.Server   # MMS Server
dotnet run --project src/TinapayanMMS.Maui     # the app's window
```

While developing, `pwsh -File scripts/Test-Changed.ps1` runs only the test projects a change reaches, and
`pwsh -File scripts/Watch-Tests.ps1 <Project> -Class "*X*"` reruns a class on each save. GitHub CI
(`.github/workflows/build.yml`) builds with warnings as errors and runs the whole suite on every push to `main`.

**Before an install**, `pwsh -File scripts/Test-Window.ps1` checks the window, which CI can't: it runs MMS Server on a
scratch database (`tinapayanmms_window`), seeds it over the API, starts the Debug app signed in through the
run-tinapayanmms driver, runs the driver's smoke pass, checks the close question (Close asks about an unsaved item, and
No closes), and fails on an error in the app's log or the server's output. `-Exe` checks another copy (a trial
install), which starts at the sign-in panel.

**A file going out or coming in** (Export, Import, a logo's Choose…, Export to PDF) goes through Windows' own Save and
Open dialogs, which an unpackaged app's picker shows from `PickerHost.exe`, not from the app. The run skill's driver
answers them: `driver.ps1 file <path> <selector>` clicks what opens the dialog and answers it with the path
(`answer-dialog.ps1`: the dialog found by its window handle, its File name box set and its Save/Open button pressed by
window messages, as UI Automation doesn't reach them across the broker's process).

**The setup** (ADR 0031, Phase 16) is becoming a terminal program, `TinapayanMMS-Setup.exe`, with a rollback of its own,
in place of the MSI. Its rules are `installer/TinapayanMMS.Setup.Core` (.NET 11, ready for NativeAOT, no console UI):
`SetupFlow`, what it asks on a PC and what's chosen in the end (from `SetupPlanRules`: what a role lacks, and whether
the postgres password is asked, made or kept); `InstallPlanRules`, the steps of each install in their order; and
`Transactions/`, the transaction they run in. `TransactionRunner` writes each step's way back (`UndoAction`s, data that
puts itself back, written as JSON) to a write-ahead journal before the step changes anything, then runs it; a failure or
a cancel puts back every step begun, last first; once all are done it commits, and drops what each step said to drop
(`CommitAction`s). A setup that finds the journal, after a power cut or a closed window, finishes it (`RecoverAsync`):
putting back an install stopped part-way, or cleaning up one that was done. `Setup.Tests` fails and cuts the power at
every point a clean install passes, on real folders and files, and checks the PC is as it was before, or as the install
leaves it (`TransactionTests`, with CsCheck cutting a rollback short again and again). `Windows/` has the steps that
change the PC: the registry (`RegistryKeyStep`, a key put back exactly, every value's kind), MMS Server's service
(through advapi32), its firewall rules (netsh), the MSI an older installer left (removed through msiexec, put back from
Windows' own copy of it), the shop's database copied aside before an update (`CopyDatabaseStep`, `CREATE DATABASE …
TEMPLATE` through psql, put back by renames), folders kept for Administrators and SYSTEM (`Folders`), shortcuts (the
shell's ShellLink, through COM interfaces generated as it's built) and Restart Manager's list of what holds a file; each
behind `WindowsPorts`, which the tests fake for the service, the firewall and Windows Installer alone (ADR 0014).
`Payloads/` is what setup carries: the app, MMS Server and the scripts zipped onto setup's own exe, every file's SHA-256
in its manifest and the zip's at its end. Its terminal program and Build-Installer's part follow in Phase 16; until then
`Build-Installer.ps1` builds the MSI alone. `installer/prerequisites.json` lists the prerequisites setup will install
where a PC lacks them, and `Build-Installer.ps1 -UpdatePrerequisites [-PostgresVersion 19.x-y]` rewrites it from .NET's
release metadata and EDB's `.sha256`, to review and commit.

**The MSI** (`installer/`, WiX 5, not in the slnx): `pwsh -File scripts/Build-Installer.ps1` publishes the app and MMS
Server (Release, the MSI's version) to `artifacts/installer` and builds `TinapayanMMS-1.0.<commits>-x64.msi`. Its **Client** feature is the
app, with a Server page whose address and fingerprint go into `installation.ini` beside the app (`[Server] Address=`,
`Fingerprint=`), which `MauiProgram` reads over `appsettings.json` and under the environment; they're remembered in
`HKLM\Software\TinapayanMMS` for the next update. Its **Server** feature (off unless ticked) is MMS Server as the service
`TinapayanMMSServer` (its own virtual account, restart on failure, the firewall rules on 5292: TCP, and UDP for setup's
question, ADR 0030), checking for the ASP.NET Core Runtime and PostgreSQL 19. Its first install sets the server up too: a
PostgreSQL page asks for the `postgres` password, unless it's kept on the PC already (`POSTGRESPASSWORDKEPT`), and the
deferred action `SetupServer` (`WixQuietExec64`, as SYSTEM, after `InstallServices`) runs `Setup-Server.ps1
-FromInstaller`, which asks nothing, writes `setup.log` with the passwords scrubbed, and starts the service. It uses the
password given and keeps it, or else the kept one, in `%ProgramData%\TinapayanMMS\Postgres\pgpass.conf` (Administrators
and SYSTEM alone, `PostgresPasswordKept` in HKLM, ADR 0029); it takes the `tinapayanmms` role's password from
`ROLEPASSWORD` (setup reads it from the installing user's own `pgpass.conf`), or else gives the role a new one
(`-ResetUnknownRolePassword`); it finds PostgreSQL's port (`POSTGRESPORT`, or the registry's port if something listens
there, or 5432) and names it in `server.json` when it isn't 5432; and it writes the certificate's fingerprint to HKLM
(`ServerCertificateFingerprint`), for setup's last page. The passwords are `MsiHiddenProperties`, and the action's
command line is hidden too; they're passed wrapped in `=` signs, so any password survives the command line but one with
a `"`, which the page refuses. A later install skips both and starts the service itself: `SERVERCONFIGURED` is the
`ServerConfigured` value `Setup-Server.ps1` writes in `HKLM\Software\TinapayanMMS` beside `server.json`, since the
installer's pages, run without administrator rights, can't read the server's folder. An uninstall leaves it, as it leaves
`server.json` and the kept password. `SERVERSETUP=1` sets the server up again where it was (setup passes it when it
installs PostgreSQL again under a server set up before), and holds `ServerStart` back until it has. A fingerprint
installed is kept for the same address only. `Setup-Server.ps1` still sets a server up by hand. The upgrade code is
`DA828E82-35A7-4A48-B7F7-9ED54684B7B9`, for good. `Install-TinapayanMMS.ps1` (`-ServerAddress`, `-Fingerprint`) installs
a per-user copy from source and `Uninstall-TinapayanMMS.ps1` removes it; `Undo-Update.ps1` stops the service, restores
the newest Before update backup over the database (the updated one kept aside) and, with `-Msi`, installs the older
MSI.

## 4. The solution

| Project | What it holds |
|---|---|
| `src/TinapayanMMS.Domain` | The entities and enums |
| `src/TinapayanMMS.ApplicationCore` | The rules, `Failure`, the repository interfaces, the validators |
| `src/TinapayanMMS.Infrastructure` | EF Core and Dapper, the repositories, `StockPoster` (MMS Server's alone) |
| `src/TinapayanMMS.UseCases` | The use cases: the wire's contract, and their implementations (internal) |
| `src/TinapayanMMS.Server` | MMS Server: `ServerHost`, the endpoints, sessions, the live changes |
| `src/TinapayanMMS.Client` | The use cases over HTTPS, the pinned certificate, the session |
| `src/TinapayanMMS.Presentation` | The screens' states (`ObservableState`, `ScreenCommand`), with no UI framework |
| `src/TinapayanMMS.Components` | The screens (Razor, Syncfusion), the layout, the Vim keys, `ServiceRegistration` |
| `src/TinapayanMMS.Maui` | The window that hosts the screens |
| `installer/TinapayanMMS.Setup.Core` | Setup's rules, what it asks and plans, the server's search and check, its transaction |

The layers are checked by `LayerTests` (`tests/TinapayanMMS.Components.Tests/Architecture`): a new project needs an ADR
and a row in its `MayReference` table. The screens' machinery is TinapayanRMS's: its developer manual's "Screen state"
and "The UI layer" sections describe it as it is here.

## 5. Client and server

The screens hold use-case interfaces (`I*Queries`, `I*Editor`) and never know where they run (ADR 0002, ADR 0010). Adding a
use case takes the same steps every time:

1. **The contract**, in `src/TinapayanMMS.UseCases/<Area>/`: the interface and its request and result records, public.
   List every record it takes or gives in `WireJson` (`src/TinapayanMMS.UseCases/Wire/WireJson.cs`).
2. **The implementation**, in the same folder, `internal sealed`, checking the rights against `ICurrentUser` (`AccessRules`)
   and running its writes in `IUnitOfWork.RunAsync`. Register it in `UseCaseRegistration.AddTinapayanMMSUseCases`.
3. **The endpoint**, in `src/TinapayanMMS.Server/Endpoints/<Area>Endpoints.cs`: thin, the use case doing the work, under
   `RequireAuthorization()`. Map it in `ServerHost.Build`.
4. **The client**, in `src/TinapayanMMS.Client/<Area>/`: the interface over `ServerConnection`, registered in
   `ClientRegistration.AddUseCaseClients`.
5. **The tests**: the rules and the use case in `UseCases.Tests`, on its database as a test user (`UseCasesAs`), and its round
   trip in `Server.Tests` through the client (`WireTestBase`). `ContractTests` fails while an interface has no client or no
   implementation.

**Live changes** (ADR 0005): a use case that changes something shared calls `IChangeFeed.Published(area, id)` once its
transaction has committed. A page that shows that area lists it in `ReloadsOn` (`ScreenBase`), and loads again when any
PC changes it. A form that's being typed into keeps what's typed: its Save is refused if the record changed meanwhile.

A use case's failure crosses the wire as its kind (`ApiError`): a `BusinessRuleException` is 422, a `SavedSinceException`
409, a `NoRightException` 403, a `NotSignedInException` 401, and the client throws each again, so a screen's `Failure.Of`
reads them as it would in process.

**A record view** (Items; later the forms) is TinapayanRMS's: a `RecordViewState<TForm>` holding the lists every form
reads and a tab per record, each a `RecordScreenState<TSnapshot>` with its own undo over a snapshot record of the form; a
`RecordList` with its tree (`TreeRows`, `TreeLeaves`, `FolderMemory`) for the list; and the pages `RecordViewBase`,
`RecordTabStrip`, a list card over `FolderTree`, and a `FormBase` form view. `Items/` in Presentation and Components is
the one to copy.

**Stock changes only through `StockPoster`** (ADR 0022): a use case that moves stock finds or makes the lot
(`IStockPoster.LotForAsync`) and posts its movements (`PostAsync`) inside its own `IUnitOfWork.RunAsync`, which the poster
joins. Nothing else writes `stock_levels` or `stock_movements`. A numbered form takes its number with
`TakeNumberAsync(series, year)` in the same transaction, as it's posted, never as a draft is saved (ADR 0024).

**A numbered form's screen** (Receiving; the forms after it) is a record view whose list is the generic `FormsList` over a
`FormTree` (a folder per step, newest first, a draft deletable): its view maps its summaries to `FormListEntry`s and
implements `IFormsListHost`; `Shared/FormsListCard.razor` draws it. A form's lines are a `LineGrid` typed straight into,
as TinapayanRMS's are: a wide one gets a class with a minimum width and its narrow columns' widths, and scrolls in its
card. A day is a `DateField` (`SfDatePicker`, one undo step a change).

**The wire's JSON is source-generated contexts by area**: `WireJson` (accounts, settings, server), `StockWireJson`
(items, receiving, stock), `PurchasingWireJson` (purchase orders, Reorder Stock, the approvals waiting, returns to the
supplier), `RequisitionsWireJson` (requisitions, releases and returns to stores), `StockControlWireJson` (wastage,
adjustments, count sheets and transfers), `ReportsWireJson` (the reports) and `DataWireJson` (Settings → Data's CSV),
each kept under its coupling limit;
MMS Server chains them all. A new area's records get a context of their own, chained in `ServerHost`. A form's number
comes from `IFormNumberSource`.

**A posted form that takes from something open locks it first** (FOR UPDATE, in the save's transaction): a release locks
its requisition (`IRequisitionRepository.LockAsync`), a return to stores its release lines, so two at once can't both take
the same remainder. Stock itself is guarded by `StockPoster`'s lock on the items.

**The reports fold the movement log** (`ReportRules`, over `IReportReads`): stock on hand as of a day is every movement
before its end, each taking its quantity from its From place and adding it to its To place, so no report reads
`stock_levels`, and a report of an earlier day reads the stock as it was. A day crosses the wire as `yyyy-MM-dd` in the
address.

**Settings → Data's CSV crosses the wire as text** (`CsvText`, `DataImportRequest`): the app reads and writes the files,
MMS Server parses them (`CsvFormat`, TinapayanHub's) and imports items and suppliers through `IItemEditor` and
`ISupplierEditor`, so their rules hold. Opening stock (`OpeningStock`) is posted as one adjustment of Opening movements,
the administrator's import its own approval, and only once every line reads right.

**Settings → Server's Master Reset** (ADR 0028, `IMasterReset`) backs up first, then `DatabaseReset` empties every table
of the EF model, both in one unit of work holding the writes' lock, but `users`, `user_access_rights` and `user_sessions`, which keep the administrator
who asked and their sign-in. A new table is emptied with no change there; a new seed row (`HasData`) must be put back
there as the Warehouse is (`LocationConfiguration.Warehouse`), since the compiled model carries no seed data. A required
link from a kept table to an emptied one stops the reset. `MasterResetTests` fills the tables and checks every one.

**Find** (`IQuickFindQueries`, over `IFindReads`) reads every item, supplier and numbered form the user may view, each
with the address it opens at; `QuickFindState.Match` ranks them as TinapayanRMS's Find does. **Printouts** are built in
Presentation (`FormPrintouts`, one per form, from the form as it shows; `GridPrints` for a report's grid as it's shown)
as a `Printout`, which `PrintDocument` lays out on Settings → Printing's page (`PrintPage`, read again each time the Print
dialog opens: the paper, its margins, the shop's heading and logo, the note at each page's foot, the type) and app.js
breaks into pages; `PrintPreviews` opens the Print
dialog, and `FormPrints` says what a form offers, for its Print button and the Vim keys' `:print`. A record view passes
`:revert` and `:print` to the form it shows (`IRevertScreen`, `IShownForm`).

**Two record views may share a state class**: Wastage and Adjustments are `WastageState` and `AdjustmentsState`, each a
`StockAdjustmentsState` for its `AdjustmentKind`, with the services they share in one `StockAdjustmentServices` record
(the screen-state constructor's limit is six). `ServiceRegistrationTests` finds a record view through its base classes, so
each such state is still registered as an `IOpenForms`.

**A form that waits for approval** checks the area's Approve right and `ApprovalRules.EnsureNotRaiser` on the server, and
adds its count to `ApprovalsWaiting`, which the title bar's badge shows (`ApprovalsState`).

**A record view is registered as `IOpenForms`** beside itself, so the window's Close asks about its unsaved tabs
(`ServiceRegistrationTests` checks every one is).

**A list Settings keeps** (units, categories, locations, departments) is a table typed straight into, as TinapayanRMS's are: its
editor derives from `LookupTableEditor<TItem>` (UseCases/Settings: rights, the names apart, one transaction, one live
change), its client from `LookupTableClient<TItem>`, its endpoints come from `MapTable`, its screen state derives from
`LookupTableState<TRow, TItem>` with a `LookupTableRow<TItem>`, and its tab is a `LookupTable` with the columns. Its
records are small ones of UseCases' own, not the entities. One a form names is checked before it's deleted, so the
refusal names it: `ListRepository.IsReferencedAsync` finds every table with a Restrict foreign key to it in the model
(the locations' and the departments' `IsUsedAsync`). A form's picker of such a list that adds a name typed into it (an
item's Category, a requisition's Department) is a `PickField` bound to a `CategoryPicker<T>` (Presentation/Shared,
TinapayanRMS's): its `Begin`, `Pick` and `CommitAsync` on the picker's `OnArrive`, `ValueChanged` and `OnLeave`, what's
typed kept by the form from `OnTyped`, and the form's `Interaction<string, string?>` answered by the page with a text
prompt. The view adds the entry through the list's editor and reads itself again (`AddCategoryAsync`,
`AddDepartmentAsync`).

## 6. Conventions

PLAN.md's Conventions section has them all. The ones most often missed: one folder is one namespace; quantities are
`decimal`, never from a `double`; every rounding names its `MidpointRounding`; migrations come only from
`dotnet ef migrations add`; a change users can see updates the user manual in the same commit.
