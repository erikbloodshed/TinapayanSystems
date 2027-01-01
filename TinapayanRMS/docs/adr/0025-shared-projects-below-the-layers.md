# 0025. The repository's shared projects, below the app's layers

**Status:** Accepted, 2026-12-12, the owner, with the plan to manage the business's four apps as one repository: "four apps,
shared core". The repository's ADR 0001 (`../docs/adr/0001-shared-core.md`) decides it for the four; this one gives the
shared projects their place in this app's layers.

## Context

The PostgreSQL tools, the one transaction over several repositories, the view state's file and the rules' exceptions were
copied into each of the four apps. A fix to one copy reached the others by hand, or not at all.

## Decision

- `ApplicationCore` may reference `Tinapayan.Shared.Core` and `Infrastructure` `Tinapayan.Shared.Postgres`
  (`LayerTests.MayReference`). Every layer above reaches the first through `ApplicationCore`, as it reaches the rules.
- **What's only this app's stays**: starting over, the other databases on the server (`IAppDatabases`), the data upgrades
  and the words for a database too old for them (`BackupTexts`).
- `DatabaseBackups`, `DatabaseUpdater`, `SharedTransactionDbContextFactory` and `Transactions` keep their names here, as thin
  classes giving the shared ones this app's DbContext, lock keys, folder and counts.
- **A shared project never names or references an app** (`SharedCodeTests`, in `Shared/tests`).

## Consequences

- A fix to the shared code is made once, and gives this app a new version to install. It's also tested against the other
  apps before a push (`../scripts/Check-BeforePush.ps1`).
- Reading how a backup or a transaction works means opening `../Shared/src` as well as this app's folder.

## Rejected

- **The shared projects as NuGet packages**: a version to publish and raise in each app for every fix, with one developer
  and one repository.
