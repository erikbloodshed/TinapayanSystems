# Build Plan

Part of [PLAN.md](../../PLAN.md), the project guide. TinapayanMMS was planned on 2026-12-08 from the owner's request for a
raw-materials (stores) inventory system ("instead of sales, stock goes out through material issuance to production"),
built in .NET MAUI Blazor Hybrid on .NET 11, C# 15, PostgreSQL 19, TUnit and Syncfusion Blazor with the Tailwind light
theme, with TinapayanRMS as the reference for the ADRs, docs, project structure and naming, and TinapayanHub for multiple
units of measure, locations and its other features. The owner's choices, each asked: MMS runs the warehouse and its
purchasing, TinapayanBMS keeping planning, pre-weigh and its job orders (ADR 0019); items of MMS's own, linked to
TinapayanRMS (ADR 0020); quantities only (ADR 0025); lots and expiry (ADR 0023); stock at several locations (ADR 0022);
inFlow's units (ADR 0021); count sheets and CSV import and export from TinapayanHub; client and server (ADR 0002) with an
account per person (ADR 0004), HTTPS with a pinned certificate (ADR 0003) and live changes (ADR 0005); a public GitHub
repository.

Build phase by phase. Do not jump ahead: what a phase turns up that belongs to a later one goes to Open items below.

