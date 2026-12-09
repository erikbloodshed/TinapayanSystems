# TinapayanMMS Developer Manual

How TinapayanMMS is built and how to work on it, for a developer who knows C# but not this codebase.

> **PLAN.md is the source of truth** for the tech stack, the domain model, the architecture and the conventions; the
> records in `docs/adr/` say why. This manual follows the code. Where they disagree, the code and PLAN.md win: fix this
> manual.

| Document | Written for | What it covers |
|---|---|---|
| `docs/user-manual.md` | The warehouse's and production's staff | Each screen and the everyday jobs |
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

**Two record views may share a state class**: Wastage and Adjustments are `WastageState` and `AdjustmentsState`, each a
`StockAdjustmentsState` for its `AdjustmentKind`, with the services they share in one `StockAdjustmentServices` record
(the screen-state constructor's limit is six). `ServiceRegistrationTests` finds a record view through its base classes, so
each such state is still registered as an `IOpenForms`.

**A form that waits for approval** checks the area's Approve right and `ApprovalRules.EnsureNotRaiser` on the server, and
adds its count to `ApprovalsWaiting`, which the title bar's badge shows (`ApprovalsState`).

**A record view is registered as `IOpenForms`** beside itself, so the window's Close asks about its unsaved tabs
(`ServiceRegistrationTests` checks every one is).

**A list Settings keeps** (units, categories, locations) is a table typed straight into, as TinapayanRMS's are: its
editor derives from `LookupTableEditor<TItem>` (UseCases/Settings: rights, the names apart, one transaction, one live
change), its client from `LookupTableClient<TItem>`, its endpoints come from `MapTable`, its screen state derives from
`LookupTableState<TRow, TItem>` with a `LookupTableRow<TItem>`, and its tab is a `LookupTable` with the columns. Its
records are small ones of UseCases' own, not the entities.

## 6. Conventions

PLAN.md's Conventions section has them all. The ones most often missed: one folder is one namespace; quantities are
`decimal`, never from a `double`; every rounding names its `MidpointRounding`; migrations come only from
`dotnet ef migrations add`; a change users can see updates the user manual in the same commit.
