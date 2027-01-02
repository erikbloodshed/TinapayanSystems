# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**`PLAN.md` is the project guide and the source of truth** for the tech stack, domain model, application architecture
and conventions. This file only covers what you need before you open it, and it doesn't repeat PLAN.md. Read PLAN.md by
section (`grep -n "^#" PLAN.md`). Its larger parts live in `docs/plan/`: the build plan with its phases, dated log and
open items (`build-plan.md`), the window's design notes (`maui-app.md`) and MMS Server's (`server.md`). Keep PLAN.md and
those files up to date when a decision changes: rewrite what they say, and log the change in the build plan.

TinapayanMMS is the raw-materials stores (warehouse) system of a bakery business: receiving from suppliers, purchase orders,
material transfers to the departments (production, the store, the kitchen…) typed in from their paper slips, returns to suppliers and to storage,
wastage, adjustments, count sheets and transfers, kept by place, at several locations. It's client and server (ADR
0002): **MMS Server**, an ASP.NET Core Windows service, is the only thing that touches PostgreSQL; **the MMS app**, a
.NET MAUI Blazor Hybrid window with Syncfusion Blazor screens, runs on every PC and reaches the server over HTTPS with a
pinned certificate. Everyone signs in with their own account.

**It's built phase by phase** (`docs/plan/build-plan.md`): check the phase table before assuming a part exists.

## Commands

Run everything from the repo root. The .NET 11 SDK (11.0.100) is pinned in `../global.json`, which also sets `test.runner`
to Microsoft.Testing.Platform. VSTest-style flags such as `--filter` and `--collect` don't work here.

```sh
dotnet build TinapayanMMS.slnx
dotnet test --solution TinapayanMMS.slnx                                          # all tests
dotnet test --project tests/TinapayanMMS.ApplicationCore.Tests --treenode-filter "/*/*/UnitConversionRulesTests/*"   # /assembly/namespace/class/test
dotnet run --project src/TinapayanMMS.Server                                      # MMS Server, https://localhost:5292
dotnet run --project src/TinapayanMMS.Maui                                        # the app's window
dotnet ef migrations add <Name>                                                   # from any folder: .config/dotnet-ef.json names Infrastructure
dotnet ef migrations has-pending-model-changes
dotnet ef dbcontext optimize --output-dir CompiledModels --namespace TinapayanMMS.Infrastructure.CompiledModels
pwsh -File scripts/Setup-Database.ps1                                           # a new PC: MMS's role and this user's pgpass.conf (-Backup <file> restores one)
pwsh -File scripts/Setup-Server.ps1                                             # as an administrator: MMS Server as a Windows service, its certificate, the firewall
pwsh -File scripts/Reset-Password.ps1 -UserName <user>                          # a forgotten password, on the server's PC
pwsh -File scripts/Test-Changed.ps1                                              # only the test projects your changes reach (-List, -Class, -Since, -Rerun)
pwsh -File scripts/Watch-Tests.ps1 Presentation -Class "*X*"                    # rerun a class on each save, by hot reload
pwsh -File scripts/Watch-App.ps1                                                # the window under dotnet watch, a saved screen shown at once: MMS Server on 5293, tinapayanmms_watch
pwsh -File scripts/Test-Window.ps1                                               # the window's check before an install, on a scratch server
pwsh -File scripts/Build-Installer.ps1                                           # TinapayanMMS-Setup-<v>.exe, the terminal setup, into artifacts/installer (-Offline: the offline one)
pwsh -File scripts/Test-Setup.ps1                                                # as an administrator: a test copy installed, updated, repaired, uninstalled, each failed and cut, beside the business's
```

- **The local check is a full rebuild**: `dotnet build TinapayanMMS.slnx --no-incremental -warnaserror`, before every
  push. An incremental build reports no warning for a project it doesn't rebuild.
- **A check that writes runs MMS Server on a scratch database**: `ConnectionStrings__Default="Host=localhost;Database=<scratch>;Username=tinapayanmms"`
  set for `dotnet run --project src/TinapayanMMS.Server` (the environment and the command line win over `server.json`). The
  first app to connect to an empty database makes its administrator.
- **A check's server runs on port 5293, beside the installed MMS Server** (the service `TinapayanMMSServer`, holding
  5292): `Kestrel__Endpoints__Https__Url=https://localhost:5293` for the server, `Server__Address` and `Server__Fingerprint`
  for the Debug app, as `Test-Window.ps1` sets them. Never stop the service for a check; do close any open copy of the app,
  as every copy shares the view state and the log.
- **Migrations come only from `dotnet ef migrations add`.** Never write or edit one by hand. MMS Server applies pending
  migrations as it starts. After any model change, regenerate the compiled model (`dotnet ef dbcontext optimize`, above);
  `CompiledModelTests` fail while it's stale.
