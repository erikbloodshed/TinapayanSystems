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

## 3. Conventions

PLAN.md's Conventions section has them all. The ones most often missed: one folder is one namespace; quantities are
`decimal`, never from a `double`; every rounding names its `MidpointRounding`; migrations come only from
`dotnet ef migrations add`; a change users can see updates the user manual in the same commit.
