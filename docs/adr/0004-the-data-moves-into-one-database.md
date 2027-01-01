# 0004. Each app's data moves into the one database, and the old one is kept read-only

Accepted 2026-12-12. Finishes what [0002](0002-one-database-a-section-an-app.md) left to the setups. TinapayanRMS moved with it,
then TinapayanMMS; TinapayanBMS and TinapayanSMS follow, each in a change of its own.

## Why

Each app's section was in a database of its own, so the business still had four. The one they share has to be made by somebody who
owns no app's data, each app has to keep to its own section of it, and the business's data has to get there whole, with a way back.

## Decision

- **Setup makes the database `tinapayan`, as postgres** (`MakeSectionStep`), where no app's setup has yet, and the app's section
  in it, owned by the app's role. Nobody else is let in: what `PUBLIC` may do in a new database is taken away, so one app's role
  can't open another's section. The role may still make databases and sections, which a restore works in. An app opened on a PC
  no setup has been run on, as a developer's, makes the database itself, and owns it.
- **The data moves as the app is updated** (`IDatabaseBackups.MoveInAsync`), by setup through `--update-database`, or by the app as
  it opens where setup left that to it: another Windows user's backups folder, or no password for the app's role. It happens
  once, where the app's section holds no tables. The old database is made read-only and its sessions ended, so nothing is saved
  behind the move's back; it's backed up (Before update), restored into a scratch database, and every table's rows counted
  against the old one's; brought up to date; brought across beside the section; counted again; and only then put in place. A
  move that fails leaves the section empty and the old database as it was.
- **The old database is kept under its own name, read-only** (`default_transaction_read_only`), and never dropped. The name is
  how an older version of the app finds it. A copy of the app still open on it can read, and is told why it can't save. Its
  comment says where the data went (`Moved into tinapayan`), which tells it from one only closed for a move that was cut short:
  that one is opened again if the next try fails.
- **`installation.ini` names both** (`[Database] Name=` and `MoveFrom=`). `MoveFrom` counts only for the database `Name` gives: a
  practice copy a Windows user opened, or a check's scratch copy, takes nothing in.
- **MMS Server's `server.json` names both** in the same way: `ConnectionStrings:Default`, and `Database:MoveFrom`. Setup points the one
  already there at `tinapayan` and keeps the rest of it (`PointServerStep`), and `Undo-Update.ps1` points it back.
- **A database the business named itself stays that app's own.** Setup moves an app out of the database its name gave it
  (`AppDescription.EarlierDatabase`), and no other. A first install under such a name makes the database as that app's role's.
- **Setup's copy before an update is of the section** (`CopySectionStep`: `pg_dump --schema`), not `CREATE DATABASE ... TEMPLATE`, which
  needs every app disconnected. A rollback puts the copy in the section's place; one made by this run is dropped, and the
  database with it if this run made that and no other app has moved in since.
- **The role an app's API reads as may read that app's section, and no other** (`ReaderAccessStep`): what's there, and by default
  privileges whatever the app's role makes later, a restored section included. It had `pg_read_all_data`, which reads every
  database on the server; that's taken from it.
- **`Undo-Update.ps1`, `Setup-Database.ps1`, `New-DatabaseReader.ps1` and the script that removes an app work on the section** in the
  shared database, and on the whole of any other. Undoing the update that moved the data sets the section aside and lets the old
  database be written to again, so the next update moves it again with what was saved until then. It's done only from the
  version that moved it (`DataMovedBy` in the app's registry key), or when asked for (`-BeforeTheMove`): a later update that
  changed nothing in the data takes no backup either, and undoing that one would lose what was saved since the move.

## Turned down

- **Renaming the old database aside**, as first planned: the older version would no longer find it, and nothing would be safer. Read-only
  under its own name, it can be opened to look something up, and nobody's work goes into it by mistake.
- **Moving by `ALTER DATABASE ... RENAME`**: the first app to move would hand the others its own database, owned by its role.
- **One backup of the whole database**: a restore of one app would take the others back with it.

## Consequences

- The first update to this version asks for the postgres password on a PC where someone else installed PostgreSQL and no setup of
  the business's apps keeps it. `--postgres-password` gives it for IT.
- A PC holds the data twice until someone drops the old database, once the new one has proved itself.
- On a developer's PC, installing an app makes the dev database of the same name read-only, as it's the one the data moves from.
  `ALTER DATABASE <name> RESET default_transaction_read_only` lets it be written to again.
- Backups of the shared database are named after it and the section (`tinapayan_rms_<date>_<time>_<kind>.backup`), so two apps'
  copied to one folder never take each other's names.

## How it's checked

- `SharedDatabaseTests` (TinapayanRMS's Setup.Tests): setup's steps on a PostgreSQL server of the tests' own, as postgres. Each role is
  refused the others' section; every step is made to fail, and cut short, with nothing there, another app there, and this app
  there; the sections, rows and rights are the same after as before.
- `AppInTheSharedDatabaseTests` (there too): the app's own move, opening, backup, restore, proof and starting over, in a database
  setup's steps made, where the app's role may use nothing but its section.
- `DatabaseUpdaterTests` and `DatabaseUpdateCommandTests`: the move, once, from either place the tables were; one that fails; one a
  newer version's data refuses; and nothing to move.
- `Test-Setup.ps1`: for real, on a test copy, by an administrator.
