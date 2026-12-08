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

## 5. Conventions

PLAN.md's Conventions section has them all. The ones most often missed: one folder is one namespace; quantities are
`decimal`, never from a `double`; every rounding names its `MidpointRounding`; migrations come only from
`dotnet ef migrations add`; a change users can see updates the user manual in the same commit.
