# 0037. MMS Server backs the data up every day by itself

**Status:** Accepted, 2026-12-13, the owner's choice of "MMS daily backup" among what to do next. Adds to ADR 0008, which had
the server back up before an update and when asked.

## Context

TinapayanRMS, BMS and SMS take a backup a day as they're used. MMS took none unless somebody clicked Back Up Now or an update
came: its data had gone days without one, with the warehouse's stock about to be kept in it. No copy left the server's PC.

## Decision

- **The server takes the day's backup**, not the apps: it's always on, and the only thing that reaches the database
  (`Backups/DailyBackups`, a hosted service, over `UseCases/Accounts/BackupRounds`). A round as it starts, and one every
  hour: the day's backup if there's none yet, its copy to a second folder, PostgreSQL's statistics, and once a week the newest
  restored into a scratch database to prove it would be. All that is the business's apps' own `AutomaticBackups`, in the
  repository's `Shared/`. The newest 14 daily backups are kept.
- **Only the installed service does it**, unless `Backups:Daily` says otherwise, so a developer's server or a test's takes none.
- **What it keeps is in `backups.json`, beside `server.json`**: the second folder, the backups it took with what each held
  (`TakenBackups`, so the weekly proof never restores a file put there by hand), and what last went wrong. Not in the
  database, whose own restore would bring an old record back.
- **The second folder is typed**, in Settings → Server: it's on the server's PC, which the app may not be on. The server
  tries writing to it first, since a folder of one person's (their OneDrive, their Documents) is closed to its account.
- **An administrator hears of it wherever they are**: a banner while backups have stopped for days or the newest won't
  restore, and a reminder while there's no second folder. Nobody else is told, as nobody else can put it right.

## Consequences

- A PC that breaks takes at most a day's work with it, once a second folder is set.
- A copy is the whole stores' data for whoever holds the stick or may open the folder, as the other apps' copies are: it takes
  the folder's permissions, unlike the backups folder, which setup closes. Settings and the manual say so beside the box.

## Rejected

- **The app taking it**, as the others do: several PCs run it, none of them reaches the database, and at night none is on.
- **The settings in the database**: a migration for one path, and a restore would turn the copying back to what it was.
