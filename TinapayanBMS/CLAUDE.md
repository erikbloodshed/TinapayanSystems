# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

**`PLAN.md` is the project guide and the source of truth** for the domain model, architecture, conventions and the build plan with its open items. This file only covers what you need before you open it. Keep PLAN.md up to date when a decision changes.

TinapayanBMS is a desktop app for a bakeshop. It keeps a copy of TinapayanRMS's recipes (`../TinapayanRMS`), synced through RMS's read-only Recipe API, plans production from it (planning moved here from RMS), splits each mix's ingredients into component groups (Main, Dry, Wet, …), and tracks the weighed packs as inventory. It follows TinapayanRMS's conventions; when in doubt about a pattern, see how RMS does it.

**It's being ported from WPF to a .NET MAUI Blazor Hybrid window that behaves as TinapayanRMS's does** (branch `maui-port`; PLAN.md, "The port to .NET MAUI Blazor Hybrid", has the phases and where they stand). The WPF app is gone from this branch: read it with `git show wpf-final:<path>` (the tag on its last commit), and copy RMS's MAUI pieces from `../TinapayanRMS` rather than writing them afresh.

## Commands

Run everything from the repo root. The .NET 11 SDK (11.0.100-rc.3.26522.148, a preview) is pinned in `global.json`, which also sets `test.runner` to Microsoft.Testing.Platform. VSTest-style flags such as `--filter` and `--collect` don't work here.

```sh
dotnet build TinapayanBMS.slnx
dotnet test --solution TinapayanBMS.slnx                                          # all tests
dotnet test --project tests/TinapayanBMS.ApplicationCore.Tests --filter-class "*PackRulesTests"
dotnet test --project tests/TinapayanBMS.Infrastructure.Tests --filter-method "*SomeTestName"

dotnet ef migrations add <Name> --project src/TinapayanBMS.Infrastructure
dotnet ef database update --project src/TinapayanBMS.Infrastructure
dotnet ef migrations has-pending-model-changes --project src/TinapayanBMS.Infrastructure
dotnet ef dbcontext optimize --project src/TinapayanBMS.Infrastructure --output-dir CompiledModels --namespace TinapayanBMS.Infrastructure.CompiledModels
```

- **Migrations come only from `dotnet ef migrations add`.** Never write or edit one by hand. `TinapayanBMSDbContextFactory` provides the design-time DbContext.
- **The app runs on a compiled EF Core model** (`Infrastructure/CompiledModels/`). Regenerate it with `dotnet ef dbcontext optimize` (above) after any model change, and never edit it by hand. `CompiledModelTests` fail while it's stale.
- **Work counts as done** when the solution builds with no warnings, all tests pass, and any new migration applies cleanly to the local database. A change users can see also updates `docs/user-manual.md` in the same change. A change to anything `docs/developer-manual.md` describes also updates it in the same change.
- **The app, the database tests and `dotnet ef` need the local PostgreSQL 18 server** (`localhost:5432`), reached as the `tinapayanbms` role, whose password is in `%APPDATA%\postgresql\pgpass.conf`. `scripts/Setup-Database.ps1` creates the role, the dev database `tinapayanbms` and the pgpass line, and applies the migrations. Query it with `& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U tinapayanbms -d tinapayanbms`. Names are snake_case. Never print `pgpass.conf`.
- **Recipes come from TinapayanRMS's Recipe API**, by default at `http://localhost:5290`: run `dotnet run --project src/TinapayanRMS.RecipeApi` in `../TinapayanRMS`. `RmsSync` copies them into the `recipe_*` tables at startup, every 30 minutes and on Sync, and every screen reads that copy (`IRecipeCopyRepository`), never RMS. Its JSON records are copied in `ApplicationCore/Rms/RmsContracts.cs`; when RMS's `Contracts/RecipeContracts.cs` gains a field TinapayanBMS needs, copy it here and into the copy's tables too.
- **Production planning lives here** (`ApplicationCore/Planning/`, the Plan screen): a port of RMS's `ProductionPlanRules` and `ProductionPlanBuilder`, with RMS's own Production Plan retired (2026-10-31). Its tests are RMS's, ported; a change to how batches are worked out is made here, with a test.
- **The build compiles the Syncfusion licence key into the app** from the `SYNCFUSION_LICENSE_KEY` user environment variable, as RMS does.
- **Build settings are centralized** in `Directory.Build.props`, `tests/Directory.Build.props` and `Directory.Packages.props` (Central Package Management: a `PackageReference` never carries a `Version`). Keep `SyncfusionVersion`, EF Core and the SDK on RMS's versions.
- **Docker isn't used anywhere in this project.** `ilspycmd`, `dotnet-stack`, `dotnet-dump` and `dotnet-trace` are installed, as for RMS.

## Architecture in brief

- **Layers:** `Domain` (entities, enums), `ApplicationCore` (static `*Rules` classes, `GroupResolver`, repository interfaces, `Planning/` for the plan, and `Rms/` for the Recipe API's records, `IRmsRecipeSource` and `RmsSync`), `Infrastructure` (EF Core, repositories, `JsonSettingsStore`, `Rms/RmsRecipeClient`). The screens come back as RMS has them: `Presentation` (screen states), `Components` (Blazor screens) and `Maui` (the window). Each folder is its own namespace, grouped by kind.
- **Each repository call makes its own short-lived context** from `IDbContextFactory`. A write that must be all or nothing is one `SaveChanges` (Record Packs). There's no unit of work across repositories yet.
- **Packs are snapshots**: a pack keeps the mix's name and its lines' names and grams, so it doesn't depend on RMS afterwards. A pack's `Version` is PostgreSQL's `xmin`, so a change saved over another PC's is refused.
- **A failure never escapes a screen**, as in RMS: rules throw `BusinessRuleException`; RMS out of reach is `RmsUnavailableException`; a screen state runs actions in `RunSafelyAsync` and loads in `LoadSafelyAsync` or `LoadLatest`; `Failure` words them.
- **Tests (xUnit v3, AwesomeAssertions) use a real database**, `tinapayanbms_test_infrastructure`, reset by Respawn. Database test classes inherit `PersistenceTestBase` and carry `[Collection(DatabaseCollection.Name)]`. The only stand-in is for RMS itself: `FakeRmsRecipeSource`, synced into the test database with `PersistenceTestBase.SyncAsync`, and a handler answering as the Recipe API in `RmsRecipeClientTests`.
- **Grams are `decimal`** (`numeric(18,4)`), never turned from a `double`.

## UI work

- **Prefer a Syncfusion control over its native WPF equivalent**, styled only through the theme (Windows11Light, recoloured to Catppuccin Latte Sky, as RMS). The `syncfusion-wpf-*` skills in `.claude/skills/` and the `syncfusion-wpf` MCP server (`.mcp.json`, keyed from the `SYNCFUSION_API_KEY` environment variable) come first, then the Sample Browser source at `C:\Users\Public\Documents\Syncfusion\WPF\34.2.2\SampleBrowser\`, then `ilspycmd`.
- **Before launching the app**, close any copy the user has open, and run it on the secondary monitor through the `run-tinapayanbms` skill.