- **Work counts as done** when the solution builds with no warnings, all tests pass, and any new migration applies
  cleanly to the local database. GitHub checks it after each push, with the full rebuild above,
  `dotnet ef migrations has-pending-model-changes` and the whole suite: look at its answer. Before the push,
  `../scripts/Check-BeforePush.ps1` runs the tests it can affect (the repository's ADRs 0009 and 0010). Changes go
  straight to `main`. A change
  users can see also updates the user manual, `docs/user-manual.md`, in the same change;
  a change to anything the developer manual, `docs/developer-manual.md`, describes updates it too.
- **Building the app needs the .NET MAUI workload**, `maui-windows` (11.0.0). A running copy of the app locks its
  build's DLLs: close it before building.
- **The build compiles the Syncfusion licence key into the app from the `SYNCFUSION_LICENSE_KEY` user environment
  variable.** `dotnet publish` fails without it.
- **MMS Server, `dotnet ef` and the tests need the local PostgreSQL 19 server** (service `postgresql-x64-19`,
  `localhost:5432`), reached as the `tinapayanmms` role, its password in `%APPDATA%\postgresql\pgpass.conf`. The dev
  database is `tinapayanmms` (an installed server's is `tinapayan`, shared with the business's other apps: the repository's
  `../docs/adr/0004-the-data-moves-into-one-database.md`); the tests use their own, never the dev one. `psql` isn't on the PATH:
  `& "C:\Program Files\PostgreSQL\19\bin\psql.exe" -h localhost -U tinapayanmms -d "dbname=tinapayanmms options=-csearch_path=mms"` (the tables are in MMS's section, the
  schema `mms`: the repository's `../docs/adr/0002-one-database-a-section-an-app.md`). Every table and column
  name is snake_case.
- **Build settings are centralized**: `../Directory.Build.props` (compiler settings, analyzers, target frameworks),
  `tests/Directory.Build.props` (TUnit and the shared test files for every `*.Tests` project) and
  `../Directory.Packages.props` (every package's version, shared with the business's other three apps: a `PackageReference`
  never carries one). `../scripts/Check-BeforePush.ps1` runs the affected tests of every app a change reaches, before a push.
- **Python is 3.15**: `python` and `py` both run it, in PowerShell and in Bash.
- **Docker isn't used anywhere in this project.**

## Architecture in brief

- **Architecture decisions are records in `docs/adr/`**: read the ones a change touches before it, and write one before
  adding a project, a layer, a framework or a library the code is built around, or a new kind of gate (ADR 0001).
- **Layers** (ADR 0010, `LayerTests.MayReference`):
  - `Domain`: entities, no dependencies. `ApplicationCore`: the rules (static `*Rules`), repository interfaces,
    validators, `BusinessRuleException`. `Infrastructure`: EF Core (snake_case), Dapper reads, repositories,
    `StockPoster`.
  - `UseCases`: the `I*Queries` and `I*Editor` interfaces and their records (public, the wire's contract) and their
    implementations (internal, registered by `AddTinapayanMMSUseCases`). They own the transaction, the rights, the
    saved-version check and the live change.
  - `Server`: endpoints, sessions, `ChangesHub`. `Client`: each use case over HTTPS. Neither is referenced by the other.
  - `Presentation`: the screens' states, no MAUI, Blazor or Syncfusion. `Components`: the screens, the app's composition
    root, never referencing Infrastructure. `Maui`: the window.
  - `installer/TinapayanMMS.Setup`: `TinapayanMMS-Setup.exe` (NativeAOT), what setup asks and plans here and MMS Server's
    search, check and set-up, over the setup the business's apps share (`../Shared/src/Tinapayan.Shared.Setup`, its
    transaction with rollback and the steps that change the PC, and `.Terminal`) (ADR 0031, 0034). Building it needs Visual Studio's C++ tools.
- **Stock changes only through `StockPoster`** (ADR 0022): levels and movements per item, location and sublocation,
  in the standard unit, never below 0 unless the business allows it; a posted form never changes (ADR 0024), but one that
  is reopened, which posts only what changed (ADRs 0050, 0065).
- **The gates are ratchets** (ADR 0013): never raise a listed number, add a type to a list or add a suppression to make
  the build or a test pass. Split the class, or go through a use case.
- **Quantities are `decimal`**: never turn a `double` into a `decimal`; every rounding names its `MidpointRounding`.
- **Tests (TUnit, AwesomeAssertions) use a real database**; `tests/CLAUDE.md` says how to write them.

## UI work

- **The screens and their shared components are TinapayanRMS's** (`../TinapayanRMS`), copied and renamed: when a
  screen's machinery is in doubt, read RMS's CLAUDE.md "UI work" section and the repository's developer manual,
  `../docs/developer-manual.md`, which describes what the apps' screens share. The same rules hold:
  prefer a Syncfusion component, use `TextField`, `NumberField`, `PickField` and `LineGrid` for what's typed, never write
  into a box that has the cursor, key a table's rows, tooltips are `data-title`, a component lets go in `Dispose` of what
  it hooked into, and a new Syncfusion component goes into `syncfusion.js`.
- **The theme is Syncfusion's Tailwind 3.4 lite, light**, recoloured to Catppuccin Latte with a **Mauve** accent in
  `app.css` (ADR 0007), its text the theme's own grays (`../docs/adr/0023-darker-text.md`). The page links
  `syncfusion.css`, which the build makes of the package's with the rules for only the components its packages have (`../docs/adr/0018-only-the-styles-an-app-can-use.md`).
- **To learn how a Syncfusion Blazor component is used**, ask the `syncfusion-blazor` MCP server (`.mcp.json`), then
  read the type with `ilspycmd`.
- **Check a screen in the app's window before calling it done**: bUnit has no web view.
