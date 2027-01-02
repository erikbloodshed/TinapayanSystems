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

- Windows 11, the .NET 11 SDK (11.0.100, `../global.json`) and the `maui-windows` workload
  (`dotnet workload install maui-windows`, from an administrator terminal).
- PostgreSQL 19 (EDB's installer, service `postgresql-x64-19`), with a `tinapayanmms` role that can create databases,
  its password in `%APPDATA%\postgresql\pgpass.conf`.
- `dotnet-ef` 11 as a global tool (`dotnet tool install --global dotnet-ef --version 11.0.0`).
- The `SYNCFUSION_LICENSE_KEY` user environment variable.
- For `Build-Installer.ps1`: Visual Studio's C++ tools ("Desktop development with C++"), NativeAOT's linker for setup.

## 3. Getting started

```sh
dotnet build TinapayanMMS.slnx
dotnet test --solution TinapayanMMS.slnx
dotnet run --project src/TinapayanMMS.Server   # MMS Server
dotnet run --project src/TinapayanMMS.Maui     # the app's window
```

An installed MMS Server holds port 5292, and refuses the Debug app, as one of another version than its own (ADR 0002). On
its PC, `scripts/Watch-App.ps1` gives the app a server of its own.

While developing, `pwsh -File scripts/Test-Changed.ps1` runs only the test projects a change reaches, and
`pwsh -File scripts/Watch-Tests.ps1 <Project> -Class "*X*"` reruns a class on each save. `pwsh -File scripts/Watch-App.ps1`
runs the window under `dotnet watch`, a saved screen (`.razor`, C#, CSS) shown in it within seconds, by hot reload: it
starts MMS Server's Debug build on port 5293, beside the installed one, on `tinapayanmms_watch`, a working copy of the
dev database (which installing the app makes read-only: the repository's ADR 0004), and stops it as the watch ends. Before every
push, `../scripts/Check-BeforePush.ps1` runs the tests it can affect, in every app it reaches. After it, GitHub builds with
warnings as errors, looks for a missing migration and runs every test: look at its answer (the repository's ADRs 0009 and 0010).

**Before an install**, `pwsh -File scripts/Test-Window.ps1` checks the window, which no test opens: it runs MMS
Server on a scratch database (`tinapayanmms_window`) on port 5293 (`-Port`), beside the installed MMS Server on 5292,
which it never stops, seeds it over the API, starts the Debug app signed in through the
run-tinapayanmms driver, runs the driver's smoke pass, checks the close question (Close asks about an unsaved item, and
No closes), and fails on an error in the app's log or the server's output. `-Exe` checks another copy, a trial install or
the one `Build-Installer.ps1` published (`artifacts/installer/app`), with the MMS Server that came with it. That starts at
the sign-in panel, which has to ask for a user: refused, it would say why instead. It refuses while any copy of the app is
open, as every copy shares the view state and the log.

**A file going out or coming in** (Export, Import, a logo's Choose…, Export to PDF) goes through Windows' own Save and
Open dialogs, which an unpackaged app's picker shows from `PickerHost.exe`, not from the app. The run skill's driver
answers them: `driver.ps1 file <path> <selector>` clicks what opens the dialog and answers it with the path
(`answer-dialog.ps1`: the dialog found by its window handle, its File name box set and its Save/Open button pressed by
window messages, as UI Automation doesn't reach them across the broker's process).

**The setup** (ADR 0031, 0034): `pwsh -File scripts/Build-Installer.ps1` (the repository's `../scripts/Build-Setup.ps1`,
for this app) publishes the app, MMS Server (Release, the setup's version) and setup itself
(`installer/TinapayanMMS.Setup`, NativeAOT, about 9 MB), gathers the administrator's scripts and the prerequisites' list
(`../Shared/installer/prerequisites.json`), and has setup append them to a copy of itself (`--pack`, run as the invoker,
as setup otherwise asks for an administrator), into `artifacts/installer/TinapayanMMS-Setup-1.0.<commits>.exe`;
`-Offline` downloads the prerequisites once, each checked, and carries them too. `-UpdatePrerequisites [-PostgresVersion
19.x-y]` rewrites that list, every app's setup's, from .NET's release metadata and EDB's `.sha256`, to review and
commit.

Setup is MMS's own questions, plan and server (`installer/TinapayanMMS.Setup`) over the business's one setup
(`../Shared/src/Tinapayan.Shared.Setup` and `.Terminal`, the repository's ADR 0003). Its rules (`SetupFlow`, what it
asks and what's chosen in the end; `SetupPlanRules`, what a role lacks and when the postgres password is asked, made or
kept; `InstallPlanRules`, the steps of each install in their order; `StepFactory`, the steps that do them, under an
`InstallIdentity`'s names); the shared setup's `Transactions/`, the transaction they run in (`TransactionRunner` writes
each step's way back, `UndoAction`s that put themselves back, to a write-ahead journal before the step changes anything;
a failure or a cancel puts back every step begun, last first; a setup that finds the journal finishes it,
`RecoverAsync`); `Windows/`, the steps that change the PC (the registry, MMS Server's service through advapi32, its
firewall rules through netsh, the MSI an older installer left, removed through msiexec and put back from Windows' copy,
MMS's section of the database copied aside before an update and put back by renames, MMS Server set up
in PostgreSQL through `Setup-Database.ps1`, folders kept for Administrators and SYSTEM, shortcuts through the shell's
ShellLink), behind `WindowsPorts`; and `Payloads/`, what setup carries (a zip on its own exe, every file's SHA-256 in
its manifest). The exe (`SetupRun`) reads the PC (`MachineReader`), asks (`Questions`, Spectre.Console) or takes IT's
switches, installs the prerequisites for good, then runs the transaction with a recovery task registered (`schtasks`,
`--recover` as Windows starts) and the window's closing starting a recovery at once (`Lifeline`). Its log is in
`%ProgramData%\TinapayanMMS\Setup\Logs`. `Setup.Tests` fails and cuts installs at every point, on real folders, files,
registry and PostgreSQL, the service, firewall and Windows Installer faked (ADR 0014).

**The database the business's apps share** (the repository's
[ADR 0004](../../docs/adr/0004-the-data-moves-into-one-database.md)) is `tinapayan`, with a section for each app, MMS's `mms`,
which its role alone opens. An update of a server set up on the database MMS had to itself, `tinapayanmms`
(`TinapayanMMSApp`'s `EarlierDatabase`), makes the section as postgres (`MakeSectionStep`), points `server.json` at it with
`Database:MoveFrom` naming the old one (`PointServerStep`), and `--update-database` moves the data in: counted table by table,
the old database then kept read-only. A server on a database of any other name stays on it. `DatabaseUpdaterTests` move one, and
TinapayanRMS's `SharedDatabaseTests` run the steps the apps share as postgres, on a server of their own.

**Trying setup for real** needs an administrator, and this PC's MMS Server is the business's: `--test-instance Test`
installs a test copy beside it (`InstallIdentity.ForTest`: Program Files\TinapayanMMS-Test, the service
TinapayanMMSServerTest on port 5296, the database `tinapayan_setuptest` and the role `tinapayanmms_setuptest` (apart from the business's, so
nothing done to it reaches the business's MMS Server), its own registry key, firewall rules and recovery task, no
shortcuts), and `--fail-after <point>` (with `--crash`, a power cut) makes it fail there, to see its rollback; a point
the run never reaches (each kind of run passes its own: a first install copies no database aside, a repair updates none)
puts it back too and ends 87, so a test can't pass having tested nothing; and the script reads each run's log to see it
failed (or stopped dead) at its own point, not at something else on the way. `scripts/Test-Setup.ps1`, in an
administrator PowerShell, runs a test copy through a first install, an update (the same setup, its Apps & features entry
made to say 1.0.0, so its database is copied aside and updated and its files set aside), a repair and an uninstall, each
failing and cut short at points it reaches, then done, checking each time that the test copy is as it should be
(answering, after a failure put back) and the business's MMS Server and database untouched, stopping at once if setup names any
database but the test copy's; it takes away what an earlier run left first,
and checks its own cleanup at the end. PostgreSQL is on 5432 alone (ADR 0008): setup reads the port PostgreSQL 19
listens on from its data folder, never the registry's, which goes stale (this PC's says 5433). Stopping a service waits
for its process to end, not only for Windows to say it's stopped: until then its files can't be moved.

**What setup leaves on a PC**: the app in `Program Files\TinapayanMMS`, with `installation.ini` beside it (`[Server]
Address=`, `Fingerprint=`), which `MauiProgram` reads over `appsettings.json` and under the environment; MMS Server in its
`Server` folder as the service `TinapayanMMSServer` (its own virtual account, restart on failure, the firewall rules on
5292: TCP, and UDP for setup's question, ADR 0030); `HKLM\Software\TinapayanMMS` (`ServerAddress`, `ServerFingerprint`,
`ServerConfigured`, `ServerCertificateFingerprint`) and `HKLM\Software\Tinapayan` (`PostgresPasswordKept`); its entry in Apps & features, whose Modify
and Uninstall run setup's copy of itself in `%ProgramData%\TinapayanMMS\Setup\<version>`. `Setup-Server.ps1` still sets
a server up by hand. `Install-TinapayanMMS.ps1` (`-ServerAddress`, `-Fingerprint`) installs a per-user copy from source
and `Uninstall-TinapayanMMS.ps1` removes it; `Undo-Update.ps1` stops the service, restores the newest Before update
backup of MMS's section (the updated one kept aside, as `mms_before_undo_…`) or, after the update that moved the data into
`tinapayan` (the version in HKLM's `DataMovedBy`, or `-BeforeTheMove`), puts MMS Server back on `tinapayanmms` and, with `-Setup`, uninstalls setup's install and installs the
older setup (`-Msi`: an older MSI, for a version from before setup).

## 4. The solution

| Project | What it holds |
|---|---|
| `src/TinapayanMMS.Domain` | The entities and enums |
| `src/TinapayanMMS.ApplicationCore` | The rules, the repository interfaces, the validators |
| `src/TinapayanMMS.Infrastructure` | EF Core and Dapper, the repositories, `StockPoster` (MMS Server's alone) |
| `src/TinapayanMMS.UseCases` | The use cases: the wire's contract, and their implementations (internal) |
| `src/TinapayanMMS.Server` | MMS Server: `ServerHost`, the endpoints, sessions, the live changes |
| `src/TinapayanMMS.Client` | The use cases over HTTPS, the pinned certificate, the session |
| `src/TinapayanMMS.Presentation` | The screens' states (`ObservableState`, `ScreenCommand`), with no UI framework |
| `src/TinapayanMMS.Components` | The screens (Razor, Syncfusion), the layout, the Vim keys, `ServiceRegistration` |
| `src/TinapayanMMS.Maui` | The window that hosts the screens |
| `installer/TinapayanMMS.Setup` | `TinapayanMMS-Setup.exe` (NativeAOT): what it asks and plans, MMS Server's search, check and set-up, over the shared setup |

The layers are checked by `LayerTests` (`tests/TinapayanMMS.Components.Tests/Architecture`): a new project needs an ADR
and a row in its `MayReference` table. The screens' machinery is the business's apps' own, in `../Shared`: the repository's
[developer manual](../../docs/developer-manual.md) describes it (the screens' state, the shared components, `LineGrid`,
the Vim keys, the theme, Syncfusion, and how they're tested).

## 5. Client and server

The screens hold use-case interfaces (`I*Queries`, `I*Editor`) and never know where they run (ADR 0002, ADR 0010). Adding a
use case takes the same steps every time:

1. **The contract**, in `src/TinapayanMMS.UseCases/<Area>/`: the interface and its request and result records, public.
   List every record it takes or gives in `WireJson` (`src/TinapayanMMS.UseCases/Wire/WireJson.cs`).
2. **The implementation**, in the same folder, `internal sealed`, checking the rights against `ICurrentUser` (`AccessRules`)
   and running its writes in `IUnitOfWork.RunAsync`. Register it in `UseCaseRegistration.AddTinapayanMMSUseCases`.
3. **The endpoint**, in `src/TinapayanMMS.Server/Endpoints/<Area>Endpoints.cs`: thin, the use case doing the work, under
   `RequireAuthorization()`. Map it in `EndpointMap`, with the app's own.
4. **The client**, in `src/TinapayanMMS.Client/<Area>/`: the interface over `ServerConnection`, registered in
   `ClientRegistration.AddUseCaseClients`.
5. **The tests**: the rules and the use case in `UseCases.Tests`, on its database as a test user (`UseCasesAs`), and its round
   trip in `Server.Tests` through the client (`WireTestBase`). `ContractTests` fails while an interface has no client or no
   implementation.

**Live changes** (ADR 0005): a use case that changes something shared calls `IChangeFeed.Published(area, id)` once its
transaction has committed. A page that shows that area lists it in `ReloadsOn` (`ScreenBase`), and loads again when any
PC changes it: once for all that one save changed, 200 ms after the first (`ChangeReloads`). A form that's being typed into keeps what's typed: its Save is refused if the record changed meanwhile.
`EverySaveAnnouncesTests` runs every save there is and compares the database before and after: add a new one to it, or say in
`TellsNoOne` why no one is told; a new table says in `AreaOf` what a change to it is announced as.

A use case's failure crosses the wire as its kind (`ApiError`): a `BusinessRuleException` is 422, a `SavedSinceException`
409, a `NoRightException` 403, a `NotSignedInException` 401, and the client throws each again, so a screen's `Failure.Of`
reads them as it would in process.

**A new record's save takes a key** (ADR 0054), unless its unique name stops a second: `Guid? SaveKey` on the request, sent
from the form's `SaveKeyToSend`, and `SaveOnce.RunAsync` in place of `IUnitOfWork.RunAsync`. Sent again because the network
lost its answer, it's told the first one. `SaveOnceTests` and `SentAgainTests` (with `LosesAnswers`) have a case for each.

**A record view** (Items; later the forms) is TinapayanRMS's: a `RecordViewState<TForm>` holding the lists every form
reads and a tab per record, each a `RecordScreenState<TSnapshot>` with its own undo over a snapshot record of the form; a
`RecordList` with its rows (`TreeRows`, `TreeLeaves`, `FolderMemory`) for the list; and the pages `RecordViewBase`,
a list card over `FolderTree`, and a `FormBase` form view. Its tabs are the window's (`WorkspaceTabs`, ADR 0058), not a
`RecordTabStrip`, and what's picked takes the one showing (`OpensInPlace`): `AddRecordView` in `ServiceRegistration` gives it them, and `MenuModules` their names (the repository's developer manual, "The Menu and the window's tabs"). `Items/` in Presentation and Components is
the one to copy.

**A list card is a table**, not TinapayanRMS's tree of folders: a flat row per record, with a column each for what tells one
from another. There are two, the Items list (`ItemRows`, `ItemsListCard`) and the numbered forms' (`FormsList`,
`FormsListCard`): one `ItemRow : ListTreeNode` per item, or `FormListRow` per form, drawn by `FolderTree` with `ChildrenOf` always null,
so picking, the keys, the menus and naming in place are the same machinery, while the row's columns are the card's own
(its CSS grid in `app.css`, `columns-card`, the headers and the rows sharing the card's `--sheet-columns`). Both draw only the rows in view:
`FolderTree`'s `RowHeight`, given `SheetRow.Height`, which has to be `--line-row`'s (`SheetRowTests`). Every list card is drawn as a sheet
(`app.css`, "The list cards as sheets"): its rows and heading the line grid's height (`--line-row`, 22px in
`app.css`, as a purchase order's lines; a button and a box keep `--control-height`'s 24px), a line under each, and the list's background ruled the
same, so the lines run on down its empty rows; a table's columns after its first are of a width in pixels, which the
background draws its column lines at (`--sheet-v1`, `--sheet-v2`), and its heading row (`sheet-head`) is in the same
scrolling box as its rows (`sheet-scroll`), kept at its top (sticky), so a scroll bar narrows both alike and the lines reach
the card's edge. Suppliers and Settings → Users are tables of the same kind over a plain list of buttons
(`sheet-body`, `sheet-cell`, their columns in `--sheet-columns`). A table sorts by the column its header
picks (`ItemsColumn`, `ItemsList.SortByCommand`, remembered in the `IViewStateStore` under `ItemsList.SortKey`; a forms' list the same, under its own name), drags
nothing and renames on no second click: `IListTreeScreen.CanDrag` is false, `RenamesOnSecondClick` goes unpassed so that a
click in a row of columns only picks it, and a record is filed by Move to and named again from the row menu or F2. A column that shows a figure from another
part of the app (an item's stock on hand) puts that part's `ChangeArea` in the page's `ReloadsOn`.

**Stock changes only through `StockPoster`** (ADR 0022): a use case that moves stock posts its movements (`PostAsync`),
each an item's from one place and to another (`StockPlace`, a location and sublocation: there are no lots, ADR 0049),
inside its own `IUnitOfWork.RunAsync`, which the poster joins. A level is one per item and place, its sublocation compared
without case, as every string column's collation does. Nothing else writes `stock_levels` or `stock_movements`. A numbered form takes its number with
`TakeNumberAsync(series, year)` in the same transaction, as it's posted, never as a draft is saved (ADR 0024).

**The floor on a level is `StockPoster`'s, not the table's.** `stock_levels` has no check that the quantity is 0 or
above: the business can allow negative stock at any time (Settings → Stock and Purchasing, off as a new business starts), and
`StockPoster` reads that setting in the posting's own transaction, so a Settings save can't land between the check and
the write. Where it's allowed, `IStockReads`' lists of places (`StockAtPlace`) also give a place at 0, so a material transfer can
take from the place whose receipt isn't typed in yet, and each form that takes stock out puts `StockRules.BelowZeroWarning` before its own
question. The warning is the screens' courtesy and the check is the server's, as with the rights: a screen warns from the
figures it last read, and where the business doesn't allow it there's no warning at all, because the server refuses it.

**A form whose save settles plans first and posts once.** A purchase order's Save settles its Receive tab, and a
material transfer's Transfer or a return's Return settles its lines (`SettledLines`, ADR 0050): each line keeps what was
last settled beside what's typed, the settling plans the `StockPosting`s their difference asks for (a reversal at the old
place, a posting at the new), and posts them all together, what comes into a place before what leaves one, then copies
what's typed into what's settled. Posting line by line would refuse a settle whose net is sound — a line moved from one
shelf to another — since `StockPoster` keeps every level at or above 0 (where the business doesn't allow negative stock),
one posting at a time.

**A numbered form's screen** (Purchase Orders, Material Transfers, Returns, Stock Control's four) is a record view whose list
is the generic `FormsList`, a table by number, status and date, the newest first to start with: the view maps its summaries
to `FormListEntry`s (the status in its form's words, what it comes to, its step for the order by status, what the tooltips say) and
implements `IFormsListHost`; `Shared/FormsListCard.razor` draws it. A form's lines are a `LineGrid` typed straight into,
as TinapayanRMS's are: a wide one gets a class with a minimum width and its narrow columns' widths, and scrolls in its
card. A day is a `DateField` (`SfDatePicker`, one undo step a change). A form's buttons are
`Shared/FormToolbar.razor`, and its header is `Shared/FormHeader.razor`: rows of `header-fields` on the left, and on the right
its `Fact`s, text two to a row; no form has tiles. A status is the shared `StatusBadge`, in the list and on the form: its colour is the
`FormTone` the view's state gives it (`ToneOf`, beside `StatusText`); tables, printed pages and Excel have the word alone. The toolbar's **Excel** saves the `ExcelTable` the form gives it, its lines or the table of the tab
showing (each tab has a `Workbook`), by
`Shared/ExportTableButton.razor`: it saves the grid's `Workbook` as shown, in its
order, suggesting "<of> <title> yyyy-MM-dd.xlsx" (`FileNameOf`, with what Windows won't take in a name as a dash), and its
`QuantityCell` writes a quantity as a number with its unit shown after it. An item's Suppliers, Movement History and
Order History, a supplier's Supplier's Products and Order History, a purchase order's Purchase and Receive tabs, and a material transfer's and a return's lines have one.

**The wire's JSON is source-generated contexts by area**: `WireJson` (accounts, settings, server), `StockWireJson`
(items, stock), `PurchasingWireJson` (purchase orders, what came in on them, Reorder Stock), `TransfersWireJson` (material transfers and returns), `StockControlWireJson` (wastage,
adjustments, count sheets and transfers), `ReportsWireJson` (the reports) and `DataWireJson` (Settings → Import and Export's CSV),
each kept under its coupling limit;
MMS Server chains them all. A new area's records get a context of their own, chained in `ServerHost`. A form's number
comes from `IFormNumberSource`.

**A form that takes from another locks it first** (FOR UPDATE, in the save's transaction): a material transfer or a
return locks its own row before the saved-version check, and a return then locks the purchase orders or transfers its
lines take back, in id order, and reads what's left of them again under the lock, so two returns at once can't both
take the same remainder. Stock itself is guarded by `StockPoster`'s lock on the items.

**The reports fold the movement log** (`ReportRules`, over `IReportReads`): stock on hand as of a day is every movement
before its end, each taking its quantity from its From place and adding it to its To place, so no report reads
`stock_levels`, and a report of an earlier day reads the stock as it was. A day crosses the wire as `yyyy-MM-dd` in the
address.

**A report's table** is the shared `ReportTable` (the repository's `docs/developer-manual.md`) over the state's `TableRows`,
given its `LineColumn`s, which `Reports.razor` makes once, in its constructor, and `SheetRow.Height` for its rows. The page
knows the one showing as an `IReportTable`: its `Workbook`, and the `Csv` and the `Printout` that `ReportFiles`
(`Pages/Reports/`) makes of its cells, are every row its filters leave, in its order, so what's saved or printed is what's on
the screen. The columns' widths are in `wwwroot/css/reports.css`, by the report's `CssClass`. Reorder Stock is laid out the
same, a `LineGrid` with a tick and a quantity to type, so it neither sorts nor filters.

**Settings → Import and Export's CSV crosses the wire as text** (`CsvText`, `DataImportRequest`): the app reads and writes the files,
MMS Server parses them (`CsvFormat`, TinapayanHub's) and imports items and suppliers through `IItemEditor` and
`ISupplierEditor`, so their rules hold. Opening stock (`OpeningStock`) is posted as one adjustment of Opening movements,
the administrator's import its own approval, and only once every line reads right.

**Settings → Master Reset** (ADR 0028, `IMasterReset`) backs up first, then `DatabaseReset` empties every table
of the EF model, both in one unit of work holding the writes' lock, but `users`, `user_access_rights` and `user_sessions`, which keep the administrator
who asked and their sign-in. A new table is emptied with no change there; a new seed row (`HasData`) must be put back
there as the Warehouse is (`LocationConfiguration.Warehouse`), since the compiled model carries no seed data. A required
link from a kept table to an emptied one stops the reset. `MasterResetTests` fills the tables and checks every one.

**Find** (`IQuickFindQueries`, over `IFindReads`) reads every item, supplier and numbered form the user may view, each
with the address it opens at; `QuickFindState.Match` ranks them as TinapayanRMS's Find does. **Printouts** are built in
Presentation (`FormPrintouts`, one per form, from the form as it shows; `ReportFiles.Printout` for a report, as its table shows)
as a `Printout`, which `PrintDocument` lays out on Settings → Printing's page (`PrintPage`, read again each time the Print
dialog opens: the paper, its margins, the heading and logo Settings → Company has, the note at each page's foot, the type) and app.js
breaks into pages; `PrintPreviews` opens the Print
dialog, and `FormPrints` says what a form offers, for its Print button and the Vim keys' `:print`. A record view passes
`:revert` and `:print` to the form it shows (`IRevertScreen`, `IShownForm`).

**Two record views may share a state class**: Wastage and Adjustments are `WastageState` and `AdjustmentsState`, each a
`StockAdjustmentsState` for its `AdjustmentKind`, with the services they share in one `StockAdjustmentServices` record
(the screen-state constructor's limit is six). `ServiceRegistrationTests` finds a record view through its base classes, so
each such state is still registered as an `IOpenForms`.

**A record view is registered as `IOpenForms`** beside itself, so the window's Close asks about its unsaved tabs
(`ServiceRegistrationTests` checks every one is).

**Settings is the dialog the business's apps share**, its pages the tabs of a few entries (the repository's
[ADR 0013](../../docs/adr/0013-settings-in-groups.md) and [0024](../../docs/adr/0024-settings-entries-with-tabs.md)): MMS's are in `Pages/Settings/SettingsPages.cs`, the server's own (Connected
Apps, Server Certificate, Users, Sign-Ins, Import and Export, Backups, Master Reset) listed for an administrator alone. A page with
something to save draws a `SettingsSaveBar` at its foot over its state, a `SettingsFormState` or another `ISettingsForm`, and is
never left with changes unsaved without asking. Its layout is the business's apps' (the shared `base.css`, ADR 0066): a page's cards go one under another in a
`card-wrap`, each as wide as the page, and a box with buttons on its line is in a `field-actions`. TinapayanRMS's developer manual says how to add one ("Add a page to Settings").

**A list Settings keeps** (units, categories, locations, departments) is a table typed straight into, as TinapayanRMS's are: its
editor derives from `LookupTableEditor<TItem>` (UseCases/Settings: rights, the names apart, one transaction, one live
change), its client from `LookupTableClient<TItem>`, its endpoints come from `MapTable`, its screen state derives from
`LookupTableState<TRow, TItem>` with a `LookupTableRow<TItem>`, and its page is a `LookupTable` with the columns. Its
records are small ones of UseCases' own, not the entities. One a form names is checked before it's deleted, so the
refusal names it: `ListRepository.IsReferencedAsync` finds every table with a Restrict foreign key to it in the model
(the locations' and the departments' `IsUsedAsync`). A form's picker of such a list that adds a name typed into it (an
item's Category, a material transfer's Department) is a `PickField` bound to a `CategoryPicker<T>` (Presentation/Shared,
TinapayanRMS's): its `Begin`, `Pick` and `CommitAsync` on the picker's `OnArrive`, `ValueChanged` and `OnLeave`, what's
typed kept by the form from `OnTyped`, and the form's `Interaction<string, string?>` answered by the page with a text
prompt. The view adds the entry through the list's editor and reads itself again (`AddCategoryAsync`,
`AddDepartmentAsync`). An item's three unit pickers (Standard, Purchasing and Issuing) work the same way through
`UnitPicker` (Presentation/Shared, MMS's own): a unit is picked by its name or its abbreviation, and shown by its
abbreviation ("kg"), as every screen's unit is, and one that isn't kept yet asks for a name and an abbreviation, both of which a unit needs, in
`NewUnitDialog` rather than the text prompt; `ItemsState.AddUnitAsync` adds it. Its pick is awaited, so a saved item's
new standard unit asks its conversion after (docs/adr/0044), and the unit the picker had is put back only where it no
longer holds it: picking goes through the screen's `RunSafelyAsync`, which would take away the failure a refused unit
has just shown. The categories and units the Items view adds to reach it bundled as `ItemLookupEditors`.

## 6. Conventions

PLAN.md's Conventions section has them all. The ones most often missed: one folder is one namespace; quantities are
`decimal`, never from a `double`; every rounding names its `MidpointRounding`; migrations come only from
`dotnet ef migrations add`; a change users can see updates the user manual in the same commit.
