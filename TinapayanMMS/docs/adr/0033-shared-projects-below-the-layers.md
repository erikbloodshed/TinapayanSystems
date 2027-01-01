# 0033. The repository's shared projects, below the app's layers

**Status:** Accepted, 2026-12-12, the owner, with the plan to manage the business's four apps as one repository: "four apps,
shared core". The repository's ADR 0001 (`../docs/adr/0001-shared-core.md`) decides it for the four; this one gives the
shared projects their place in this app's layers.

## Context

The PostgreSQL tools, the one transaction over several repositories, the view state's file and the rules' exceptions were
copied into each of the four apps. A fix to one copy reached the others by hand, or not at all.

## Decision

- `ApplicationCore` may reference `Tinapayan.Shared.Core` and `Infrastructure` `Tinapayan.Shared.Postgres`
  (`LayerTests.MayReference`). `Client` reaches the view state's file through `ApplicationCore`, and still no PostgreSQL.
- **MMS's own `IDatabaseBackups` and `DatabaseUpdater` stay**: the server takes a backup with a reason and lists the files,
  with no restore in the app. They run the shared `PostgresTools`.
- `SharedTransactionDbContextFactory` and `Transactions` keep their names here, as thin classes giving the shared ones this
  app's DbContext and lock key.
- **A shared project never names or references an app** (`SharedCodeTests`, in `Shared/tests`).

## Consequences

- A fix to the shared code is made once, and gives this app a new version to install. It's also tested against the other
  apps before a push (`../scripts/Check-BeforePush.ps1`).
- Reading how a backup or a transaction works means opening `../Shared/src` as well as this app's folder.

## Rejected

- **The shared projects as NuGet packages**: a version to publish and raise in each app for every fix, with one developer
  and one repository.