**Every phase:** tests at each layer (rules; persistence and use cases on PostgreSQL; every use case through `Client`
against MMS Server in memory; screen states; components; each draft's random sequences); the manuals updated; a row in
the log below; `/code-review`; a commit straight to `main` (ADR 0017), pushed; checked in the window with the run skill
against a server on a scratch database.

| Phase | Scope | Done when | Status |
|---|---|---|---|
| 0 | **Foundation**: the repository; the root build files (TinapayanRMS's, renamed, TUnit at 1.90.6); README, CLAUDE.md, PLAN.md, tests/CLAUDE.md; ADRs 0001–0025 and their index; this build plan, `maui-app.md` and `server.md`; the manuals' outlines; Dependabot, CodeRabbit, `.mcp.json`, `apm.yml`, the line-ending hook | The docs read against the plan; the first commit pushed to the public repository | Done 2026-12-08 |
| 1 | **The app's shell**: the solution and its nine projects and eight test projects; TinapayanRMS's screen machinery, shared components, layout, Vim keys and window copied and renamed; the Mauve theme; the activity bar with *Not here yet* pages; the Architecture, DocPaths, SyncfusionScripts, AppIcons and ServiceRegistration tests; PageScripts.Tests; the run skill; `Test-Changed.ps1` and `Watch-Tests.ps1`; CI (`.github/workflows/build.yml`, TinapayanRMS's with the role `tinapayanmms`), which builds the solution and so comes with it | `dotnet build -warnaserror` clean, every test passing on the PC and in CI, the window opening | Done 2026-12-08 |
| 2 | **Server, database and accounts**: MMS Server (console in development, a Windows service installed); the DbContext and `InitialCreate`; the compiled model; migrating as it starts; `/status`; the certificate and the app's pinning; the first administrator, sign-in, sessions and rights; failures as status codes; the Client base; the app's sign-in and lock; Settings → My Account, Users and Rights, Server; `Setup-Database.ps1`, `Setup-Server.ps1`, `Reset-Password.ps1` | Two windows signed in as two users; a wrong fingerprint refused; 401 and 403 tested | Not started |
| 3 | **Live changes**: `IChangeFeed`, `ChangesHub`, `ChangeFeedClient`, the screens reloading, the approvals waiting in the title bar | A save in one window shows in the other without a refresh | Not started |
| 4 | **Reference data**: Settings → Units of Measure, Categories, Locations and Sublocations, Stores; the Suppliers screen with its catalog | Tests at each layer; the manuals | Not started |
| 5 | **Items**: the record view; units and factors; reorder figures; default place; expiry; the TinapayanRMS link and Import | The import checked against TinapayanRMS's Recipe API on this PC, read only | Not started |
| 6 | **Stock and Receiving**: `StockLot`, `StockLevel`, `StockMovement`, `StockPoster`; numbering; receipts without a purchase order; the Items' Stock and Stock Card tabs | Movements add up to the levels; two receipts at once both count | Not started |
| 7 | **Purchasing**: purchase orders with approval and the price check; receiving against one, in part or closed short; returns to the supplier; Reorder Stock | Reorder → PO → approval → placing → a partial receipt → closing short, tested | Not started |
| 8 | **Requisitions and approval** (MRS) | Every step and refusal tested, the requester's own approval among them | Not started |
| 9 | **Releases (MIS) and returns (RTS)** | Earliest expiry first across places; never below 0; two releases of one lot at once | Not started |
| 10 | **Stock Control**: wastage, adjustments, count sheets, transfers | Each one's effect on stock; a count taken while issuing goes on | Not started |
| 11 | **Reports, and CSV import and export** | The figures match a scenario worked out by hand; a CSV round trip | Not started |
| 12 | **Find, the printouts, the Vim commands; the MSI (Client and Server features) and its scripts** | Both features build; `Test-Window.ps1` passes against a scratch server | Not started |
| 13 | **Finish**: the docs read against the code; a sweep for other apps' names; the open items written | Everything green | Not started |

## Log

| Date | What changed | Status |
|---|---|---|
| 2026-12-08 | **Phase 0, the foundation** (the owner: "implement the plan and create public Github repository for this on my github account"). The repository, its root build files taken from TinapayanRMS and renamed (`global.json`, `Directory.Build.props`, `Directory.Packages.props` with TUnit at 1.90.6, the SignalR client and no MCP or BenchmarkDotNet packages, `.editorconfig`, `.globalconfig`, `BannedSymbols.txt`, `.gitattributes`), the tests' shared files, Dependabot, CodeRabbit (with instructions for the use cases, the server and `StockPoster`), `.mcp.json` and `apm.yml` as TinapayanSMS's, and the line-ending hook. ADRs 0001–0025: 0006–0018 are TinapayanRMS's, taken over and renumbered; 0002–0005 and 0019–0025 are MMS's own. PLAN.md, CLAUDE.md, README.md, tests/CLAUDE.md, this plan, `maui-app.md`, `server.md` and the manuals' outlines. Job orders are left to TinapayanBMS (the owner: "Remove Job Orders from the feature. BMS handles that one."): a requisition carries BMS's reference as text. No code yet, so no CI: its workflow builds the solution, and comes with Phase 1. | Done |
| 2026-12-08 | **Phase 1, the app's shell** (the owner: "let's do the remaining phases"). The solution (`TinapayanMMS.slnx`) with its nine projects, MMS Server and the Client among them (ADR 0002), each referencing only what ADR 0010 allows. From TinapayanRMS, copied and renamed: the screens' machinery (Presentation's `Shared/`, `Trees/`, `App/`), the shared components, the layout, the Vim keys, the Settings dialog (Keyboard its one tab so far), the window (Maui), `app.js` and `vim.js`, their tests, the architecture gates with every list empty, `Test-Changed.ps1`, `Watch-Tests.ps1` and the run skill (port 9225). Not copied: RMS's own screens, its printing, its local database's backups, readiness and sign-in, which MMS Server takes (Phases 2 and 12). The accent is Latte Mauve, its shades mixed as RMS's are from Sapphire; the activity bar has MMS's eight screens, each a *Not here yet* page naming its phase; the window opens unlocked until Phase 2's sign-in. MMS Server is a minimal ASP.NET Core host with `GET /status` (`ServerHost`, `ServerStatus`). `SavedVersionRules` compares `UpdatedAt`, as RMS's does, in place of the `xmin` PLAN.md and ADR 0012 first named. CI (`.github/workflows/build.yml`) builds and tests the solution, its migration check waiting for Phase 2's DbContext. Moved to Phase 2: `DataAccessTests` (it plants its cases on data-access ports, which come then) and the Infrastructure and UseCases test projects (a test project with no tests fails the run). Moved to the phases of the screens they test: `RecordTabStripTests` and `SettingsDialogTests`. 540 tests pass; `smoke` drew every screen and Settings in the window. | Done |

## Open items (for later phases)

- **TinapayanBMS's hand-over** (ADR 0019), a change in that repository once MMS is in use: its receiving, purchases and
  the warehouse's side of its requisitions retire; it files its requisitions in MMS and reads the warehouse's balances
  through MMS Server. Its stock cards held no movement on 2026-12-08, so there's nothing to move.
- **Filling a requisition from a recipe** (TinapayanRMS's mixes × batches, through the item link).
- **TinapayanHub's features left out for now**: notes, attachments and custom fields; the dashboard and saved reports;
  barcodes and labels.
- **Benchmarks and their budgets**, as TinapayanRMS's ADR 0008 has them, once there's data to measure.
- **An MCP server** for questions about stock, as TinapayanRMS has for costing.
